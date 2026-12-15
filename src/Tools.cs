using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Linq;

public partial class ManagerForm {
    public static void InstallQr(){
        AppDomain.CurrentDomain.AssemblyResolve+=delegate(object o,ResolveEventArgs e){
            if(new AssemblyName(e.Name).Name!="QRCoder")return null;
            using(var stream=typeof(ManagerForm).Assembly.GetManifestResourceStream("QRCoder.dll")){
                using(var ms=new MemoryStream()){stream.CopyTo(ms);return Assembly.Load(ms.ToArray());}
            }
        };
    }
    readonly Dictionary<string,ProxyCore> ports=new Dictionary<string,ProxyCore>(StringComparer.OrdinalIgnoreCase);
    readonly Queue<string> states=new Queue<string>();
    void RecordState(string msg){
        string kind=msg.Contains("失败")?"failure":msg.Contains("恢复")?"recovered":msg.Contains("强退")?"guard":msg.Contains("启动")?"started":msg.Contains("停止")?"stopped":"event";
        lock(states){if(states.Count>=200)states.Dequeue();states.Enqueue(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+","+kind);}
    }
    ProxyCore Channel(AppItem app){
        ProxyCore p;
        if(ports.TryGetValue(app.Path,out p)&&p.IsRunning)return p;
        p=new ProxyCore{ListenAddress="127.0.0.1",ListenPort=0,ParentRoute=core,MaxConnections=128};
        if(!p.Start())throw new IOException("应用专用端口不可用");
        ports[app.Path]=p;return p;
    }
    void CloseChannels(){webApps.Clear();Daily(true);DropLines();previousBytes=0;foreach(var ch in ports.Values)ch.Stop();ports.Clear();}
    static string SizeText(long n){return n>=1048576?(n/1048576.0).ToString("0.00")+" MB":n>=1024?(n/1024.0).ToString("0.0")+" KB":n+" B";}
    static bool SafeEvent(string e){
        return e!=null&&System.Text.RegularExpressions.Regex.IsMatch(e,@"\A[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2},(?:accepted|closed|connect_failed|upstream_rejected|failure|recovered|guard|started|stopped|event)\z");
    }
    string Redacted(){
        var b=new StringBuilder("channel,time,event,connections,upload_bytes,download_bytes\r\n");int n=0;
        foreach(var pair in ports){
            var p=pair.Value;string id="A"+(++n).ToString("00");
            b.AppendLine(id+",,summary,"+Interlocked.Read(ref p.Count)+","+Interlocked.Read(ref p.Sent)+","+Interlocked.Read(ref p.Received));
            lock(p.Events)foreach(string e in p.Events)if(SafeEvent(e))b.AppendLine(id+","+e+",,,");
        }
        lock(states)foreach(var s in states)if(SafeEvent(s))b.AppendLine("system,"+s+",,,");return b.ToString();
    }
    static GlassButton ActionButton(Form f,string title,int x,int y,int width,Action click){
        var b=new GlassButton{Glyph="",Text=title,Style=2,Font=Ui.F(14,true)};
        b.SetBounds(x,y,width,43);b.Click+=delegate{click();};f.Controls.Add(b);return b;
    }
    static Form DialogBox(string title,int w,int h){
        var f=new Form{Text=title,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
            ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false,BackColor=Ui.C(0x111211),ForeColor=Ui.Ink,Font=Ui.F(14),AutoScaleMode=AutoScaleMode.None,ClientSize=new Size(w,h)};
        return f;
    }
    static Label Note(Form f,string msg,int x,int y,int w,int h,int size){
        var l=new Label{Text=msg,Font=Ui.F(size,size>16),ForeColor=size>16?Ui.Ink:Ui.Sub,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
        l.SetBounds(x,y,w,h);f.Controls.Add(l);return l;
    }
    void Traffic(){
        using(var f=DialogBox("星轨  ·  流量与诊断",610,444))
        using(var timer=new System.Windows.Forms.Timer{Interval=1000}){
            Note(f,"本次转发   /   应用流量",24,14,420,42,20);
            var grid=new ListView{View=System.Windows.Forms.View.Details,HeaderStyle=ColumnHeaderStyle.Nonclickable,BackColor=Ui.C(0x202220),ForeColor=Ui.Ink,BorderStyle=BorderStyle.None,FullRowSelect=true};
            grid.SetBounds(24,65,562,228);f.Controls.Add(grid);
            foreach(string name in new[]{"应用","连接数","上传","下载"})grid.Columns.Add(name,name=="应用"?200:110);
            var daily=Note(f,"",24,366,382,54,14);Action fill=delegate{
                daily.Text="今日在线约 "+(onlineSec/3600)+" 时 "+((onlineSec/60)%60)+" 分   ·   异常 "+drops+" 次\n应用流量   "+SizeText(dailyBytes);
                grid.BeginUpdate();grid.Items.Clear();int i=0;
                foreach(var item in ports){
                    var p=item.Value;string id="A"+(++i).ToString("00");
                    grid.Items.Add(new ListViewItem(new[]{privacy?id:id+"  "+Path.GetFileNameWithoutExtension(item.Key)+(item.Key.EndsWith("专用浏览器")?" · 专用":""),Interlocked.Read(ref p.Count).ToString(),SizeText(Interlocked.Read(ref p.Sent)),SizeText(Interlocked.Read(ref p.Received))}));
                }
                if(i==0)grid.Items.Add("从星轨启动应用后显示");grid.EndUpdate();
            };timer.Tick+=delegate{fill();};fill();timer.Start();
            Note(f,"按应用专用端口估算，仅统计经过星轨的流量。停止转发后清空。\\n导出仅含编号、时间、事件和计数，不含地址、账号、网址或应用名。".Replace("\\n","\n"),24,301,565,60,14);
            ActionButton(f,"导出脱敏 CSV",412,377,175,delegate{
                using(var save=new SaveFileDialog{FileName="Orbit-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv",Filter="CSV|*.csv"}){
                    if(save.ShowDialog(f)==DialogResult.OK)try{File.WriteAllText(save.FileName,Redacted(),Encoding.UTF8);txt("已导出脱敏日志。");}catch{OrbitNotice.Show(f,"无法保存文件，请更换目录。");}
                }
            });
            f.ShowDialog(this);
        }
    }
    Label PhoneLink(){
        var l=Caption("手机连接   ›   扫码",219,421,132,20,13,false,Ui.Sub);l.Cursor=Cursors.Hand;
        l.Click+=delegate{PhoneGuide();};tip.SetToolTip(l,"同一 Wi-Fi 下扫码查看配置地址");return l;
    }
    static Bitmap QR(string url){
        using(var maker=new QRCoder.QRCodeGenerator())
        using(var data=maker.CreateQrCode(url,QRCoder.QRCodeGenerator.ECCLevel.M))
        using(var qr=new QRCoder.QRCode(data))return qr.GetGraphic(7);
    }
    void PhoneGuide(){if(!preview&&!Sharing){Permissions();if(!Sharing){txt("请启动转发并开启手机共享。");return;}}
        if(privacy||core==null||!core.IsRunning||string.IsNullOrEmpty(phoneIp)||phoneIp.StartsWith("127.")){txt("请先启动转发、连接局域网并关闭隐私模式。");return;}
        using(var code=QR("http://"+phoneIp+":"+core.ListenPort+"/orbit-setup"))
        using(var f=new PhoneSheet(phoneIp,core.ListenPort,code)){
            var timer=new System.Windows.Forms.Timer{Interval=500};
            using(timer){timer.Tick+=delegate{if(privacy||!Sharing)f.Close();};timer.Start();f.ShowDialog(this);}
        }
    }
    static string ResolveIcon(string path){
        if(path.StartsWith(@"\\")||!File.Exists(path))return null;
        try{
            if(path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)){
                var type=Type.GetTypeFromProgID("WScript.Shell");
                var shell=Activator.CreateInstance(type);
                var link=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
                path=(string)link.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null);
            }
            if(!path.StartsWith(@"\\")&&path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&File.Exists(path))return Path.GetFullPath(path);
        }catch{}return null;
    }
    bool Include(string path){
        if(string.IsNullOrEmpty(path)||apps.Exists(a=>string.Equals(a.Path,path,StringComparison.OrdinalIgnoreCase)))return false;
        var name=Path.GetFileNameWithoutExtension(path);
        var old=apps.Find(a=>!File.Exists(a.Path)&&string.Equals(a.Name,name,StringComparison.OrdinalIgnoreCase));
        if(old!=null){old.Path=path;old.Chromium=GuessChromium(path);}
        else AddIfExists(name,path);
        return true;
    }
    string FindAI(string name){
        var path=Locate(name);if(path!=null)return path;
        var la=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if(name=="Claude"){
            string rootDir=Path.Combine(la,"AnthropicClaude");
            var mainFile=Path.Combine(rootDir,"Claude.exe");
            if(File.Exists(mainFile))return mainFile;
            try{foreach(var sub in Directory.GetDirectories(rootDir,"app-*").OrderByDescending(d=>Directory.GetLastWriteTimeUtc(d))){
                var f=Path.Combine(sub,"Claude.exe");if(File.Exists(f))return f;
            }}catch{}
        }
        foreach(string root in new[]{la,Path.Combine(la,"Programs"),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)}){
            string file=Path.Combine(root,name,name+".exe");if(File.Exists(file))return file;
        }
        foreach(var proc in Process.GetProcessesByName(name))using(proc)try{
            var file=proc.MainModule.FileName;
            if(File.Exists(file)&&file.IndexOf("node_modules",StringComparison.OrdinalIgnoreCase)<0)return file;
        }catch{}
        foreach(var folder in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms,Environment.SpecialFolder.DesktopDirectory}){
            string root=Environment.GetFolderPath(folder);
            foreach(var link in new[]{Path.Combine(root,name+".lnk"),Path.Combine(root,name,name+".lnk")}){
                path=ResolveIcon(link);if(path!=null)return path;
            }
        }
        return null;
    }
    void AddMenu(){
        if(privacy)return;
        var m=new ContextMenuStrip{Font=Ui.F(14)};
        var found=new List<string>();
        foreach(string n in new[]{"Antigravity","Codex","Gemini","ChatGPT","WorkBuddy","Claude"}){
            var path=FindAI(n);bool exists=path!=null&&apps.Exists(a=>string.Equals(a.Path,path,StringComparison.OrdinalIgnoreCase));
            var entry=m.Items.Add(n+(exists?"   已添加":path==null?"   未找到":"   ＋"));
            entry.Enabled=path!=null&&!exists;
            if(entry.Enabled){found.Add(path);entry.Click+=delegate{if(Include(path)){SaveConfig();RenderApps();txt("已添加，勾选后即可启动。");}};}
        }
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("添加全部已检测应用",null,delegate{foreach(var p in found)Include(p);SaveConfig();RenderApps();}).Enabled=found.Count>0;
        m.Items.Add("浏览本机程序…",null,delegate{OnAddClick();});m.Show(Cursor.Position);
    }
    void SetupTools(){
        AllowDrop=true;
        DragEnter+=delegate(object sender,DragEventArgs e){if(!privacy&&e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
        DragDrop+=delegate(object sender,DragEventArgs e){
            if(privacy)return;var paths=e.Data.GetData(DataFormats.FileDrop) as string[];if(paths==null)return;
            int n=0;foreach(var p in paths)if(Include(ResolveIcon(p)))n++;
            if(n>0){SaveConfig();RenderApps();}txt("已添加 "+n+" 个应用。支持本地 EXE 和快捷方式，重复项已跳过。");
        };
        Btn("流量日志","",2,406,569,112,35,delegate{Traffic();},"按转发端口统计并导出脱敏记录");
    }

    string FavoritePath(string name){return Path.Combine(homeDir,"star-"+HashKey(name));}
    bool Favorite(string name){return !preview&&File.Exists(FavoritePath(name));}
    void ToggleFavorite(){
        if(privacy||preview)return;
        try{Directory.CreateDirectory(homeDir);string path=FavoritePath(current);if(File.Exists(path))File.Delete(path);else File.WriteAllText(path,"1");txt(Favorite(current)?"已收藏并置顶。":"已取消收藏。");}catch{txt("无法保存收藏。");}
    }
    void Backup(){
        if(privacy||locked||preview)return;
        using(var dlg=new SaveFileDialog{FileName="Orbit-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".orbit",Filter="星轨加密线路备份|*.orbit"}){
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            try{if(!File.Exists(Vault))SaveConfig();File.Copy(Vault,dlg.FileName,true);txt("已备份已保存的线路和应用列表，仅限当前 Windows 用户。");}catch{txt("备份失败，请检查文件路径。");}
        }
    }
    void ImportSaved(){
        if(privacy||locked||preview)return;
        using(var dlg=new OpenFileDialog{Filter="星轨加密备份|*.orbit;*.bak"}){
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            try{
                if(new FileInfo(dlg.FileName).Length>2097152)throw new Exception();
                var bytes=System.Security.Cryptography.ProtectedData.Unprotect(File.ReadAllBytes(dlg.FileName),null,System.Security.Cryptography.DataProtectionScope.CurrentUser);
                var doc=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Storage>(Encoding.UTF8.GetString(bytes));
                var valid=doc.profiles.Where(x=>x.Key.Length<=48&&!x.Key.Any(char.IsControl)&&x.Value!=null&&x.Value.Length==5&&x.Value.All(v=>v!=null&&!v.Any(char.IsControl))&&x.Value[0]!=""&&PortOk(x.Value[1])&&PortOk(x.Value[4])).ToList();
                if(valid.Count==0||valid.Count>100)throw new Exception();
                if(OrbitNotice.Show(this,"导入 "+valid.Count+" 条线路？重名线路将另存，不会覆盖当前线路。应用路径不自动导入。","星轨 · 恢复线路",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
                foreach(var x in valid){string n=x.Key;int i=1;while(routes.ContainsKey(n))n=x.Key+" ("+(++i)+")";routes.Add(n,x.Value);}
                SaveConfig();txt("已合并备份中的线路，当前出口未变。");
            }catch{txt("无法导入，请选择当前 Windows 用户的有效加密备份。");}
        }
    }
    DateTime statsDay;
    long onlineSec,dailyBytes,previousBytes,drops;
    long ChannelBytes(){
        long n=0;foreach(var ch in ports.Values)n+=Interlocked.Read(ref ch.Sent)+Interlocked.Read(ref ch.Received);return n;
    }
    string StatsPath{get{return Path.Combine(homeDir,"daily.txt");}}
    void Daily(bool flush){
        if(preview)return;
        if(statsDay!=DateTime.Today){
            statsDay=DateTime.Today;onlineSec=dailyBytes=drops=0;previousBytes=ChannelBytes();
            try{var data=File.ReadAllLines(StatsPath);if(data[0]==statsDay.ToString("yyyyMMdd")){long.TryParse(data[1],out onlineSec);long.TryParse(data[2],out dailyBytes);long.TryParse(data[3],out drops);}}catch{}
        }
        long n=ChannelBytes();dailyBytes+=Math.Max(0,n-previousBytes);previousBytes=n;
        if(!flush&&core!=null&&core.IsRunning&&health.Verified&&health.Failures==0)onlineSec++;
        if(flush)try{Directory.CreateDirectory(homeDir);File.WriteAllLines(StatsPath,new[]{statsDay.ToString("yyyyMMdd"),onlineSec.ToString(),dailyBytes.ToString(),drops.ToString()});}catch{}
    }

}
