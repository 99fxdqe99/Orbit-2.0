using System;
using System.Net;
using System.Windows.Forms;
using System.Threading;
using System.IO;
using System.Text;
using System.Drawing;
using System.Diagnostics;
using System.Web.Script.Serialization;
using System.Collections.Generic;

class LineHealth {
    public int Failures;
    public bool Verified;
    public long Next;
    public string Result(bool success,long now) {
        if(success){
            string change=Failures>0?"restored":!Verified?"ready":"";
            Verified=true;Failures=0;Next=now+30000;return change;
        }
        Failures=Math.Min(999,Failures+1);
        Next=now+1000*Math.Min(60,5<<Math.Min(4,Failures-1));
        return Failures==1?"offline":"";
    }
}
public partial class ManagerForm {
    readonly Stopwatch uptime=Stopwatch.StartNew();
    long probeMs,onlineSince,lastSuccess;
    LineHealth health=new LineHealth();
    CancellationTokenSource pending;
    GlassButton retry;
    NotifyIcon tray;
    void ResetChecks(){CancelDeadline();
        if(pending!=null){pending.Cancel();pending=null;}
        health=new LineHealth();probeMs=0;onlineSince=uptime.ElapsedMilliseconds;ClearIP();
    }
    const string RunKeyPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValueName="Orbit2";
    static bool IsAutoStart(){
        try{using(var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKeyPath)){
            if(k==null)return false;
            var v=k.GetValue(RunValueName) as string;
            return !string.IsNullOrEmpty(v)&&v.IndexOf(Application.ExecutablePath,StringComparison.OrdinalIgnoreCase)>=0;
        }}catch{return false;}
    }
    bool SetAutoStart(bool on){
        try{using(var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKeyPath)){
            if(on)k.SetValue(RunValueName,"\""+Application.ExecutablePath+"\"");
            else k.DeleteValue(RunValueName,false);
            return true;
        }}catch{return false;}
    }
    void InitTray(){
        if(preview||IsDisposed||tray!=null)return;
        try{
            tray=new NotifyIcon{Icon=Icon??SystemIcons.Application,Text="星轨 2.0",Visible=true};
            EventHandler activate=delegate{Show();WindowState=FormWindowState.Normal;Activate();};
            tray.DoubleClick+=activate;tray.BalloonTipClicked+=activate;
            var menu=new ContextMenuStrip{Font=Ui.F(14)};
            menu.Items.Add("打开主窗口",null,activate);
            var hideItem=new ToolStripMenuItem("隐藏到托盘");
            hideItem.Click+=delegate{if(Visible)Hide();else activate(this,EventArgs.Empty);};
            var bootItem=new ToolStripMenuItem("开机自动启动");
            bootItem.Click+=delegate{
                bool next=!IsAutoStart();
                if(SetAutoStart(next))txt(next?"已开启开机自动启动。":"已关闭开机自动启动。");
                else txt("无法修改开机启动项，请检查系统权限。");
            };
            menu.Items.Add(hideItem);
            menu.Items.Add(bootItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出星轨",null,delegate{activate(this,EventArgs.Empty);Close();});
            menu.Opening+=delegate{hideItem.Text=Visible?"隐藏到托盘":"显示主窗口";bootItem.Checked=IsAutoStart();};
            tray.ContextMenuStrip=menu;
        }catch{}
    }
    void Notify(string title,string body,bool warn){
        if(preview||IsDisposed)return;
        try{
            if(tray==null)InitTray();
            if(tray!=null)tray.ShowBalloonTip(4500,privacy?"星轨 · 隐私模式":title,privacy?(warn?"有异常，请打开星轨核对。":"状态已更新，请打开星轨查看。"):body,warn?ToolTipIcon.Warning:ToolTipIcon.Info);
        }catch{}
    }
    void UpdateStatus(bool run){
        if(retry==null)return;
        UpdateIPState();
        UpdateOrb();
        retry.Visible=run&&health.Failures>0;exposure.Width=retry.Visible?134:240;
        retry.Enabled=pending==null;
        lblLog.Width=217;
        if(core!=null&&health.Failures!=0){
            int left=(int)Math.Max(0,(health.Next-uptime.ElapsedMilliseconds+999)/1000);
            lblState.ForeColor=Ui.C(0xAF3924);
            lblState.Text="连接异常";
            lblGeo.Text=pending!=null?"正在重新连接…":left+" 秒后自动重试";
            lblExit.Text="—";
        }else if(run&&!health.Verified){lblState.Text="检测中";lblState.ForeColor=Ui.Blue;}
    }
    void RefreshUi(){if(recheckAt>=0)return;CheckDeadline();
        if(core!=null&&!core.IsRunning&&(health.Failures==0||uptime.ElapsedMilliseconds>=health.Next)){
            if(pending!=null){pending.Cancel();pending=null;}
            if(core.Start()){health.Next=0;ApplyState();}
            else{
                string ev=health.Result(false,uptime.ElapsedMilliseconds);
                if(ev=="offline")OnLost("本地监听已中断，正在重试。");
                FailureStep();txt("本地端口不可用，稍后自动重试。");ApplyState();return;
            }
        }
        bool run=core!=null&&core.IsRunning;
        launched.Prune();
        if(guard.Enabled&&launched.Active&&health.Failures==0&&health.Verified)
            health.Next=Math.Min(health.Next,lastSuccess+5000);
        if(!run||pending!=null||uptime.ElapsedMilliseconds<health.Next){UpdateStatus(run);return;}
        ProxyCore session=core;var cancel=new CancellationTokenSource();pending=cancel;
        string previous=exitIp,region=geoText;
        UpdateStatus(true);
        ThreadPool.QueueUserWorkItem(delegate {
            var watch=Stopwatch.StartNew();string answer=null;
            try{answer=Probe(session.ListenPort,previous,region,cancel.Token);}catch{}
            try{
                BeginInvoke(new Action(delegate{
                    try{
                        if(pending!=cancel||session!=core||cancel.IsCancellationRequested)return;
                        pending=null;probeMs=answer==null?0:watch.ElapsedMilliseconds;Sample(current,answer==null?-1:probeMs);FinishCheck(answer);
                    }finally{cancel.Dispose();}
                }));
            }catch{cancel.Dispose();}
        });
    }
    void FinishCheck(string answer){
        bool ok=!string.IsNullOrEmpty(answer);
        string ev=health.Result(ok,uptime.ElapsedMilliseconds);
        if(ev=="ready"||ev=="restored")onlineSince=uptime.ElapsedMilliseconds;
        if(ok){
            CancelDeadline();lastSuccess=uptime.ElapsedMilliseconds;
            string[] parts=answer.Split('|');exitIp=parts[0];ExitChanged(exitIp);geoText=parts.Length>1?parts[1]:"";
            if(ev=="restored"){Log("线路已恢复。");Notify("转发已恢复","出口检测通过，线路可以继续使用。",false);}
            else if(ev=="ready")txt("已检测到出口 IP，可以启动所选应用。");
            else if(lastMsg.StartsWith("出口检测失败"))txt("出口检测已恢复正常。");
        }else{
            string reason=core!=null&&core.LastError.Contains("认证")?"请检查代理账号和密码。":"请检查代理或网络。";
            if(ev=="offline")OnLost("出口检测失败。"+reason);FailureStep();
            
        }
        ApplyState();
    }
    static string Probe(int port,string previous,string region,CancellationToken cancel){
        string ip=null;
        try{
            ip=ReadCheck("https://api.ipify.org",port,cancel).Trim();
            IPAddress valid;
            if(!IPAddress.TryParse(ip,out valid)||ip.Length>45)ip=null;
        }catch{ip=null;}
        if(cancel.IsCancellationRequested)return null;
        if(ip!=null&&ip==previous)return ip+"|"+region;
        try{
            // Existing geolocation provider. Use it for the first lookup, a changed IP or as a fallback.
            string body=ReadCheck("http://ip-api.com/json/?lang=zh-CN&fields=status,country,countryCode,regionName,city,timezone,query",port,cancel);
            var data=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(body);
            string addr=Convert.ToString(data["query"]);IPAddress valid;
            if(IPAddress.TryParse(addr,out valid)&&(ip==null||ip==addr)){
                var names=new List<string>();
                foreach(string key in new[]{"country","regionName","city"})if(data.ContainsKey(key)){
                    string v=Convert.ToString(data[key]);if(v.Length>0&&v.Length<=50&&!names.Contains(v))names.Add(v);
                }
                return addr+"|"+string.Join(" · ",names)+"|"+(data.ContainsKey("countryCode")?Convert.ToString(data["countryCode"]):"")+"|"+(data.ContainsKey("timezone")?Convert.ToString(data["timezone"]):"");
            }
        }catch{}
        return ip==null?null:ip+"|";
    }
    static string ReadCheck(string url,int port,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.Proxy=new WebProxy("http://127.0.0.1:"+port,false);
        req.Timeout=6500;req.ReadWriteTimeout=6500;req.AllowAutoRedirect=false;req.KeepAlive=false;
        req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        using(cancel.Register(req.Abort))
        using(var response=(HttpWebResponse)req.GetResponse())
        using(var sr=new StreamReader(response.GetResponseStream(),Encoding.UTF8)){
            if(response.StatusCode!=HttpStatusCode.OK)throw new IOException();
            char[] buf=new char[65536];int n=sr.ReadBlock(buf,0,buf.Length);
            return new string(buf,0,n);
        }
    }
}


