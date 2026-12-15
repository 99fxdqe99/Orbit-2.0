using System;
using System.IO;
using System.IO.Pipes;
using System.Diagnostics;
using System.Windows.Forms;
using System.Text;
using System.Drawing;
using System.Security.Cryptography;
using System.Threading;
using System.Collections.Generic;
using System.Security.AccessControl;
using System.Security.Principal;
public partial class ManagerForm {
    static string[] cities={"跟随系统","美国 · 纽约","美国 · 芝加哥","美国 · 丹佛","美国 · 洛杉矶","英国 · 伦敦","日本 · 东京","新加坡","德国 · 柏林","中国 · 上海"};
    static string[] zones={"","Eastern Standard Time","Central Standard Time","Mountain Standard Time","Pacific Standard Time","GMT Standard Time","Tokyo Standard Time","Singapore Standard Time","W. Europe Standard Time","China Standard Time"};
    static string[] locales={"","en-US","en-US","en-US","en-US","en-GB","ja-JP","en-SG","de-DE","zh-CN"};
    static string homeDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LocalRelayUI");
    static string HashKey(string value){
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","").Substring(0,24);
    }
    string Key(){return HashKey(current);}
    string EnvironmentFile(){return Path.Combine(homeDir,"env-"+Key()+".txt");}
    int city;bool useEdge,handOff;
    void LoadEnv(){
        city=0;useEdge=false;handOff=false;if(preview)return;
        try{var a=File.ReadAllLines(EnvironmentFile());int i=int.Parse(a[0]);if(i>=0&&i<cities.Length)city=i;useEdge=a[1]=="1";handOff=a[2]=="1";}catch{}
    }
    bool SaveEnv(int i,bool edge,bool hand){
        try{
            if(!preview){Directory.CreateDirectory(homeDir);File.WriteAllLines(EnvironmentFile(),new[]{i.ToString(),edge?"1":"0",hand?"1":"0"});}
            city=i;useEdge=edge;handOff=hand;return true;
        }catch{txt("无法保存环境偏好。");return false;}
    }
    string OriginalZone{get{return Path.Combine(homeDir,"original-zone.txt");}}
    void ApplyZone(Form owner,string id,bool restore){
        if(preview||id=="")return;
        if(!restore&&fixedApps.Count>0){OrbitNotice.Show(owner,"专线应用正在运行，请使用每个应用旁的时区设置，避免影响其他软件。");return;}
        try{
            var z=TimeZoneInfo.FindSystemTimeZoneById(id);
            if(OrbitNotice.Show(owner,"将更改整台电脑的时区，影响所有应用的本地时间显示。\n"+z.DisplayName+"\\n继续吗？".Replace("\\n","\n"),"确认时区",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
            Directory.CreateDirectory(homeDir);
            if(!restore&&!File.Exists(OriginalZone))File.WriteAllText(OriginalZone,TimeZoneInfo.Local.Id);
            using(var proc=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"tzutil.exe"),"/s \""+z.Id+"\""){UseShellExecute=false,CreateNoWindow=true})){
                if(!proc.WaitForExit(4000)||proc.ExitCode!=0)throw new Exception();
            }
            TimeZoneInfo.ClearCachedData();if(TimeZoneInfo.Local.Id!=id)throw new Exception();
            if(restore&&File.Exists(OriginalZone))File.Delete(OriginalZone);
            OrbitNotice.Show(owner,"系统时区已更新。","星轨");
        }catch{OrbitNotice.Show(owner,"未能确认时区修改，请检查 Windows 时间设置和权限。","星轨");}
    }
    void EnvironmentPanel(){
        if(privacy){txt("请先退出隐私模式。");return;}
        string route=current;
        using(var f=DialogBox("星轨  ·  网络配置器",604,577)){
            Note(f,"网络配置器    /    "+route,26,17,548,40,20);
            Note(f,"城市是偏好。Chrome 和 Edge 可能仍使用 Windows 时区。",26,57,553,32,14);
            var region=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Font=Ui.F(15)};region.Items.AddRange(cities);region.SelectedIndex=city;region.SetBounds(28,100,201,37);f.Controls.Add(region);
            var engine=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Font=Ui.F(15)};engine.Items.AddRange(new[]{"Chrome","Edge"});engine.SelectedIndex=useEdge?1:0;engine.SetBounds(399,100,175,37);f.Controls.Add(engine);
            ActionButton(f,"匹配出口时区",235,92,157,delegate{
                var report=ipSheet.Data;
                int guess=report==null||!Inspectable()||report.Ip!=exitIp?-1:ResolveCityZone(report.Zone);
                if(guess>0)region.SelectedIndex=guess;else OrbitNotice.Show(f,"没有找到可确认的时区，请先检测出口或手动选择城市。","星轨");
            });
            var clockInfo=Note(f,"",28,136,545,37,14);
            Action info=delegate{var i=region.SelectedIndex;var zone=i==0?TimeZoneInfo.Local:TimeZoneInfo.FindSystemTimeZoneById(zones[i]);clockInfo.Text="城市时间预览  "+TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,zone).ToString("MM-dd HH:mm zzz")+"   语言偏好  "+(i==0?"默认":locales[i]);};
            region.SelectedIndexChanged+=delegate{info();};info();
            var check=new CheckBox{Checked=handOff,Text="为新启动的应用指定同线路浏览器（需应用支持 BROWSER）",ForeColor=Ui.Ink};check.SetBounds(28,176,554,34);f.Controls.Add(check);
            Note(f,"若应用调用系统默认浏览器，可启用下方的链接选择器，或粘贴可信链接。请勿分享登录链接。",28,212,547,53,14);
            var address=new TextBox{Font=Ui.F(15),BackColor=Ui.C(0x282A29),ForeColor=Ui.Ink,BorderStyle=BorderStyle.FixedSingle};
            address.SetBounds(28,277,545,30);f.Controls.Add(address);
            Note(f,"留空打开新窗口。切换线路或语言前请关闭旧的专用浏览器。",28,307,550,30,13);
            Func<bool> store=delegate{return !privacy&&current==route&&SaveEnv(region.SelectedIndex,engine.SelectedIndex==1,check.Checked);};
            ActionButton(f,"保存偏好",24,345,190,delegate{if(store()){txt("已保存当前线路的环境偏好。");f.Close();}});
            ActionButton(f,"保存并打开同线路浏览器",220,345,356,delegate{
                if(!store())return;string msg=OpenWeb(address.Text.Trim());if(msg!=null)OrbitNotice.Show(f,msg,"星轨");else f.Close();
            });
            ActionButton(f,"应用系统时区…",24,409,260,delegate{if(region.SelectedIndex>0)ApplyZone(f,zones[region.SelectedIndex],false);else OrbitNotice.Show(f,"请先选择城市。");info();});
            ActionButton(f,"恢复原时区…",296,409,280,delegate{if(File.Exists(OriginalZone))ApplyZone(f,File.ReadAllText(OriginalZone),true);else OrbitNotice.Show(f,"暂无需要恢复的时区。");info();});
            Note(f,"系统时区对所有应用生效。星轨不修改默认浏览器、系统语言或时钟。",28,457,552,32,13);
            ActionButton(f,"注册外部链接选择器…",24,511,240,delegate{RegisterChoice(f);});
            Note(f,"仅注册选项，需在 Windows 手动选择。",274,512,302,43,13);
            if(preview){region.SelectedIndex=1;f.Shown+=delegate{f.BeginInvoke(new Action(delegate{using(var b=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(b,new Rectangle(0,0,f.Width,f.Height));b.Save("environment.png");}f.Close();}));};f.Opacity=0;}
            f.ShowDialog(this);
        }
    }
    static bool WebAddress(string url){
        Uri u;return url.Length<12000&&url.IndexOfAny(new[]{'"','\r','\n','\0'})<0&&Uri.TryCreate(url,UriKind.Absolute,out u)&&u.UserInfo==""&&u.Host!=""&&(u.Scheme=="https"||(u.Scheme=="http"&&u.IsLoopback));
    }
    void ResolveBrowser(Session s,AppItem app,out int area,out int zone){
        var rule=app==null?new AppRule():Rule(app);
        area=s!=null?s.Area:rule.Area<0?city:rule.Area;
        zone=s!=null?s.Zone:rule.Zone<0?area:rule.Zone;
    }
    readonly System.Collections.Generic.Dictionary<string,AppItem> webApps=new System.Collections.Generic.Dictionary<string,AppItem>();
    string WebKey(AppItem a){
        var k=HashKey(Key()+"|"+a.Path);
        webApps[k]=a;return k;
    }
    string OpenWeb(string url,Session pinned=null,string localReport=null,AppItem app=null){
        if(preview||privacy||(pinned==null?!Inspectable():(!pinned.Ready||!pinned.Channel.IsRunning||!pinned.Health.Verified||pinned.Health.Failures!=0)))return "请先验证当前线路并关闭隐私模式。";
        if(url!=""&&!WebAddress(url))return "仅支持 HTTPS 网页或本机 HTTP 回调。";
        bool edge=pinned!=null?pinned.Edge:useEdge;
        int selected,zone;ResolveBrowser(pinned,app,out selected,out zone);
        string exe=Locate(edge?"Edge":"Chrome");
        if(exe==null)return "找不到所选浏览器，请更换 Chrome 或 Edge。";
        try{
            string profile=Path.Combine(homeDir,"Browser",pinned==null?(app==null||selected==city&&zone==city?Key():HashKey(Key()+"|"+app.Path+"|"+selected+"|"+zone)):HashKey(pinned.App.Path+"|"+pinned.Route),edge?"Edge":"Chrome");
            var proxy="http://127.0.0.1:"+(pinned==null?Channel(new AppItem{Path=exe+" · 专用浏览器"}):pinned.Channel).ListenPort;
            string args="--user-data-dir=\""+profile+"\" --proxy-server="+proxy+" --no-first-run --no-default-browser-check --new-window ";
            if(selected>0)args+="--accept-lang="+locales[selected]+" --lang="+locales[selected]+" ";
            args+=localReport!=null?"\""+localReport+"\"":url==""?"about:blank":"\""+new Uri(url).AbsoluteUri+"\"";
            var psi=new ProcessStartInfo(exe,args){UseShellExecute=false};
            SetArea(psi,selected,zone);if(!(pinned==null?launched:pinned.Group).Track(Process.Start(psi)))txt("浏览器可能复用已有进程，请核对出口。");
            return null;
        }catch{return "无法启动专用浏览器，请检查浏览器安装和本地端口。";}
    }
    readonly string broker="OrbitWeb-"+Guid.NewGuid().ToString("N");
    volatile bool quitting;
    volatile NamedPipeServerStream pipe;
    void StartBroker(){
        if(preview)return;
        try{Directory.CreateDirectory(homeDir);File.WriteAllText(linkFile,broker);}catch{}
        var worker=new Thread(delegate(){
            while(!quitting)try{
                var acl=new PipeSecurity();acl.SetAccessRuleProtection(true,false);
                acl.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
                using(var server=new NamedPipeServerStream(broker,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,4096,4096,acl)){
                    pipe=server;if(quitting)return;server.WaitForConnection();
                    using(var timeout=new System.Threading.Timer(delegate{try{server.Dispose();}catch{}},null,3500,Timeout.Infinite))
                    using(var reader=new StreamReader(server,Encoding.UTF8)){
                        char[] data=new char[12200];int n=reader.ReadBlock(data,0,data.Length);
                        if(n<26||n==data.Length)continue;
                        string key=new string(data,0,24),url=new string(data,24,n-24);
                        if(!WebAddress(url))continue;
                        BeginInvoke(new Action(delegate{
                            if(key=="USER-CHOICE-000000000000"&&fixedApps.Count>0){ChooseWebRoute(url);return;}
                            foreach(var match in fixedApps.Values)if(key==match.Token){
                                var err=OpenWeb(url,match);if(err!=null)Notify("专线浏览器未启动",err,true);return;
                            }
                            AppItem origin;
                            if(handOff&&webApps.TryGetValue(key,out origin)&&key==HashKey(Key()+"|"+origin.Path)&&apps.Contains(origin)&&string.IsNullOrEmpty(Rule(origin).Route)){
                                string result=OpenWeb(url,null,null,origin);if(result!=null)Notify("未打开链接",result,true);return;
                            }
                            if((key!="USER-CHOICE-000000000000"&&(!handOff||key!=Key()))||!Inspectable()){
                                txt("线路已变化或未验证，已取消浏览器请求。");Notify("未打开链接","请检查线路和隐私模式。",true);return;}
                            var error=OpenWeb(url);if(error!=null){txt(error);Notify("浏览器未启动",error,true);}
                        }));
                    }
                }
            }catch{if(!quitting)Thread.Sleep(500);}
        });worker.IsBackground=true;worker.Start();
    }
    static bool ForwardWeb(){
        string name=Environment.GetEnvironmentVariable("ORBIT_WEB_PIPE"),key=Environment.GetEnvironmentVariable("ORBIT_ROUTE");
        var args=Environment.GetCommandLineArgs();
        if(name==null||!name.StartsWith("OrbitWeb-")||key==null||args.Length!=2)return false;
        if(!WebAddress(args[1]))return true;
        if(!Dispatch(name,key,args[1]))OrbitNotice.Show("无法连接星轨，请重新打开应用。");
        return true;
    }
}

