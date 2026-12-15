using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

public partial class ManagerForm {
    public class AppRule {
        public string Route="";
        public int Area=-1,Zone=-1;
    }
    Dictionary<string,AppRule> rules=new Dictionary<string,AppRule>(StringComparer.OrdinalIgnoreCase);
    AppRule Rule(AppItem a){
        AppRule p;
        if(!rules.TryGetValue(a.Path,out p)||p==null)return new AppRule();
        return p;
    }
    sealed class Session {
        public AppItem App;
        public string Route,Ip="",Geo="",DetectedZone="",Token=Guid.NewGuid().ToString("N").Substring(0,24);
        public int Area,Zone;
        public bool Edge,Busy,Launch,Ready;
        public long Deadline=-1;
        public Form Warning;
        public Label Seconds;
        public LineHealth Health=new LineHealth();
        public LaunchGroup Group=new LaunchGroup();
        public ProxyCore Channel,Monitor;
        public CancellationTokenSource Cancel=new CancellationTokenSource();
    }
    readonly Dictionary<string,Session> fixedApps=new Dictionary<string,Session>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Process> mainApps=new Dictionary<string,Process>(StringComparer.OrdinalIgnoreCase);
    int AreaFor(string route){
        if(route==current)return city;
        try{var a=File.ReadAllLines(Path.Combine(homeDir,"env-"+HashKey(route)+".txt"));int i=int.Parse(a[0]);if(i>=0&&i<cities.Length)return i;}catch{}
        return 0;
    }
    bool EdgeFor(string route){
        if(route==current)return useEdge;
        try{return File.ReadAllLines(Path.Combine(homeDir,"env-"+HashKey(route)+".txt"))[1]=="1";}catch{return false;}
    }
    static string CityName(int i){return i<=0?"系统":cities[i].Substring(cities[i].LastIndexOf(' ')+1);}
    void UpdateRows(){
        if(listPanel==null)return;
        foreach(Control ctrl in listPanel.Controls){
            var row=ctrl as ToggleRow;if(row==null)continue;
            row.MaskIdentity=privacy;row.AccessibleName=privacy?"应用已隐藏":row.Item.Name;
            var p=Rule(row.Item);Session s;string line,area;
            if(privacy){line="已隐藏";area="••••";}
            else if(fixedApps.TryGetValue(row.Item.Path,out s)){
                line=s.Route;area=(s.Health.Failures>0?"异常":s.Health.Verified?"已连接":"验证中")+" · "+CityName(s.Zone);
            }else{
                line=string.IsNullOrEmpty(p.Route)?"随主线":p.Route;
                area=p.Area<0?"线路环境":CityName(p.Area);
                if(p.Zone>=0)area+=" / "+CityName(p.Zone);
            }
            if(row.Line!=line||row.Area!=area){row.Line=line;row.Area=area;row.Invalidate();}
        }
    }
    static ComboBox Picker(Form f,int x,int y,int width,string[] values,int idx){
        var box=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Font=Ui.F(15),FlatStyle=FlatStyle.Flat,BackColor=Ui.C(0x2B2D2B),ForeColor=Ui.Ink};
        box.Items.AddRange(values);box.SelectedIndex=Math.Max(0,Math.Min(idx,values.Length-1));box.SetBounds(x,y,width,33);f.Controls.Add(box);return box;
    }
    bool MainRunning(AppItem a){
        Process p;if(!mainApps.TryGetValue(a.Path,out p))return false;
        try{if(!p.HasExited)return true;}catch{}mainApps.Remove(a.Path);return false;
    }
    void EditBinding(AppItem a){
        if(privacy||locked)return;
        var p=Rule(a);Session active;fixedApps.TryGetValue(a.Path,out active);
        using(var f=DialogBox("星轨  ·  应用配置",544,481)){
            var names=new List<string>{""};names.AddRange(routes.Keys);
            if(!string.IsNullOrEmpty(p.Route)&&!names.Contains(p.Route))names.Add(p.Route);
            Note(f,a.Name+"    /    线路与环境",24,16,490,40,20);
            Note(f,"连接线路",26,68,200,24,14);
            var options=names.ToArray();options[0]="跟随主线  ·  "+current;
            var line=Picker(f,26,98,488,options,names.IndexOf(p.Route));
            Note(f,"地区与语言",26,146,198,25,14);Note(f,"时区偏好",275,146,220,25,14);
            var area=Picker(f,26,178,233,new[]{"使用线路偏好"}.Concat(cities).ToArray(),p.Area+1);
            var zone=Picker(f,275,178,239,new[]{"跟随所选地区"}.Concat(cities).ToArray(),p.Zone+1);
            var sample=Note(f,"",26,222,490,36,15);
            if(IsClaude(a)&&active==null){area.SelectedIndex=1;zone.SelectedIndex=1;area.Enabled=zone.Enabled=false;}
            Action refresh=delegate{
                var r=names[line.SelectedIndex];int c=area.SelectedIndex==0?AreaFor(r==""?current:r):area.SelectedIndex-1;
                int z=zone.SelectedIndex==0?c:zone.SelectedIndex-1;
                var tz=z==0?TimeZoneInfo.Local:TimeZoneInfo.FindSystemTimeZoneById(zones[z]);
                sample.Text=(r==""?"跟随主线":"固定线路")+"   ·   "+(c==0?"系统语言":locales[c])+"   ·   "+TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,tz).ToString("MM-dd HH:mm zzz");
            };
            line.SelectedIndexChanged+=delegate{refresh();};area.SelectedIndexChanged+=delegate{refresh();};zone.SelectedIndexChanged+=delegate{refresh();};refresh();
            Note(f,"仅传递偏好。Chrome 和 Edge 可能沿用 Windows 时区。请在「环境体检」核对浏览器实测值。城市不会改变出口。",26,262,492,58,14);
            if(active!=null)sample.Text="当前环境  "+CityName(active.Area)+"  ·  时区偏好  "+CityName(active.Zone)+"  ·  "+TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,active.Zone==0?TimeZoneInfo.Local:TimeZoneInfo.FindSystemTimeZoneById(zones[active.Zone])).ToString("HH:mm zzz");
            var state=Note(f,active==null?(IsClaude(a)?"Claude 严格检查 · 必须选固定线路。使用实际系统地区和时区，不更改系统。":"固定线路会单独检测，失败时不会改走主线。"):"当前  "+active.Route+"  ·  "+(active.Ip==""?"待验证":active.Ip)+"\n出口定位  "+(active.Geo==""?"未取得":active.Geo)+"   "+active.DetectedZone,26,320,490,69,14);
            if(active==null)ActionButton(f,"保存配置",278,403,242,delegate{
                if(privacy||locked||active!=null||MainRunning(a)){state.Text="请先退出该应用，再调整配置。";return;}
                string name=names[line.SelectedIndex];
                if(IsClaude(a)&&name==""){state.Text="Claude 严格检查需要固定线路，地区与时区跟随系统。";return;}
                if(name!=""&&!ValidLine(name)){state.Text="这条线路未配置完整，请先在线路管理中保存。";return;}
                AppRule old;bool had=rules.TryGetValue(a.Path,out old);
                rules[a.Path]=new AppRule{Route=name,Area=area.SelectedIndex-1,Zone=zone.SelectedIndex-1};
                if(!SaveConfig()){if(had)rules[a.Path]=old;else rules.Remove(a.Path);state.Text="未保存，原配置已保留。";return;}
                UpdateRows();f.Close();
            });
            if(active!=null){
                line.Enabled=area.Enabled=zone.Enabled=false;
                ActionButton(f,"释放专线",278,403,242,delegate{
                    active.Group.Prune();
                    if(active.Group.Active){state.Text="请先退出该应用和专用浏览器，再释放专线。";return;}
                    if(OrbitNotice.Show(f,"释放会停止此应用的专用端口。确认已保存工作并退出相关程序？","释放专线",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
                    Release(active);f.Close();
                });
                ActionButton(f,"打开同线浏览器",21,403,243,delegate{state.Text=OpenWeb("",active)??"已请求打开专用浏览器。";});
            }else ActionButton(f,"取消",21,403,243,delegate{f.Close();});
            if(preview){f.Opacity=0;f.Shown+=delegate{f.BeginInvoke(new Action(delegate{using(var bmp=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(bmp,new Rectangle(Point.Empty,f.Size));bmp.Save("binding.png");}f.Close();}));};}
            f.ShowDialog(this);
        }
    }
    void ChooseWebRoute(string url){
        if(privacy)return;
        using(var f=DialogBox("星轨 · 选择浏览器线路",502,246)){
            f.StartPosition=FormStartPosition.CenterScreen;f.TopMost=true;
            var options=new List<string>();var targets=new List<Session>();
            foreach(var s in fixedApps.Values){
                if(!s.Ready||!s.Health.Verified||s.Health.Failures!=0)continue;
                options.Add(s.App.Name+"  /  "+s.Route+"  /  "+CityName(s.Zone));targets.Add(s);
            }
            if(Inspectable()){options.Add("主线  /  "+current);targets.Add(null);}
            if(options.Count==0){Notify("未打开链接","没有已验证的线路。",true);return;}
            Note(f,"请选择发起登录的应用",24,14,451,38,20);
            Note(f,new Uri(url).IdnHost,24,56,450,31,14);
            var choice=Picker(f,26,105,448,options.ToArray(),0);
            ActionButton(f,"取消",20,169,208,delegate{f.Close();});
            ActionButton(f,"打开同线浏览器",236,169,240,delegate{
                var target=targets[choice.SelectedIndex];
                if(target!=null&&target.Cancel.IsCancellationRequested){f.Close();return;}
                var err=OpenWeb(url,target);if(err==null)f.Close();else OrbitNotice.Show(f,err);
            });
            f.ShowDialog();
        }
    }
    bool ValidLine(string name){
        string[] v;return routes.TryGetValue(name,out v)&&v!=null&&v.Length==5&&!string.IsNullOrWhiteSpace(v[0])&&PortOk(v[1]);
    }
    static void SetArea(ProcessStartInfo psi,int area,int zone){
        if(zone>0)psi.EnvironmentVariables["TZ"]=tzNames[zone];
        if(area>0)psi.EnvironmentVariables["LANG"]=locales[area].Replace('-','_')+".UTF-8";
    }
    Session CreateLine(AppItem a,AppRule p){
        if(!ValidLine(p.Route))throw new IOException("固定线路不可用，请重新选择");
        var v=routes[p.Route];
        int c=p.Area<0?AreaFor(p.Route):p.Area;
        var s=new Session{App=a,Route=p.Route,Area=c,Zone=p.Zone<0?c:p.Zone,Edge=EdgeFor(p.Route),Launch=true};
        s.Monitor=new ProxyCore{ListenAddress="127.0.0.1",ListenPort=0,UpHost=v[0],UpPort=int.Parse(v[1]),UpUser=v[2],UpPass=v[3]};
        s.Channel=new ProxyCore{ListenAddress="127.0.0.1",ListenPort=0,ParentRoute=s.Monitor,MaxConnections=128};
        if(!s.Monitor.Start()||!s.Channel.Start()){s.Monitor.Stop();s.Channel.Stop();throw new IOException("专线端口不可用");}
        ProxyCore old;if(ports.TryGetValue(a.Path,out old))old.Stop();
        ports[a.Path]=s.Channel;fixedApps.Add(a.Path,s);UpdateRows();return s;
    }
    void Release(Session s){
        fixedApps.Remove(s.App.Path);s.Cancel.Cancel();CancelTimer(s);s.Channel.Stop();s.Monitor.Stop();s.Group.Dispose();
        ports.Remove(s.App.Path);UpdateRows();
    }
    void DropLines(){
        foreach(var s in fixedApps.Values.ToArray())Release(s);
        mainApps.Clear();
    }
    void PollLines(){if(recheckAt>=0)return;
        foreach(var s in fixedApps.Values.ToArray()){
            s.Group.Prune();
            if(s.Deadline>=0){
                if(!guard.Enabled||!s.Group.Active||!gentle)CancelTimer(s);
                else if(uptime.ElapsedMilliseconds>=s.Deadline){
                    if(s.Busy&&uptime.ElapsedMilliseconds<s.Deadline+6500){if(s.Seconds!=null)s.Seconds.Text="正在等待最后一次复检结果…";}
                    else EndFixed(s);
                }
                else if(s.Seconds!=null)s.Seconds.Text="将在 "+((s.Deadline-uptime.ElapsedMilliseconds+999)/1000)+" 秒后关闭此应用";
            }
            if(!s.Busy&&uptime.ElapsedMilliseconds>=s.Health.Next)CheckLine(s);
        }
    }
    void CheckLine(Session s){
        if(s.Busy||s.Cancel.IsCancellationRequested||recheckAt>=0)return;s.Busy=true;int epoch=networkEpoch;
        string previous=s.Geo==""?"":s.Ip,geo=s.Geo;bool strictStart=s.Launch&&IsClaude(s.App);
        ThreadPool.QueueUserWorkItem(delegate{
            var watch=Stopwatch.StartNew();string answer=null;
            try{if(s.Channel.IsRunning&&s.Monitor.IsRunning){
                if(strictStart){
                    System.Net.IPAddress ip;
                    var response=ReadCheck("https://api.ipify.org",s.Monitor.ListenPort,s.Cancel.Token).Trim();
                    if(System.Net.IPAddress.TryParse(response,out ip))answer=ip.ToString();
                }else answer=Probe(s.Monitor.ListenPort,previous,geo,s.Cancel.Token);
            }}catch{}
            if(s.Cancel.IsCancellationRequested)return;
            try{BeginInvoke(new Action(delegate{if(s.Cancel.IsCancellationRequested)return;
                if(epoch!=networkEpoch){s.Busy=false;s.Health.Next=0;return;}
                Sample(s.Route,answer==null?-1:watch.ElapsedMilliseconds);CompleteLine(s,answer);}));}catch{}
        });
    }
    void CancelTimer(Session s){s.Deadline=-1;if(s.Warning!=null){var w=s.Warning;s.Warning=null;w.Dispose();}}
    void EndFixed(Session s){
        CancelTimer(s);if(!guard.Enabled||s.Health.Failures==0)return;
        int failed;int n=s.Group.End(out failed);
        string msg=(privacy?"专线":s.App.Name)+" · 强退 "+n+" 个受管进程，失败 "+failed+" 个。";Log(msg);Notify("专线保护",msg,true);
    }
    static readonly Dictionary<string,string> ianaToWin=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
        {"America/New_York","Eastern Standard Time"},{"America/Detroit","Eastern Standard Time"},{"America/Indiana/Indianapolis","Eastern Standard Time"},{"America/Toronto","Eastern Standard Time"},{"America/Montreal","Eastern Standard Time"},{"US/Eastern","Eastern Standard Time"},
        {"America/Chicago","Central Standard Time"},{"America/Winnipeg","Central Standard Time"},{"America/Mexico_City","Central Standard Time"},{"US/Central","Central Standard Time"},
        {"America/Denver","Mountain Standard Time"},{"America/Edmonton","Mountain Standard Time"},{"America/Phoenix","US Mountain Standard Time"},{"US/Mountain","Mountain Standard Time"},
        {"America/Los_Angeles","Pacific Standard Time"},{"America/Vancouver","Pacific Standard Time"},{"US/Pacific","Pacific Standard Time"},
        {"America/Anchorage","Alaskan Standard Time"},{"Pacific/Honolulu","Hawaiian Standard Time"},
        {"Europe/London","GMT Standard Time"},{"Europe/Dublin","GMT Standard Time"},{"Europe/Lisbon","GMT Standard Time"},
        {"Europe/Berlin","W. Europe Standard Time"},{"Europe/Paris","Romance Standard Time"},{"Europe/Amsterdam","W. Europe Standard Time"},{"Europe/Brussels","Romance Standard Time"},{"Europe/Madrid","Romance Standard Time"},{"Europe/Rome","W. Europe Standard Time"},{"Europe/Zurich","W. Europe Standard Time"},{"Europe/Vienna","W. Europe Standard Time"},{"Europe/Stockholm","W. Europe Standard Time"},{"Europe/Warsaw","Central European Standard Time"},
        {"Asia/Tokyo","Tokyo Standard Time"},{"Asia/Seoul","Korea Standard Time"},
        {"Asia/Singapore","Singapore Standard Time"},{"Asia/Kuala_Lumpur","Singapore Standard Time"},{"Asia/Manila","Singapore Standard Time"},
        {"Asia/Shanghai","China Standard Time"},{"Asia/Hong_Kong","China Standard Time"},{"Asia/Macau","China Standard Time"},{"Asia/Taipei","Taipei Standard Time"},
        {"Asia/Bangkok","SE Asia Standard Time"},{"Asia/Jakarta","SE Asia Standard Time"},{"Australia/Sydney","AUS Eastern Standard Time"},{"Pacific/Auckland","New Zealand Standard Time"}
    };
    static int ResolveCityZone(string iana){
        if(string.IsNullOrEmpty(iana))return -1;
        int direct=Array.IndexOf(tzNames,iana);
        if(direct>0)return direct;
        string win;
        if(ianaToWin.TryGetValue(iana,out win)){
            int idx=Array.IndexOf(zones,win);
            if(idx>0)return idx;
            try{
                var targetOffset=TimeZoneInfo.FindSystemTimeZoneById(win).GetUtcOffset(DateTime.UtcNow);
                for(int i=1;i<zones.Length;i++)
                    if(TimeZoneInfo.FindSystemTimeZoneById(zones[i]).GetUtcOffset(DateTime.UtcNow)==targetOffset)return i;
            }catch{}
        }
        return -1;
    }
    static string CompareLocation(int area,int zone,string country,string actualZone){
        if(area>0&&country.Length==2&&locales[area].Substring(3)!=country)return "出口国家与应用地区不同";
        if(zone>0&&actualZone!=""&&!string.Equals(actualZone,tzNames[zone],StringComparison.OrdinalIgnoreCase)){
            try{
                string winId;
                int idx=Array.IndexOf(tzNames,actualZone);
                if(idx>0)winId=zones[idx];
                else if(!ianaToWin.TryGetValue(actualZone,out winId))return "出口时区标识与选择的时区不同";
                if(TimeZoneInfo.FindSystemTimeZoneById(zones[zone]).GetUtcOffset(DateTime.UtcNow)!=TimeZoneInfo.FindSystemTimeZoneById(winId).GetUtcOffset(DateTime.UtcNow))return "出口时区与时区偏好不同";
            }catch{return "出口时区标识与选择的时区不同";}
        }
        if((area>0&&country.Length!=2)||(zone>0&&actualZone==""))return "无法完整核对出口地区和时区";
        return "";
    }
    void CompleteLine(Session s,string answer){
        s.Busy=false;if(s.Cancel.IsCancellationRequested)return;
        bool ok=!string.IsNullOrEmpty(answer);string ev=s.Health.Result(ok,uptime.ElapsedMilliseconds);
        string label=privacy?"固定线路":s.App.Name+" · "+s.Route;
        if(ok){
            CancelTimer(s);var parts=answer.Split('|');
            if(s.Ip!=""&&s.Ip!=parts[0])Notify("出口变化",label+" 出口地址已变化。",true);
            if(s.Ip!=parts[0]||parts.Length>3)s.DetectedZone=parts.Length>3?parts[3]:"";s.Ip=parts[0];s.Geo=parts.Length>1?parts[1]:"";
            if(ev=="restored")Notify("专线恢复",label+" 已恢复，不自动重开应用。",false);
            if(s.Launch){
                string conflict=CompareLocation(s.Area,s.Zone,parts.Length>2?parts[2]:"",s.DetectedZone);
                if(!preview&&conflict!=""&&!IsClaude(s.App)){
                    s.Busy=true;
                    var detail=privacy?"隐私模式已隐藏具体信息。":label+"\n设置地区  "+CityName(s.Area)+"    时区偏好  "+CityName(s.Zone)+"\n出口定位  "+(s.Geo==""?"未取得":s.Geo)+"  "+s.DetectedZone;
                    var result=OrbitNotice.Show(this,detail+"\n\n"+conflict+"。定位仅供参考，仍要启动吗？","星轨 · 启动前核对",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2);
                    s.Busy=false;
                    if(s.Cancel.IsCancellationRequested)return;
                    if(!s.Health.Verified||recheckAt>=0){Release(s);txt("网络已变化，请重新启动验证。");return;}
                    if(result!=DialogResult.Yes){Release(s);txt("已取消本次专线启动。");return;}
                }
                s.Launch=false;
                if(!s.App.Enabled||!apps.Contains(s.App)||Rule(s.App).Route!=s.Route||StrictIssue(s.App,Rule(s.App))!=""||AlreadyRunning(s.App)){Release(s);return;}
                try{s.Ready=true;bool tracked=StartOne(s.App,s);txt(label+(tracked?" · 已启动":" · 启动进程已移交，请核对出口。"));}
                catch{Release(s);txt(label+" · 未能启动，请检查程序路径。");return;}
            }
            if(guard.Enabled&&s.Group.Active)s.Health.Next=uptime.ElapsedMilliseconds+5000;
        }else{
            if(s.Launch){Release(s);txt(label+" 验证失败，未启动，不改用主线。");Notify("专线验证失败",label+" 未启动应用。",true);return;}
            if(ev=="offline"){
                drops++;Notify("专线异常",label+" · 重试原线路。",true);
                if(guard.Enabled&&!gentle&&s.Group.Active)EndFixed(s);
            }
            if(guard.Enabled&&gentle&&s.Group.Active&&s.Health.Failures==4){
                s.Deadline=uptime.ElapsedMilliseconds+10000;s.Health.Next=uptime.ElapsedMilliseconds+2000;
                if(!preview){
                    s.Warning=DialogBox("星轨 · 专线保护",400,190);s.Warning.TopMost=true;s.Warning.StartPosition=FormStartPosition.CenterScreen;
                    Note(s.Warning,label,20,15,355,35,18);
                    s.Seconds=Note(s.Warning,"将在 10 秒后关闭此应用",20,61,355,36,15);
                    ActionButton(s.Warning,"本次取消强退",20,119,355,delegate{CancelTimer(s);});
                    s.Warning.FormClosed+=delegate{s.Warning=null;s.Deadline=-1;};s.Warning.Show();
                }
            }
        }
        UpdateRows();
    }
}

