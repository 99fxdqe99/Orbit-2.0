using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Net.NetworkInformation;
using Microsoft.Win32;

public partial class ManagerForm {
    public class ModeSet{
        public Dictionary<string,AppRule> Rules=new Dictionary<string,AppRule>();
        public List<string> Selected=new List<string>();
        public string Saved;
    }
    public class Extras{
        public Dictionary<string,ModeSet> Modes=new Dictionary<string,ModeSet>();
        public Dictionary<string,string> Due=new Dictionary<string,string>();
    }
    Extras extras=new Extras();
    string SnapDir{get{return Path.Combine(baseDir,"OrbitSnapshots");}}
    string Stamp{get{return DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff");}}
    static bool IsClaude(AppItem a){
        return a!=null&&(string.Equals(Path.GetFileNameWithoutExtension(a.Path),"Claude",StringComparison.OrdinalIgnoreCase)||string.Equals(a.Name,"Claude",StringComparison.OrdinalIgnoreCase));
    }
    string StrictIssue(AppItem a,AppRule p){
        if(!IsClaude(a))return "";
        if(!File.Exists(a.Path))return "找不到 Claude 程序";
        if(string.IsNullOrEmpty(p.Route)||!ValidLine(p.Route))return "Claude 需要绑定有效的固定线路";
        if(Days(p.Route)<0)return "线路已超过记录的到期日，请核对";
        if(p.Area!=0||p.Zone>0)return "Claude 请选跟随系统的地区和时区";
        return "";
    }
    string FindDueKey(string name){
        if(string.IsNullOrEmpty(name))return null;
        if(extras.Due.ContainsKey(name))return name;
        foreach(var k in extras.Due.Keys)if(string.Equals(k,name,StringComparison.OrdinalIgnoreCase))return k;
        return null;
    }
    int Days(string name){
        DateTime due;string key=FindDueKey(name),value;
        if(key==null||!extras.Due.TryGetValue(key,out value)||!DateTime.TryParseExact(value,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out due))return int.MaxValue;
        return (due.Date-DateTime.Today).Days;
    }
    HashSet<string> dueSent=new HashSet<string>();
    void DueAlerts(){
        foreach(var name in routes.Keys){
            int left=Days(name);string key=FindDueKey(name);
            if(left>3||key==null||!dueSent.Add(name+"|"+extras.Due[key]+"|"+DateTime.Today.ToString("yyyyMMdd")))continue;
            Notify("星轨 · 线路有效期",(privacy?"有一条线路":name)+(left<0?" 已超过记录的到期日":left==0?" 今天到期":" 还有 "+left+" 天到期")+"，请核实服务状态。",true);
        }
    }
    ModeSet CaptureSet(){
        var m=new ModeSet{Saved=DateTime.Now.ToString("MM-dd HH:mm")};
        foreach(var a in apps){
            var r=Rule(a);m.Rules[a.Path]=new AppRule{Route=r.Route,Area=r.Area,Zone=r.Zone};
            if(a.Enabled)m.Selected.Add(a.Path);
        }return m;
    }
    bool ApplySet(ModeSet m){
        if(m==null||m.Rules==null||m.Rules.Count==0)return false;
        var map=new Dictionary<string,AppRule>(m.Rules,StringComparer.OrdinalIgnoreCase);
        var selected=new HashSet<string>(m.Selected??new List<string>(),StringComparer.OrdinalIgnoreCase);
        if(!apps.Any(a=>map.ContainsKey(a.Path)))return false;
        foreach(var a in apps){
            AppRule r;if(map.TryGetValue(a.Path,out r)&&r!=null&&r.Route!=""&&!ValidLine(r.Route))return false;
        }
        foreach(var a in apps){
            AppRule r;if(map.TryGetValue(a.Path,out r)&&r!=null)rules[a.Path]=new AppRule{Route=r.Route,Area=r.Area,Zone=r.Zone};
            a.Enabled=selected.Contains(a.Path);
        }
        RenderApps();return true;
    }
    bool Snapshot(){
        if(locked||!SaveConfig())return false;
        try{
            Directory.CreateDirectory(SnapDir);
            File.Copy(Vault,Path.Combine(SnapDir,Stamp+".orbit"),true);
            return true;
        }catch{return false;}
    }
    bool Restore(string path){
        if(locked||!File.Exists(path)||fixedApps.Count>0||(!preview&&launched.Active))return false;
        try{
            var raw=File.ReadAllBytes(path);
            var data=new JavaScriptSerializer().Deserialize<Storage>(Encoding.UTF8.GetString(ProtectedData.Unprotect(raw,null,DataProtectionScope.CurrentUser)));
            if(data==null||data.config==null||data.profiles==null||!data.profiles.ContainsKey(data.selected)||data.profiles.Values.Any(t=>t==null||t.Length!=5))return false;
            if(!Snapshot())return false;
            string tmp=Vault+"."+Guid.NewGuid().ToString("N");File.WriteAllBytes(tmp,raw);File.Replace(tmp,Vault,Vault+".bak");
            bool run=core!=null&&core.IsRunning;
            apps.Clear();rules.Clear();extras=new Extras();LoadConfig();LoadEnv();RenderApps();
            if(pick!=null)pick.Text=privacy?"已隐藏":current+"  ▾";
            slotHost.Box.Text=cfgHost;slotPort.Box.Text=cfgPort;slotUser.Box.Text=cfgUser;slotPass.Box.Text=cfgPass;slotListen.Box.Text=cfgListen;
            if(run&&ValidLine(current)&&PortOk(cfgListen))StartProxy();
            else if(run){ResetChecks();CloseChannels();{StopMobile();core.Stop();}core=null;}
            ApplyState();return true;
        }catch{return false;}
    }
    void ManageSets(){
        if(privacy||locked)return;
        using(var f=DialogBox("星轨 · 环境模板与快照",598,493)){
            Note(f,"环境模板",24,13,540,40,20);
            Note(f,"保存应用勾选、线路绑定和地区时区。切换后在下次启动应用时生效。",25,55,554,40,14);
            var sel=Picker(f,26,110,160,new[]{"工作","日常","开发"},0);
            var desc=Note(f,"",25,155,545,45,14);
            var files=new List<string>();var snaps=Picker(f,26,312,346,new[]{"暂无快照"},0);
            Action reload=delegate{
                files.Clear();if(Directory.Exists(SnapDir))files.AddRange(Directory.GetFiles(SnapDir,"*.orbit").OrderByDescending(x=>x));
                snaps.Items.Clear();foreach(string path in files)snaps.Items.Add(Path.GetFileNameWithoutExtension(path));
                if(files.Count==0)snaps.Items.Add("暂无快照");snaps.SelectedIndex=0;
            };reload();
            Action show=delegate{
                ModeSet m;
                desc.Text=extras.Modes.TryGetValue(sel.Text,out m)?m.Saved+" 保存    ·    已选 "+m.Selected.Count+" 个应用    ·    "+m.Rules.Count+" 项绑定":"尚未保存。先在主界面配置各应用，再把当前组合存入此模板。";
            };show();sel.SelectedIndexChanged+=delegate{show();};
            ActionButton(f,"保存当前组合",201,101,172,delegate{
                if(extras.Modes.ContainsKey(sel.Text)&&OrbitNotice.Show(f,"覆盖这套模板？会先保存快照。","环境模板",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
                if(!Snapshot()){desc.Text="快照未能保存。";return;}extras.Modes[sel.Text]=CaptureSet();if(SaveConfig())show();else desc.Text="保存失败。";reload();
            });
            ActionButton(f,"应用模板",382,101,185,delegate{
                ModeSet m;if(!extras.Modes.TryGetValue(sel.Text,out m))return;
                if(fixedApps.Count!=0||launched.Active){desc.Text="请先退出受管应用并释放专线。";return;}
                if(!Snapshot()||!ApplySet(m)){desc.Text="应用或线路已变化，或无法创建快照。未应用。";return;}
                desc.Text=SaveConfig()?"模板已应用。启动前请核对应用列表。":"配置保存失败。";reload();
            });
            Note(f,"本地加密快照",24,209,535,42,20);
            Note(f,"含线路凭据、应用列表、绑定、模板和有效期。仅当前 Windows 用户可读。\\n不包含浏览器资料、系统设置或单独保存的线路偏好。".Replace("\\n","\n"),25,248,548,55,14);
            ActionButton(f,"创建快照",381,304,187,delegate{desc.Text=Snapshot()?"快照已保存。":"保存失败。";reload();});
            ActionButton(f,"恢复选中快照…",24,370,545,delegate{
                if(files.Count==0||snaps.SelectedIndex<0)return;
                if(OrbitNotice.Show(f,"恢复会替换配置，运行中的主线可能断开。将先备份现有配置。继续吗？","星轨 · 恢复",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
                if(Restore(files[snaps.SelectedIndex])){txt("已恢复快照。");f.Close();}
                else OrbitNotice.Show(f,"请先退出受管应用并释放专线，或检查文件与权限。");
            });
            Note(f,"模板和快照只读取已保存的配置，不包含尚未提交的输入。",26,424,538,48,13);
            f.ShowDialog(this);
        }
    }
    public class PointSample{public long Ms;public string Time;}
    Dictionary<string,List<PointSample>> traces=new Dictionary<string,List<PointSample>>();
    string TraceFile{get{return Path.Combine(homeDir,"trend.bin");}}
    bool dirty;
    void LoadTraces(){
        if(preview)return;
        try{traces=new JavaScriptSerializer().Deserialize<Dictionary<string,List<PointSample>>>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(TraceFile),null,DataProtectionScope.CurrentUser)))??traces;}catch{}
    }
    void FlushTraces(){
        if(preview||!dirty)return;
        try{
            Directory.CreateDirectory(homeDir);
            var data=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(traces));
            File.WriteAllBytes(TraceFile+".tmp",ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser));
            if(File.Exists(TraceFile))File.Replace(TraceFile+".tmp",TraceFile,null);else File.Move(TraceFile+".tmp",TraceFile);
            dirty=false;
        }catch{}
    }
    List<PointSample> TraceOf(string line){
        string key=HashKey(line);
        if(!traces.ContainsKey(key))traces[key]=new List<PointSample>();
        return traces[key];
    }
    void Sample(string route,long ms){
        var list=TraceOf(route);list.Add(new PointSample{Ms=ms,Time=DateTime.Now.ToString("MM-dd HH:mm:ss")});
        while(list.Count>60)list.RemoveAt(0);dirty=true;
    }
    long recheckAt=-1;
    int networkEpoch;
    void WatchNetwork(){
        if(preview)return;
        LoadTraces();DueAlerts();
        NetworkChange.NetworkAddressChanged+=AddressEvent;
        NetworkChange.NetworkAvailabilityChanged+=AvailabilityEvent;
        SystemEvents.PowerModeChanged+=WakeEvent;
    }
    void StopWatchers(){
        if(preview)return;NetworkChange.NetworkAddressChanged-=AddressEvent;
        NetworkChange.NetworkAvailabilityChanged-=AvailabilityEvent;SystemEvents.PowerModeChanged-=WakeEvent;FlushTraces();
    }
    void AddressEvent(object sender,EventArgs e){QueueRetest();}
    void AvailabilityEvent(object sender,NetworkAvailabilityEventArgs e){QueueRetest();}
    void WakeEvent(object sender,PowerModeChangedEventArgs e){if(e.Mode==PowerModes.Resume)QueueRetest();}
    void QueueRetest(){
        try{BeginInvoke(new Action(delegate{
            if(quitting)return;
            if(Access.Lan){StopMobile();UpdatePhoneHint();Notify("星轨 · 手机共享已关闭","网络发生变化，请确认当前网络后重新开启共享。",false);}else if(recheckAt<0)Notify("星轨 · 网络变化","检测到网络变化或电脑唤醒，将重新核对活动线路。",false);
            networkEpoch++;recheckAt=uptime.ElapsedMilliseconds+3000;
            if(pending!=null){pending.Cancel();pending=null;}
            health.Verified=false;ClearIP();
            foreach(var s in fixedApps.Values){s.Health.Verified=false;}
            UpdateRows();
        }));}catch{}
    }
    void Maintenance(int n){
        if(n%30==0){DueAlerts();FlushTraces();}
        if(recheckAt<0||uptime.ElapsedMilliseconds<recheckAt)return;
        recheckAt=-1;phoneIp="";UpdatePhoneHint();AuditNetwork();health.Next=0;exitIp="-";geoText="";
        foreach(var s in fixedApps.Values){s.Health.Next=0;s.Geo="";}
        ApplyState();
    }
}