public partial class ManagerForm {
    System.Windows.Forms.Label exposure;
    string findings="正在检查当前网络与 Windows 防火墙…",previousRisk="";
    bool readingProfile;
    int profiles,disabledProfiles;
    bool profileReady,profileError;
    void AuditNetwork(){
        if(preview||readingProfile)return;
        readingProfile=true;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate{
            int active=0,off=0;bool failed=false;
            object fw=null;
            try{
                var type=Type.GetTypeFromProgID("HNetCfg.FwPolicy2",true);
                fw=Activator.CreateInstance(type);
                var get=System.Reflection.BindingFlags.GetProperty;
                active=(int)type.InvokeMember("CurrentProfileTypes",get,null,fw,null);
                foreach(int i in new[]{1,2,4})
                    if((active&i)!=0&&!(bool)type.InvokeMember("FirewallEnabled",get,null,fw,new object[]{i}))off|=i;
                if((active&7)==0)failed=true;
            }catch{failed=true;}
            finally{if(fw!=null)System.Runtime.InteropServices.Marshal.ReleaseComObject(fw);}
            try{BeginInvoke(new System.Action(delegate{
                readingProfile=false;profiles=active;disabledProfiles=off;profileError=failed;profileReady=true;RenderExposure();
            }));}catch{}
        });
    }
    void RenderExposure(){
        if(!profileReady||exposure==null)return;
        bool shared=Sharing||(core!=null&&core.IsRunning&&core.ListenAddress=="0.0.0.0");
        bool pub=(profiles&4)!=0;
        bool high=disabledProfiles!=0||(shared&&pub);
        string title=disabledProfiles!=0?"防火墙关闭":shared&&pub?"公用网络共享":profileError?"检查不完整":shared?"局域网监听":"未见异常";
        string risk=disabledProfiles!=0?"当前有网络的 Windows 防火墙已关闭，请检查防火墙设置。":"";
        if(shared)risk+=(pub?" 公用网络下正在监听局域网地址，建议停止转发或切换到可信网络。":" 转发端口监听局域网地址，请仅在可信网络使用。");
        if(profileError)risk+=" 无法完整读取网络或防火墙状态。";
        findings="当前网络　"+(profileError?"状态不完整":(pub?"公用 ":"")+((profiles&2)!=0?"专用 ":"")+((profiles&1)!=0?"域网络":""))+
            "\nWindows 防火墙　"+(disabledProfiles!=0?"存在已关闭的配置":profileError?"未知":"活动配置均开启")+
            "\n星轨转发　"+(shared?"监听局域网地址":"未开启共享")+
            "\n\n"+risk.Trim()+"\n\n仅检查本机设置，未验证外网可达性，也未检查其他软件。";
        exposure.Text="●  本机检查 · "+title;
        exposure.ForeColor=Ui.C(high?0xFF827A:shared||profileError?0xF4C375:0x87EBB6);
        string key=disabledProfiles+"-"+shared+"-"+pub+"-"+profileError;
        if(key!=previousRisk&&risk.Length>0)Notify("星轨 · "+title,risk.Trim(),high);
        previousRisk=key;
    }
}


