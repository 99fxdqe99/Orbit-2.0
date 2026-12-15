using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;

public partial class ManagerForm {
    Label lblState,lblExit,lblLocal,lblGeo,lblLog,lblPhone,lblCount;
    Slot slotHost,slotPort,slotListen,slotUser,slotPass;
    GlassButton btnSave,btnLaunch,btnEye,btnCopyPhone,btnStop;
    GlassList listPanel;
    ToolTip tip=new ToolTip {AutoPopDelay=14000,InitialDelay=500,ReshowDelay=150};
    string[] edit;
    string lastMsg="新手 3 步：① 粘贴代理点「启动转发」→ ② 右侧打开应用开关 → ③ 点「启动所选应用」。";
    string phoneIp="";
    bool privacy=false, preview=false;
    Bitmap wallpaper,plain;
    Label Caption(string text,int x,int y,int w,int h,int size,bool bold,Color c){
        var l=new CaptionLabel{BackColor=Color.Transparent,Text=text,AutoSize=false,Font=Ui.F(size,bold),ForeColor=c,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false};
        l.SetBounds(x,y,w,h);Controls.Add(l);return l;
    }
    GlassButton Btn(string text,string glyph,int style,int x,int y,int w,int h,EventHandler action,string hint){
        var b=new GlassButton{Glyph=glyph,Text=text,Style=style,Font=Ui.F(style==1||style==2?15:14,style==1||style==2),AccessibleName=hint};
        b.SetBounds(x,y,w,h);b.Click+=action;Controls.Add(b);tip.SetToolTip(b,hint);return b;
    }
    Slot Field(string name,string val,string placeholder,int x,int y,int w){
        Caption(name,x+3,y-23,w,20,13,false,Ui.Sub);
        var field=new Slot(name,val,placeholder,w);field.Location=new Point(x,y);Controls.Add(field);return field;
    }
    void BeginDrag(object sender,MouseEventArgs e){
        if(e.Button==MouseButtons.Left&&e.Y<63){ ReleaseCapture(); SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero); }
    }
    Dial dial;
    bool editMode;
    List<Control> fieldsUi=new List<Control>(),dash=new List<Control>();
    GlassButton settings;
    System.Windows.Forms.Timer anim;
    void LayoutOrbit(){
        if(dial==null||sheet==null||ipSheet==null)return;
        bool main=!sheet.Visible&&!ipSheet.Visible;BackgroundImage=main?wallpaper:plain;
        foreach(Control c in Controls)if(c!=sheet&&c!=ipSheet&&c.Top>=65&&c.Top<560)c.Visible=main;
        foreach(Control c in fieldsUi)c.Visible=main&&editMode;
        foreach(Control c in dash)c.Visible=main&&!editMode;
        pick.Visible=main;
        if(editMode)pick.SetBounds(217,115,165,36);else pick.SetBounds(87,365,254,40);
        btnStop.Visible=main&&!editMode&&core!=null;
        btnSave.Visible=main&&(editMode||core==null);
        btnSave.SetBounds(editMode?45:116,editMode?485:493,editMode?338:194,46);
        settings.Text=editMode?"返回连接":"线路管理";
    }
    void DialUpdate(){
        if(dial==null)return;
        bool on=core!=null&&health.Verified&&health.Failures==0;
        var span=TimeSpan.FromMilliseconds(preview?5208000:Math.Max(0,uptime.ElapsedMilliseconds-onlineSince));
        dial.Time=on?((int)span.TotalHours).ToString("00")+span.ToString(@"\:mm\:ss"):"00:00:00";
        dial.Tint=core==null?Ui.Sub:on?Ui.C(0x87EBB6):health.Failures>0?Ui.C(0xFF756E):Ui.C(0xF7C770);
        dial.State=on?"●  已连接":lblState.Text;
        string region=lblGeo.Text;
        if(on&&region.Length>11)region=region.Split('·')[0].Trim();
        dial.Detail=privacy?"隐私模式":region+(on&&probeMs>0?"   ·   "+probeMs+" ms":"");
        var d=on&&!privacy&&ipSheet!=null&&ipSheet.Data!=null&&ipSheet.Data.Ip==exitIp?ipSheet.Data:null;
        dial.Quality="IP 干净度  "+(privacy?"已隐藏":checking!=null?"检测中":d==null?"未检测":d.Score<0?"暂无评分":(100-d.Score)+" / 100");
        dial.Warn=d!=null&&!d.Verdict.StartsWith("低风险");
        dial.Flag=d==null?"":d.Verdict.Split('·')[0].Trim();
        dial.Angle=preview?-40:core==null?-90:(float)(uptime.ElapsedMilliseconds%12000)*.03f-90;dial.Invalidate();
    }
    void BuildUi(){
        SuspendLayout(); Text="星轨 2.0 预发布版 · ORBIT by LIDE";Font=Ui.F(14);AutoScaleMode=AutoScaleMode.None;
        ClientSize=new Size(884,612);StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.None;
        DoubleBuffered=true;KeyPreview=true;BackColor=Ui.C(0x111211);MouseDown+=BeginDrag;
        try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch{}
        using(var path=Ui.Round(new RectangleF(0,0,884,612),22))Region=new Region(path);
        wallpaper=Ui.Backdrop(884,612);plain=(Bitmap)wallpaper.Clone();
        using(var gr=Graphics.FromImage(wallpaper)){Ui.Ready(gr);Ui.Plate(gr,new Rectangle(430,84,426,462),22,Ui.C(0x202120),Ui.C(0x191A19),Ui.C(0x303230));}
        settings=Btn("线路管理","settings",0,190,14,115,36,delegate{if(sheet.Visible)ShowPlans(false);if(ipSheet.Visible)ShowIP(false);editMode=!editMode;LayoutOrbit();},"线路管理");BackgroundImage=wallpaper;BackgroundImageLayout=ImageLayout.None;
        btnEye=Btn("隐私模式","eye",0,652,14,114,36,delegate{privacy=!privacy;ApplyPrivacy();},"隐藏或显示连接信息  F1 / F9");
        Btn("","min",3,778,15,34,34,delegate{WindowState=FormWindowState.Minimized;},"最小化");
        Btn("","close",3,820,15,34,34,delegate{Close();},"关闭");
        KeyDown+=delegate(object s,KeyEventArgs e){
            if(e.KeyCode==Keys.F9||(e.KeyCode==Keys.F1&&!f1Registered)){privacy=!privacy;ApplyPrivacy();e.SuppressKeyPress=true;}
        };
        dial=new Dial();dial.Cursor=Cursors.Hand;dial.Click+=delegate{if(!privacy)ShowIP(true);};tip.SetToolTip(dial,"点击查看 IP 质量报告与历史");dial.SetBounds(68,73,292,292);Controls.Add(dial);dash.Add(dial);
        lblState=new Label();lblGeo=new Label();
        dash.Add(Caption("主线出口 IP",49,421,140,20,13,false,Ui.Sub));
        lblExit=Caption("",49,442,157,28,16,true,Ui.Ink);lblExit.Font=Ui.F(16,true,"Segoe UI");dash.Add(lblExit);
        dash.Add(PhoneLink());
        lblPhone=Caption("",219,442,171,28,16,true,Ui.Ink);lblPhone.Font=Ui.F(16,true,"Segoe UI");dash.Add(lblPhone);
        btnCopyPhone=Btn("","copy",0,355,414,34,34,delegate{
            if(privacy)return;try{Clipboard.SetText(lblPhone.Text);txt("已复制手机连接地址。");}catch{txt("剪贴板暂时不可用，请稍后重试。");}
        },"复制手机连接地址");
        dash.Add(btnCopyPhone);
        int first=Controls.Count;
        Caption("连接设置",46,115,200,37,21,true,Ui.Ink);
        lblLocal=Caption("",47,158,300,24,13,false,Ui.Sub);
        slotHost=Field("代理地址",cfgHost,"IP / 域名，或直接粘贴整串代理",45,219,228);
        slotPort=Field("服务端口",cfgPort,"端口",281,219,102);
        slotUser=Field("用户名",cfgUser,"选填",45,303,162);
        slotPass=Field("密码",cfgPass,"选填",215,303,168);
        slotPass.Box.UseSystemPasswordChar=true;
        slotListen=Field("本地端口   ·   通常保留默认值",cfgListen,"8899",45,387,338);
        Btn("第一次使用？查看连接步骤","info",0,45,437,338,38,delegate{Guide();},"星轨不提供线路，请准备自己的 HTTP 代理");
        for(int i=first;i<Controls.Count;i++)fieldsUi.Add(Controls[i]);GuardUI();SetupTools();
        slotListen.Box.MaxLength=slotPort.Box.MaxLength=5;
        slotListen.Box.TextChanged+=delegate{UpdatePhoneHint();};
        int lastHostLen=cfgHost.Length;
        slotHost.Box.TextChanged+=delegate{
            string now=slotHost.Box.Text;
            int diff=now.Length-lastHostLen;
            lastHostLen=now.Length;
            if(privacy||preview||parsingProxy||diff<4)return;
            ApplyParsedProxy(now);
        };
        btnSave=Btn("启动转发","power",1,44,491,340,50,delegate{if(!editMode&&(cfgHost==""||!PortOk(cfgPort))){editMode=true;LayoutOrbit();return;}if(OnSaveClick()&&core!=null&&core.IsRunning){editMode=false;LayoutOrbit();}},"保存设置并启动转发");
        btnStop=Btn("停止转发","power",2,143,491,142,45,delegate{
            if(core!=null){ResetChecks();CloseChannels();launched.Dispose();{StopMobile();core.Stop();}core=null;exitIp="-";geoText="";ApplyState();txt("转发已停止，相关应用可能需要重新启动。");}
        },"停止本地转发");
        Caption("应用列表",454,97,95,36,17,true,Ui.Ink);lblCount=Caption("",542,101,82,28,13,false,Ui.Sub);
        Btn("网络配置","",2,627,97,101,36,delegate{EnvironmentPanel();},"管理时区和同线路浏览器");Btn("添加应用","plus",0,730,97,109,36,delegate{AddMenu();},"添加常用 AI 应用，或拖入程序与快捷方式");
        listPanel=new GlassList(); listPanel.SetBounds(445,145,396,270);Controls.Add(listPanel);
        btnLaunch=Btn("启动所选应用","launch",2,450,480,386,49,delegate{LaunchChecked();},"通过本地转发启动所选应用");
        exposure=Caption("●  本机检查 · 检测中",525,569,137,34,13,false,Ui.Sub);
        exposure.Cursor=Cursors.Hand;exposure.TextAlign=System.Drawing.ContentAlignment.MiddleCenter;
        exposure.Click+=delegate{AuditNetwork();OrbitNotice.Show(this,findings,"星轨 · 本机暴露风险",MessageBoxButtons.OK,MessageBoxIcon.Information);};
        tip.SetToolTip(exposure,"查看本机风险与建议");
        lblLog=Caption("",53,569,217,34,13,false,Ui.Sub);
        accessBtn=Btn("权限","settings",2,773,569,86,34,delegate{Permissions();},"权限与共享");retry=Btn("立即重试","again",0,661,569,108,34,delegate{health.Next=0;RefreshUi();},"立即重试线路");
        Btn("环境体检","scan",2,279,569,120,35,delegate{Center();},"核对环境、查看趋势、管理模板与快照");
        PlanUi();OrbUi();IPUi();RouteUI();
        dash.Add(pick);editMode=cfgHost.Length==0;
        UpdatePhoneHint(); ApplyState();ShowLog();
        anim=new System.Windows.Forms.Timer{Interval=50};anim.Tick+=delegate{if(WindowState!=FormWindowState.Minimized&&dial.Visible)DialUpdate();};
        if(!preview)anim.Start();
        ResumeLayout(false);ActiveControl=btnEye;
    }
    void UpdatePhoneHint(){
        if(lblPhone==null)return;
        if(phoneIp.Length==0)phoneIp=preview?"192.0.2.26":BestLocalIp();
        string port=core!=null&&core.IsRunning?core.ListenPort.ToString():slotListen.Box.Text.Trim();
        UpdateMobile();lblPhone.Text=!preview&&!Sharing?"共享未开启":privacy?"•••.•••.•••.••• : ••••":phoneIp+":"+(Sharing?mobile.ListenPort.ToString():PortOk(port)?port:"—");
        btnCopyPhone.Enabled=(Sharing||preview)&&!privacy&&PortOk(port);
    }
    void ApplyPrivacy(){
        if(slotHost==null)return;
        if(privacy&&!preview){
            var open=new List<Form>();
            foreach(Form f in Application.OpenForms)if(f!=this&&f!=orb&&!f.IsDisposed)open.Add(f);
            foreach(var f in open)try{f.Close();}catch{}
        }
        pick.Enabled=!privacy;pick.Text=privacy?"已隐藏":current+"  ▾";btnPlans.Enabled=!privacy;btnIP.Enabled=!privacy;if(privacy&&sheet.Visible)ShowPlans(false);if(privacy&&ipSheet.Visible)ShowIP(false);
        var fields=new[]{slotHost,slotPort,slotUser,slotPass,slotListen};
        if(privacy)edit=Array.ConvertAll(fields,f=>f.Box.Text);
        for(int i=0;i<fields.Length;i++){
            fields[i].Box.ReadOnly=privacy;fields[i].Box.TabStop=!privacy;
            fields[i].Box.Text=privacy?"•••••":edit[i];
        }
        btnEye.Text=privacy?"显示信息":"隐私模式";btnEye.Glyph=privacy?"hide":"eye";
        btnSave.Enabled=!privacy;btnEye.Invalidate();UpdateRows();ApplyState();ShowLog();
    }
    void ApplyState(){
        bool run=core!=null&&core.IsRunning;
        lblState.Text=run?"转发中":"未启动";lblState.ForeColor=run?Ui.C(0x16764A):Ui.Ink;
        lblLocal.Text=privacy?"本地端口  ••••":"本地端口  "+(run?core.ListenPort.ToString():cfgListen);
        lblExit.Text=!run?"—":privacy?"•••.•••.•••.•••":exitIp=="-"?"…":exitIp;
        lblGeo.Text=privacy?"已隐藏连接信息":!run?"启动后检测":exitIp=="-"?"检测中":geoText;
        btnSave.Text=run?"保存并应用":"启动转发";btnSave.Glyph=run?"again":"power";
        LayoutOrbit();
        if(btnLaunch.Style!=(run?1:2)){btnLaunch.Style=run?1:2;btnLaunch.Invalidate();}
        UpdatePhoneHint();UpdateStatus(run);DialUpdate();UpdateRows();
    }
    void UpdateCount(){
        int n=apps.FindAll(a=>a.Enabled).Count;
        lblCount.Text="已选 "+n+" / "+apps.Count;
        btnLaunch.Text=n==0?"启动所选应用":"启动所选应用  ("+n+")";
    }
    void RenderApps(){
        listPanel.SuspendLayout();listPanel.AutoScrollPosition=Point.Empty;
        while(listPanel.Controls.Count>0)listPanel.Controls[0].Dispose();
        int y=0, step=apps.Count>4?54:66;
        foreach(AppItem item in apps){
            var a=item;var row=new ToggleRow(a);
            row.SetBounds(0,y,listPanel.Width-(apps.Count>5?SystemInformation.VerticalScrollBarWidth:0),step);
            row.Configure+=delegate{EditBinding(a);};row.Changed+=delegate{SaveConfig();UpdateCount();txt((a.Enabled?"已选择 ":"已取消选择 ")+a.Name);};
            row.Remove+=delegate{if(privacy)return;
                if(OrbitNotice.Show(this,"从列表移除「"+a.Name+"」？原程序将保留。","移除应用",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
                if(fixedApps.ContainsKey(a.Path)||MainRunning(a)){txt("请先退出应用并释放专线。");return;}rules.Remove(a.Path);apps.Remove(a);SaveConfig();RenderApps();txt("已从列表移除 "+a.Name);
            };
            tip.SetToolTip(row,"点击中间的线路卡片，选择固定线路、地区和应用时区。");
            listPanel.Controls.Add(row);y+=step;
        }
        if(apps.Count==0){
            var empty=new Label{Text="点击「添加应用」选择要转发的程序",TextAlign=ContentAlignment.MiddleCenter,ForeColor=Ui.Sub,BackColor=Color.Transparent,Dock=DockStyle.Fill};
            listPanel.Controls.Add(empty);
        }
        UpdateCount();UpdateRows();listPanel.ResumeLayout(true);
    }
    void ShowLog(){lblLog.Text=privacy?"隐私模式已开启，连接信息与运行消息已隐藏。":lastMsg;tip.SetToolTip(lblLog,lblLog.Text);}
    void txt(string msg){
        if(IsDisposed||Disposing||lblLog==null)return;
        if(InvokeRequired){try{BeginInvoke(new Action(delegate{txt(msg);}));}catch{}return;}
        lastMsg=msg;ShowLog();
    }
    void Guide(){using(var f=new FirstGuide())f.ShowDialog(this);}
    static string HostError(string host){
        if(host=="")return "请填写自己的 HTTP 或 SOCKS5 代理地址。";
        if(host.StartsWith("https://",StringComparison.OrdinalIgnoreCase))return "暂不支持 TLS 加密的 HTTPS 上游。已取消保存，请核对服务协议。";
        if(host.StartsWith("socks5h://",StringComparison.OrdinalIgnoreCase))host=host.Substring(10);
        else if(host.StartsWith("socks5://",StringComparison.OrdinalIgnoreCase))host=host.Substring(9);
        if(host=="")return "请填写代理服务器域名或 IP。";
        if(host.Contains("://")||host.IndexOfAny(new[]{'/','@','?','#','\\'})>=0)return "只填域名或 IP（SOCKS5 可加 socks5://），端口和账号请勿放进地址栏。";
        if(host.Contains(":")&&Uri.CheckHostName(host)!=UriHostNameType.IPv6)return "请把冒号后的端口填入右侧「服务端口」。";
        if(Uri.CheckHostName(host)==UriHostNameType.Unknown)return "地址格式不正确，请核对域名或 IP。";
        return "";
    }
    bool InputError(Slot field,string message){
        txt(message);if(!preview)OrbitNotice.Show(this,message,"请核对连接设置");
        field.Box.Focus();return false;
    }
    void RestoreLine(string[] old){
        cfgHost=old[0];cfgPort=old[1];cfgUser=old[2];cfgPass=old[3];cfgListen=old[4];
        routes[current]=old;
    }
    bool parsingProxy;
    static bool TryParseProxyLine(string raw,out string host,out string port,out string user,out string pass){
        host=port=user=pass="";
        if(string.IsNullOrWhiteSpace(raw))return false;
        string s=raw.Trim();
        if(s.IndexOfAny(new[]{'\r','\n'})>=0)return false;
        bool socks=false;
        if(s.StartsWith("socks5h://",StringComparison.OrdinalIgnoreCase)){socks=true;s=s.Substring(10);}
        else if(s.StartsWith("socks5://",StringComparison.OrdinalIgnoreCase)){socks=true;s=s.Substring(9);}
        else if(s.StartsWith("http://",StringComparison.OrdinalIgnoreCase)){s=s.Substring(7);}
        else if(s.StartsWith("https://",StringComparison.OrdinalIgnoreCase))return false;
        else if(s.Contains("://"))return false;
        if(Uri.CheckHostName(s)==UriHostNameType.IPv6)return false;
        int first=s.StartsWith("[")?s.IndexOf("]:",StringComparison.Ordinal)+1:s.IndexOf(':');
        int second=first>0?s.IndexOf(':',first+1):-1;
        bool tuple=second>first&&PortOk(s.Substring(first+1,second-first-1))&&s.IndexOf(':',second+1)>=0;
        if(!tuple&&s.EndsWith("/"))s=s.Substring(0,s.Length-1);
        if(!tuple&&s.Contains("/"))return false;
        int at=tuple?-1:s.LastIndexOf('@');
        if(at>0){
            string cred=s.Substring(0,at),addr=s.Substring(at+1);
            int c=cred.IndexOf(':');
            if(c>=0){user=Uri.UnescapeDataString(cred.Substring(0,c));pass=Uri.UnescapeDataString(cred.Substring(c+1));}
            else user=Uri.UnescapeDataString(cred);
            int br=addr.LastIndexOf(']'),colon=addr.LastIndexOf(':');
            if(colon<=0||colon<br)return false;
            host=addr.Substring(0,colon);port=addr.Substring(colon+1);
        }else{
            if(s.StartsWith("[")){
                int br=s.IndexOf(']');
                if(br<2||br+2>=s.Length||s[br+1]!=':')return false;
                host=s.Substring(0,br+1);
                string rest=s.Substring(br+2);
                int c2=rest.IndexOf(':');
                if(c2<0){port=rest;}
                else{
                    port=rest.Substring(0,c2);
                    string up=rest.Substring(c2+1);
                    int c3=up.IndexOf(':');
                    if(c3>=0){user=up.Substring(0,c3);pass=up.Substring(c3+1);}else user=up;
                }
            }else{
                string[] parts=s.Split(new[]{':'},4);
                if(parts.Length==2&&PortOk(parts[1])){host=parts[0];port=parts[1];}
                else if(parts.Length==4&&PortOk(parts[1])){host=parts[0];port=parts[1];user=parts[2];pass=parts[3];}
                else return false;
            }
        }
        foreach(char ch in user+pass)if(char.IsControl(ch))return false;
        if(user.Contains(":")&&!socks)return false;
        host=host.Trim();port=port.Trim();
        if(!PortOk(port)||Uri.CheckHostName(host.Trim('[',']'))==UriHostNameType.Unknown)return false;
        if(socks)host="socks5://"+host;
        return true;
    }
    bool ApplyParsedProxy(string raw){
        string h,p,u,pw;
        if(!TryParseProxyLine(raw,out h,out p,out u,out pw))return false;
        parsingProxy=true;
        try{
            slotHost.Box.Text=h;
            slotPort.Box.Text=p;
            slotUser.Box.Text=u;slotPass.Box.Text=pw;
            txt("已自动识别并填入代理地址与端口"+(u!=""?"及账号密码":"")+"。");
        }finally{parsingProxy=false;}
        return true;
    }
    bool OnSaveClick(){
        if(privacy||locked)return false;
        ApplyParsedProxy(slotHost.Box.Text);
        string h=slotHost.Box.Text.Trim(),issue=HostError(h);
        if(issue!="")return InputError(slotHost,issue);
        if(!PortOk(slotPort.Box.Text.Trim()))return InputError(slotPort,"请填写线路提供方给出的服务端口，范围为 1 至 65535。");
        if(!PortOk(slotListen.Box.Text.Trim()))return InputError(slotListen,"本地端口通常保留 8899，范围为 1 至 65535。");
        if(slotPass.Box.Text!=""&&slotUser.Box.Text.Trim()=="")return InputError(slotUser,"已填写密码，请同时填写代理用户名。");
        if(!preview&&cfgHost!=""&&(h!=cfgHost||slotPort.Box.Text.Trim()!=cfgPort)&&cfgUser!=""&&slotUser.Box.Text.Trim()==cfgUser&&slotPass.Box.Text==cfgPass){
            if(OrbitNotice.Show(this,"服务器已变化，账号信息仍与原线路相同。请确认新服务器可信并允许使用原有凭据。","确认沿用账号？",MessageBoxButtons.OKCancel)!=DialogResult.OK)return false;
        }
        var old=Current();
        cfgHost=h;cfgPort=slotPort.Box.Text.Trim();cfgUser=slotUser.Box.Text.Trim();
        cfgPass=slotPass.Box.Text;cfgListen=slotListen.Box.Text.Trim();
        if(!SaveConfig()){RestoreLine(old);return false;}
        StartProxy();return true;
    }
    protected override void OnFormClosed(FormClosedEventArgs e){
        StopWatchers();quitting=true;try{var p=pipe;if(p!=null)p.Dispose();}catch{}
        if(!preview)try{if(File.Exists(linkFile))File.Delete(linkFile);}catch{}
        anim.Dispose();ResetChecks();DestroyOrb();CloseChannels();launched.Dispose();
        if(tray!=null){tray.Visible=false;tray.Dispose();}
        if(tick!=null)tick.Dispose();tip.Dispose();if(plain!=null)plain.Dispose();if(wallpaper!=null)wallpaper.Dispose();base.OnFormClosed(e);
    }
}




