using System;
using System.IO;
using System.Net;
using System.Drawing;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Threading;
using Map=System.Collections.Generic.Dictionary<string,object>;

class IpReport {
    public string Kind="信息不足",Provider="—",Asn="—",Risk="暂无数据",Host="未知",Home="无法确认",Tag="暂无数据",Abuse="暂无数据",Source="",Ip;
    public string Place="未知",Origin="未知",Owner="未知",Org="未知";public string Zone="";public int Score=-1;
    public bool Warning;
    public string Verdict {
        get{
            if(Abuse.StartsWith("命中")||Score>=70)return "风险较高 · 建议换线";
            if(Kind=="分类有分歧"||Warning||Score>=30||Host.StartsWith("命中"))return "需要关注 · 查看标记";
            if(Score<0||Tag!="未命中"||Host!="未命中机房标记"||Abuse!="未见名单标记")return "检测不完整 · 请复查";
            return "低风险 · 暂未发现异常";
        }
    }
    static Map Child(Map m,string k){return m!=null&&m.ContainsKey(k)?m[k] as Map:null;}
    static string Value(Map m,string k){return m!=null&&m.ContainsKey(k)?Convert.ToString(m[k]).Trim():"";}
    static bool Flag(Map m,string k){return m!=null&&m.ContainsKey(k)&&object.Equals(m[k],true);}
    static bool No(Map m,string k){return m!=null&&m.ContainsKey(k)&&object.Equals(m[k],false);}
    static Map Decode(string json,string expected){
        try{
            var map=new JavaScriptSerializer{RecursionLimit=24,MaxJsonLength=65536}.DeserializeObject(json) as Map;
            if(map!=null&&IPAddress.Parse(Value(map,"ip")).Equals(IPAddress.Parse(expected)))return map;
        }catch{}
        return null;
    }
    public static IpReport Parse(string expected,string first,string second){
        var result=new IpReport{Ip=expected};
        Map q=Decode(first,expected),l=Decode(second,expected),r=Child(q,"risk"),provider=Child(q,"isp"),net=Child(l,"network");
        string type=Value(net,"primary"),category=Value(l,"category");
        bool known=r!=null&&r.Count>0,listed=category=="attacker"||category=="blocklisted";
        bool classified=type!=""&&type!="unknown";
        result.Source=known&&classified?"IPQuery  +  IPLover":known?"仅 IPQuery 返回风险数据":classified||listed?"仅 IPLover 返回分类":"未获得有效分类，请稍后重试";
        string isp=Value(provider,"isp"),asn=Value(provider,"asn");
        if(isp=="")isp=Value(Child(l,"asn"),"name");
        if(isp=="")isp=Value(Child(l,"owner"),"organization");
        if(asn==""&&Value(Child(l,"asn"),"number")!="")asn="AS"+Value(Child(l,"asn"),"number");
        if(isp!="")result.Provider=isp;if(asn!="")result.Asn=asn;
        var loc=Child(q,"location");var reg=Child(l,"country");result.Zone=Value(loc,"timezone");
        string cc=Value(loc,"country_code"),rc=Value(reg,"code");
        var parts=new List<string>();
        foreach(string part in new[]{cc,Value(loc,"state"),Value(loc,"city")})if(part!=""&&!parts.Contains(part))parts.Add(part);
        if(parts.Count>0)result.Place=string.Join(" · ",parts);
        if(cc.Length==2&&rc.Length==2&&Value(reg,"source")=="registry")result.Origin=cc==rc?"注册与定位一致 · "+cc:"注册 "+rc+" / 定位 "+cc;
        string holder=Value(Child(l,"asn"),"name"),org=Value(Child(l,"owner"),"organization");
        if(holder!="")result.Owner=holder;
        if(org!="")result.Org=org;
        bool hosting=Flag(r,"is_datacenter")||type=="hosting"||type=="datacenter";
        bool mobile=Flag(r,"is_mobile")||type=="mobile";
        if(hosting)result.Host="命中机房标记";
        else if(No(r,"is_datacenter"))result.Host="未命中机房标记";
        var tags=new List<string>();
        if(Flag(r,"is_vpn")||type=="vpn")tags.Add("VPN");
        if(Flag(r,"is_proxy")||type=="proxy")tags.Add("代理");
        if(Flag(r,"is_tor")||type=="tor")tags.Add("Tor");
        if(tags.Count>0)result.Tag=string.Join(" / ",tags);
        else if(No(r,"is_vpn")&&No(r,"is_proxy")&&No(r,"is_tor"))result.Tag="未命中";
        if(listed)result.Abuse="命中风险名单";
        else if(category!=""&&category!="unknown")result.Abuse="未见名单标记";
        if(type=="residential"&&(hosting||mobile||tags.Count>0)){
            result.Kind="分类有分歧";result.Home="数据源不一致";
        }else if(hosting){result.Kind="机房网络";result.Home="未获住宅证据";}
        else if(mobile){result.Kind="移动网络";result.Home="非固定宽带";}
        else if(type=="residential"){result.Kind="疑似住宅网络";result.Home="有住宅网络标记";}
        else if(type=="service"||type=="business"||type=="corporate"){result.Kind="机构网络";result.Home="未获住宅证据";}
        else if(tags.Count>0)result.Kind="存在代理标记";
        int score;
        if(int.TryParse(Value(r,"risk_score"),out score)&&score>=0&&score<=100){result.Score=score;result.Risk=score+" / 100";}
        result.Warning=listed||tags.Count>0||result.Score>=50;
        return result;
    }
}
class IpSheet:Panel{
    public GlassButton change,refresh;public IpReport Data;
    public string Status="";public bool Busy;
    public IpSheet(){
        DoubleBuffered=true;BackColor=Color.Transparent;SetBounds(24,76,836,472);
        prevPage=new GlassButton{Text="上一页",Glyph="",Style=2,Font=Ui.F(13),Visible=false};
        nextPage=new GlassButton{Text="下一页",Glyph="",Style=2,Font=Ui.F(13),Visible=false};
        prevPage.SetBounds(614,425,94,35);nextPage.SetBounds(714,425,94,35);
        prevPage.Click+=delegate{Turn(-1);};nextPage.Click+=delegate{Turn(1);};Controls.Add(prevPage);Controls.Add(nextPage);
        change=new GlassButton{Text="切换线路",Glyph="",Style=2,Font=Ui.F(14)};
        change.SetBounds(424,14,115,42);Controls.Add(change);
        tab=new GlassButton{Text="检测历史",Glyph="",Style=2,Font=Ui.F(14)};
        tab.SetBounds(544,14,121,42);tab.Click+=delegate{Flip();Focus();};Controls.Add(tab);
        MouseEnter+=delegate{if(history)Focus();};
        refresh=new GlassButton{Glyph="scan",Style=1,Text="开始检测",Font=Ui.F(14,true)};refresh.SetBounds(676,14,135,42);Controls.Add(refresh);
    }
    public void RefreshView(bool available){
        bool ok=available&&!Busy;if(refresh.Enabled!=ok)refresh.Enabled=ok;
        string text=Busy?"正在检测":Data==null?"开始检测":"重新检测";if(refresh.Text!=text)refresh.Text=text;
    }
    void Metric(Graphics g,int x,int y,string label,string value,Color col){
        Ui.Text(g,label,Ui.F(13),Ui.Sub,x,y,234,22);
        Ui.Text(g,value,Ui.F(14,true),col,x,y+23,231,32);
    }
    public List<Reading> rows=new List<Reading>();
    public bool history,saveError;
    public int page;
    public GlassButton tab,prevPage,nextPage;
    public void Flip(){
        history=!history;prevPage.Visible=nextPage.Visible=history;page=0;Turn(0);tab.Text=history?"质量报告":"检测历史";Invalidate();
    }
    public void Turn(int by){
        int max=Math.Max(0,(rows.Count-1)/7);
        page=Math.Max(0,Math.Min(max,page+by));prevPage.Enabled=page>0;nextPage.Enabled=page<max;Invalidate();
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        if(history)Turn(e.Delta<0?1:-1);
        base.OnMouseWheel(e);
    }
    public void Chart(Graphics g){
        int left=Math.Max(0,rows.Count-30);
        PointF? prev=null;
        using(var pen=new Pen(Ui.C(0x84E9B4),2)){
            for(int i=left;i<rows.Count;i++){
                int n=rows[i].Clean;
                if(n<0){prev=null;continue;}
                var p=new PointF(50+(i-left)*735f/Math.Max(1,rows.Count-left-1),151-n*.59f);
                if(prev.HasValue)g.DrawLine(pen,prev.Value,p);
                g.FillEllipse(pen.Brush,p.X-3,p.Y-3,6,6);prev=p;
            }
        }
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;Ui.Ready(g);
        Ui.Plate(g,new RectangleF(0,0,835,471),23,Ui.C(0x1E201F),Ui.C(0x1E201F),Ui.C(0x393B38));
        Ui.Text(g,history?"检测历史":"IP 质量报告",Ui.F(19,true),Ui.Ink,28,14,140,40);
        Ui.Text(g,saveError?"历史存储异常 · 仅本次会话":Status,Ui.F(13),Ui.Sub,166,14,254,40);
        Ui.Plate(g,new RectangleF(24,66,788,111),17,Ui.C(0x292B29),Ui.C(0x242624),Ui.C(0x393B38));
        if(history){
            Chart(g);
            Ui.Text(g,"干净度趋势   ·   最近 30 次检测   /   0–100",Ui.F(12),Ui.Sub,38,65,550,24);
            string[] names={"时间","出口 IP","干净度","网络类型"};
            int[] xs={36,197,485,615,810};
            for(int j=0;j<4;j++)Ui.Text(g,names[j],Ui.F(13),Ui.Sub,xs[j],184,xs[j+1]-xs[j],28);
            for(int i=0;i<7;i++){
                int k=rows.Count-1-page*7-i;if(k<0)break;
                var r=rows[k];string[] a={r.When,r.Ip,r.Clean<0?"未知":r.Clean+" / 100",r.Kind};
                for(int j=0;j<4;j++)Ui.Text(g,a[j],Ui.F(14),Ui.Ink,xs[j],214+i*30,xs[j+1]-xs[j]-5,29);
            }
            Ui.Text(g,rows.Count==0?"尚无记录，首次检测后会在这里显示。":"本机加密保存最近 60 次记录    ·    滚轮翻页    "+(page+1)+" / "+((rows.Count+6)/7),Ui.F(13),Ui.Sub,36,425,770,35);
            return;
        }
        var d=Data??new IpReport();
        Color amber=Ui.C(0xFFD385),mint=Ui.C(0x8DE9B9);
        Color tone=d.Score<0?Ui.Sub:d.Score>=70?Ui.C(0xFF897F):d.Score>=30?amber:mint;
        Ui.Text(g,"IP 干净度",Ui.F(13),Ui.Sub,43,78,165,24);
        Ui.Text(g,d.Score<0?"暂无评分":(100-d.Score)+" / 100",Ui.F(26,true),tone,42,105,177,45);
        Ui.Text(g,"风险分   "+d.Risk+(d.Score<0?"":d.Score>=70?"   高":d.Score>=30?"   中":"   低"),Ui.F(14,true),Ui.Ink,225,87,225,30);
        for(int i=0;i<10;i++)Ui.Plate(g,new RectangleF(225+i*20,128,16,7),3,d.Score>i*10?tone:Ui.C(0x484B48),d.Score>i*10?tone:Ui.C(0x484B48),Color.Transparent);
        Ui.Text(g,Busy?"正在检测…":Data==null?"等待检测":d.Verdict,Ui.F(18,true),d.Verdict.StartsWith("低风险")?mint:amber,465,82,330,38);
        Ui.Text(g,d.Ip??"等待出口验证",Ui.F(14),Ui.Sub,465,119,330,36);
        int index=0;
        Action<string,string> add=delegate(string key,string val){
            if(string.IsNullOrEmpty(val)||val=="—"||val=="未知"||val=="暂无数据"||val=="无法确认"||val=="信息不足")return;
            Metric(g,35+index%3*267,188+index/3*58,key,val,val.StartsWith("命中")?amber:Ui.Ink);index++;
        };
        add("网络类型",d.Kind);add("地理位置",d.Place);add("运营商",d.Provider);
        add("机房标记",d.Host);add("代理 / VPN / Tor",d.Tag);add("滥用名单",d.Abuse);
        add("ASN",d.Asn);add("ASN 所有者",d.Owner);add("登记机构",d.Org);
        add("住宅网络线索",d.Home);add("注册国与定位国",d.Origin);
        if(index==0)Ui.Text(g,Busy?"正在比对 IPQuery 和 IPLover…":Data==null?"开启 IP 风险查询后可检测当前出口，也可查看历史记录。":"未能取得有效数据，请稍后重新检测。",Ui.F(16),Ui.Sub,28,255,775,50,true);
        Ui.Text(g,"干净度 = 100 − IPQuery 风险分。仅反映 IP 数据库记录，不能证明独享家宽或预测账号是否会受限。",Ui.F(13),Ui.Sub,35,425,780,32);
    }
}
public class Reading { public string When,Ip,Kind;public int Clean; }
public partial class ManagerForm {
    string BookPath {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LocalRelayUI","quality.bin");}}
    void LoadBook(){
        if(preview||!File.Exists(BookPath))return;
        try{
            byte[] b=System.Security.Cryptography.ProtectedData.Unprotect(File.ReadAllBytes(BookPath),null,System.Security.Cryptography.DataProtectionScope.CurrentUser);
            ipSheet.rows=new JavaScriptSerializer().Deserialize<List<Reading>>(System.Text.Encoding.UTF8.GetString(b))??new List<Reading>();
        }catch{ipSheet.saveError=true;}
    }
    string lastExit="";
    void ExitChanged(string ip){
        if(lastExit!=""&&lastExit!=ip&&!privacy)Notify("星轨 · 出口 IP 已变化","请在质量报告中核对当前出口。",true);
        lastExit=ip;
    }
    int Record(IpReport d){
        var list=ipSheet.rows;
        int clean=d.Score<0?-1:100-d.Score;
        var old=list.FindLast(x=>x.Clean>=0);
        int drop=old==null||clean<0?0:old.Clean-clean;
        if(drop>0)Notify("星轨 · IP 干净度下降",old.Clean+" → "+clean+"，请查看质量报告。",true);
        list.Add(new Reading{When=DateTime.Now.ToString("MM-dd HH:mm:ss"),Ip=d.Ip,Clean=clean,Kind=d.Kind});
        while(list.Count>60)list.RemoveAt(0);if(ipSheet.history)ipSheet.Turn(0);
        if(!preview)try{
            Directory.CreateDirectory(Path.GetDirectoryName(BookPath));
            byte[] b=System.Text.Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(list));
            var path=BookPath+".tmp";File.WriteAllBytes(path,System.Security.Cryptography.ProtectedData.Protect(b,null,System.Security.Cryptography.DataProtectionScope.CurrentUser));
            if(File.Exists(BookPath))File.Replace(path,BookPath,null);else File.Move(path,BookPath);
            ipSheet.saveError=false;
        }catch{ipSheet.saveError=true;}
        return drop;
    }

    GlassButton btnIP;IpSheet ipSheet; CancellationTokenSource checking;
    void IPUi(){
        ipSheet=new IpSheet();LoadBook();ipSheet.Visible=false;Controls.Add(ipSheet);
        btnIP=Btn("IP 检测","scan",0,320,14,108,36,delegate{ShowIP(!ipSheet.Visible);},"查询当前出口的网络类型和风险");
        ipSheet.change.Click+=delegate{
            if(privacy)return;
            var menu=new ContextMenuStrip{Font=Ui.F(14)};
            foreach(var k in routes.Keys){string n=k;if(n!=current)menu.Items.Add(n.Replace("&","&&"),null,delegate{SwitchTo(n);});}
            menu.Items.Add("管理线路…",null,delegate{ShowIP(false);editMode=true;LayoutOrbit();});menu.Show(Cursor.Position);
        };
        ipSheet.refresh.Click+=delegate{InspectIP();};
    }
    void ShowIP(bool show){
        if(privacy)show=false;
        if(show&&sheet.Visible)ShowPlans(false);
        if(show&&ipSheet.history)ipSheet.Flip();ipSheet.Visible=show;if(show)ipSheet.BringToFront();
        btnIP.Text=show?"返回":"IP 检测";btnIP.Glyph=show?"again":"scan";btnIP.Invalidate();
        foreach(Control c in Controls)if(c!=ipSheet&&c!=sheet&&c.Top>=65&&c.Top<560)c.Visible=!show;
        if(!show)ApplyState();LayoutOrbit();UpdateIPState();
    }
    void ClearIP(){
        if(checking!=null){checking.Cancel();checking=null;}
        lastQuery="";if(ipSheet!=null){ipSheet.Busy=false;ipSheet.Data=null;ipSheet.Status="";ipSheet.Invalidate();}
    }
    bool Inspectable(){return !privacy&&core!=null&&core.IsRunning&&health.Verified&&health.Failures==0&&exitIp!="-";}
    void UpdateIPState(){
        if(ipSheet==null)return;
        if((checking!=null&&lastQuery!=exitIp)||(ipSheet.Data!=null&&ipSheet.Data.Ip!=exitIp)||(!Inspectable()&&(ipSheet.Data!=null||checking!=null)))ClearIP();
        ipSheet.RefreshView(Inspectable());
        if(ipSheet.Data==null&&checking==null){
            string t=!preview&&!Access.Ip?"请在权限中开启 IP 风险查询":Inspectable()?"仅检测当前出口":"请先启动转发，等待连接正常";
            if(ipSheet.Status!=t&&(ipSheet.Status=="请在权限中开启 IP 风险查询"||ipSheet.Status==""||ipSheet.Status=="仅检测当前出口"||ipSheet.Status.StartsWith("请先"))){ipSheet.Status=t;ipSheet.Invalidate();}
        }
        if(Access.Ip&&!preview&&Inspectable()&&checking==null&&(lastQuery!=exitIp||DateTime.UtcNow>=nextQuery))InspectIP();
    }
    string lastQuery="";
    DateTime nextQuery;
    void InspectIP(){if(!preview&&!Access.Ip){Permissions();return;}
        IPAddress addr;
        if(!Inspectable()||checking!=null||!IPAddress.TryParse(exitIp,out addr)||IPAddress.IsLoopback(addr))return;
        string current=addr.ToString();int port=core.ListenPort;var cancel=new CancellationTokenSource();checking=cancel;lastQuery=current;nextQuery=DateTime.UtcNow.AddMinutes(2);
        ipSheet.Data=null;ipSheet.Status="正在比对两家数据库…";ipSheet.Busy=true;ipSheet.RefreshView(false);ipSheet.Invalidate();
        System.Threading.ThreadPool.QueueUserWorkItem(delegate{
            string q=null,l=null;
            try{q=ReadCheck("https://api.ipquery.io/"+current+"?format=json",port,cancel.Token);}catch{}
            try{l=ReadCheck("https://iplover.com/api/check/"+current,port,cancel.Token);}catch{}
            var report=IpReport.Parse(current,q,l);
            try{BeginInvoke(new Action(delegate{
                try{
                    if(checking!=cancel)return;
                    checking=null;ipSheet.Busy=false;
                    if(Inspectable()&&current==exitIp){if(report.Score>=0)nextQuery=DateTime.UtcNow.AddMinutes(30);Record(report);ipSheet.Data=report;ipSheet.Status=report.Source+"   ·   "+DateTime.Now.ToString("HH:mm");}
                    else ClearIP();
                    UpdateIPState();ipSheet.Invalidate();
                }finally{cancel.Dispose();}
            }));}catch{cancel.Dispose();}
        });
    }
}
