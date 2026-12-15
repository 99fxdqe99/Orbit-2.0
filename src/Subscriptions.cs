using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Net;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Globalization;

class PlanRecord {
    public string Platform,Plan,Label,Detail,Condition,RawDate="",Status="active";
    public bool IsExpiry;
    public DateTime Date=DateTime.MaxValue;
    public Color Shade=Ui.Sub;
    public static string Clean(Dictionary<string,object> row,string field){
        object value;if(!row.TryGetValue(field,out value)||!(value is string))return "";
        var text=((string)value).Trim().Replace("\n"," ").Replace("\r"," ");
        return text.Length>120?text.Substring(0,120):text;
    }
    public static PlanRecord Read(Dictionary<string,object> item,DateTime today){
        var p=new PlanRecord();p.Platform=Clean(item,"platform");p.Plan=Clean(item,"plan");
        if(p.Platform=="")p.Platform="未命名订阅";
        string key=Clean(item,"expire_date");
        if(key=="")key=Clean(item,"expiry_date");
        if(key=="")key=Clean(item,"expires_at");
        bool expiry=key.Length>0;
        if(!expiry)key=Clean(item,"renew_date");
        p.IsExpiry=expiry;p.RawDate=key;
        p.Label=expiry?"到期日":"续费日";
        DateTime dt;DateTimeOffset dto;
        bool ok=DateTime.TryParseExact(key,new[]{"yyyy-MM-dd","yyyy-M-d","yyyy/M/d","yyyy.MM.dd","yyyy年M月d日"},CultureInfo.InvariantCulture,DateTimeStyles.None,out dt);
        if(!ok&&key.Contains("T")&&DateTimeOffset.TryParse(key,CultureInfo.InvariantCulture,DateTimeStyles.None,out dto)){dt=dto.LocalDateTime.Date;ok=true;}
        if(ok){
            p.Date=dt.Date;p.Detail=p.Date.ToString("yyyy-MM-dd");
            int days=(p.Date-today.Date).Days;
            p.Condition=days<0?"日期已过":days==0?"今天":days==1?"明天":days+" 天后";
            p.Shade=days<0?Ui.Sub:days<=7?Ui.C(0xFFBE77):Ui.Blue;
        }else{p.Detail="未提供日期";p.Condition=key=="自动续费"?"自动续费":"待确认";}
        string st=Clean(item,"status").ToLowerInvariant();
        if(st!="")p.Status=st;
        switch(st){
            case "inactive":p.Condition="未启用";p.Shade=Ui.Sub;break;
            case "canceled":case "cancelled":p.Condition="已取消";p.Shade=Ui.Sub;break;
            case "expired":p.Condition="已到期";p.Shade=Ui.C(0xAF3924);break;
            case "paused":p.Condition="已暂停";p.Shade=Ui.Sub;break;
        }
        return p;
    }
    public Dictionary<string,object> ToMap(){
        var m=new Dictionary<string,object>();
        m["platform"]=Platform??"";m["plan"]=Plan??"";m["status"]=string.IsNullOrEmpty(Status)?"active":Status;
        string d=Date!=DateTime.MaxValue?Date.ToString("yyyy-MM-dd"):(RawDate??"");
        if(IsExpiry)m["expire_date"]=d;else m["renew_date"]=d;
        return m;
    }
}
class SubscriptionData {
    public List<PlanRecord> Plans=new List<PlanRecord>();
    public string Source="";public bool Success;
    public static string LocalPath {
        get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"LocalRelayUI\subscriptions.json");}
    }
    static void SortPlans(List<PlanRecord> plans,DateTime now){
        plans.Sort(delegate(PlanRecord a,PlanRecord b){
            int ca=a.Date==DateTime.MaxValue?2:a.Date<now.Date?1:0;
            int cb=b.Date==DateTime.MaxValue?2:b.Date<now.Date?1:0;
            return ca!=cb?ca.CompareTo(cb):ca==1?b.Date.CompareTo(a.Date):a.Date.CompareTo(b.Date);
        });
    }
    public static SubscriptionData Parse(string json,string source,DateTime now){
        var doc=new JavaScriptSerializer{MaxJsonLength=524288,RecursionLimit=20}.DeserializeObject(json) as Dictionary<string,object>;
        if(doc==null||!doc.ContainsKey("subscriptions")||!(doc["subscriptions"] is object[]))throw new FormatException();
        var data=new SubscriptionData();
        foreach(object entry in (object[])doc["subscriptions"]){
            var item=entry as Dictionary<string,object>;
            if(item!=null)data.Plans.Add(PlanRecord.Read(item,now));
            if(data.Plans.Count>=200)break;
        }
        SortPlans(data.Plans,now);
        data.Success=true;data.Source=source+"   ·   "+now.ToString("HH:mm")+" 更新";return data;
    }
    static HashSet<string> ReadHidden(string path){
        var set=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try{
            if(!File.Exists(path)||new FileInfo(path).Length>=524288)return set;
            var doc=new JavaScriptSerializer{MaxJsonLength=524288,RecursionLimit=20}.DeserializeObject(File.ReadAllText(path,Encoding.UTF8)) as Dictionary<string,object>;
            if(doc!=null&&doc.ContainsKey("hidden")&&doc["hidden"] is object[])
                foreach(object o in (object[])doc["hidden"])if(o is string)set.Add((string)o);
        }catch{}
        return set;
    }
    public static bool SaveLocal(List<PlanRecord> plans,HashSet<string> hidden){
        try{
            string path=LocalPath;Directory.CreateDirectory(Path.GetDirectoryName(path));
            var list=new List<Dictionary<string,object>>();
            foreach(var p in plans)list.Add(p.ToMap());
            var doc=new Dictionary<string,object>();
            doc["subscriptions"]=list;
            if(hidden!=null&&hidden.Count>0)doc["hidden"]=new List<string>(hidden);
            string json=new JavaScriptSerializer{MaxJsonLength=524288}.Serialize(doc);
            string tmp=path+".tmp";File.WriteAllText(tmp,json,Encoding.UTF8);
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
            return true;
        }catch{return false;}
    }
    public static SubscriptionData Load(){
        var now=DateTime.Now;
        SubscriptionData local=null,external=null;
        HashSet<string> hidden=ReadHidden(LocalPath);
        try{
            if(File.Exists(LocalPath)&&new FileInfo(LocalPath).Length<524288)
                local=Parse(File.ReadAllText(LocalPath,Encoding.UTF8),"本机订阅记录",now);
        }catch{}
        try{
            var req=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:18765/api/subscriptions");
            req.Proxy=null;req.AllowAutoRedirect=false;req.Timeout=req.ReadWriteTimeout=2200;req.KeepAlive=false;req.Method="GET";
            using(var res=(HttpWebResponse)req.GetResponse())
            using(var sr=new StreamReader(res.GetResponseStream(),Encoding.UTF8)){
                if(res.StatusCode!=HttpStatusCode.OK)throw new IOException();
                var chars=new char[524289];int n=sr.ReadBlock(chars,0,chars.Length);if(n>524288)throw new IOException();
                external=Parse(new string(chars,0,n),"本地订阅接口",now);
            }
        }catch{}
        if(external==null){
            string extPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@".gemini\antigravity\scratch\ai-token-tracker\data\subscriptions.json");
            try{
                if(File.Exists(extPath)&&new FileInfo(extPath).Length<524288)
                    external=Parse(File.ReadAllText(extPath,Encoding.UTF8),"本地备份 · 文件日期 "+File.GetLastWriteTime(extPath).ToString("MM-dd HH:mm"),now);
            }catch{}
        }
        if(local!=null&&external!=null){
            var merged=new List<PlanRecord>(local.Plans);
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var p in local.Plans)seen.Add(p.Platform);
            foreach(var p in external.Plans)if(!seen.Contains(p.Platform)&&!hidden.Contains(p.Platform))merged.Add(p);
            SortPlans(merged,now);
            return new SubscriptionData{Plans=merged,Success=true,Source="已保存订阅 + 外部同步   ·   "+now.ToString("HH:mm")+" 更新"};
        }
        if(local!=null)return local;
        if(external!=null){
            if(hidden.Count>0)external.Plans.RemoveAll(p=>hidden.Contains(p.Platform));
            return external;
        }
        return new SubscriptionData{Success=true,Source="尚未添加订阅，点右上角「添加订阅」手动记录。"};
    }
}
class PlanLine:Control {
    public readonly PlanRecord Plan;
    bool hover;
    public PlanLine(PlanRecord data){Plan=data;DoubleBuffered=true;BackColor=Ui.C(0x1E201F);Cursor=Cursors.Hand;AccessibleName=data.Platform+" "+data.Plan+" "+data.Label+" "+data.Detail+" "+data.Condition;}
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;Ui.Ready(g);
        if(hover)Ui.Plate(g,new RectangleF(4,2,Width-8,Height-5),11,Ui.A(14,Color.White),Ui.A(14,Color.White),Color.Transparent);
        Ui.Text(g,Plan.Platform,Ui.F(15,true),Ui.Ink,12,0,241,52);
        Ui.Text(g,Plan.Plan,Ui.F(14),Ui.Sub,260,0,194,52);
        Ui.Text(g,Plan.Label,Ui.F(13),Ui.Sub,459,0,54,52);
        Ui.Text(g,Plan.Detail,Ui.F(15,true,"Microsoft YaHei UI"),Ui.Ink,514,0,128,52);
        Ui.Plate(g,new RectangleF(658,11,103,30),15,Ui.A(24,Plan.Shade),Ui.A(18,Plan.Shade),Color.Transparent);
        Ui.Text(g,Plan.Condition,Ui.F(13,true),Plan.Shade,658,10,104,32,true);
        if(!hover)using(var p=new Pen(Ui.C(0x292A29)))g.DrawLine(p,12,51,Width-14,51);
    }
}
class PlanSheet:Panel {
    public GlassList list;
    public GlassButton add,refresh;
    public Action<PlanRecord> OnEdit;
    public string Status="正在读取本地订阅…";
    public PlanSheet(){
        DoubleBuffered=true;BackColor=Color.Transparent;SetBounds(24,120,836,368);
        list=new GlassList();list.SetBounds(20,60,796,260);list.BackColor=Ui.C(0x1E201F);Controls.Add(list);
        add=new GlassButton{Glyph="plus",Style=2,Text="添加订阅",Font=Ui.F(13,true)};add.SetBounds(604,12,108,36);Controls.Add(add);
        refresh=new GlassButton{Glyph="again",Style=0,Text="刷新",Font=Ui.F(13)};refresh.SetBounds(718,12,98,36);Controls.Add(refresh);
    }
    public void ShowData(SubscriptionData data){
        list.SuspendLayout();list.AutoScrollPosition=Point.Empty;
        while(list.Controls.Count>0)list.Controls[0].Dispose();
        int y=0;foreach(var p in data.Plans){
            var rec=p;var item=new PlanLine(rec);
            item.SetBounds(0,y,796-(data.Plans.Count>5?SystemInformation.VerticalScrollBarWidth:0),52);
            item.Click+=delegate{if(OnEdit!=null)OnEdit(rec);};
            list.Controls.Add(item);y+=52;
        }
        if(y==0)list.Controls.Add(new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,ForeColor=Ui.Sub,Text=data.Success?"暂无订阅记录，点右上角「添加订阅」添加你的会员到期日":"未能读取订阅信息"});
        list.ResumeLayout(true);Status=data.Source;Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;Ui.Ready(g);
        Ui.Plate(g,new RectangleF(0,0,835,367),23,Ui.C(0x1E201F),Ui.C(0x1E201F),Ui.C(0x393B38));
        Ui.Mark(g,"calendar",28,21,Ui.Blue);
        Ui.Text(g,"订阅日期",Ui.F(17,true),Ui.Ink,56,10,122,40);
        Ui.Text(g,Status,Ui.F(13),Ui.Sub,177,10,418,40);
        Ui.Text(g,"点击条目可编辑   ·   提前 3 天提醒   ·   续费日与到期日分开显示。",Ui.F(13),Ui.Sub,32,320,780,42);
    }
}
public partial class ManagerForm {
    PlanSheet sheet;
    GlassButton btnPlans;
    bool loadingPlans;
    long nextSync;
    void PlanUi(){
        sheet=new PlanSheet();sheet.Visible=false;Controls.Add(sheet);
        sheet.add.Click+=delegate{EditPlan(null);};
        sheet.OnEdit=delegate(PlanRecord rec){EditPlan(rec);};
        sheet.refresh.Click+=delegate{SyncPlans();};
        btnPlans=Btn("订阅","calendar",0,548,14,98,36,delegate{ShowPlans(!sheet.Visible);},"查看和管理订阅日期");
    }
    static List<PlanRecord> ReadLocalPlans(out HashSet<string> hidden){
        hidden=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list=new List<PlanRecord>();
        string path=SubscriptionData.LocalPath;
        try{
            if(File.Exists(path)&&new FileInfo(path).Length<524288){
                var json=File.ReadAllText(path,Encoding.UTF8);
                var data=SubscriptionData.Parse(json,"本机订阅记录",DateTime.Now);
                list=data.Plans;
                var doc=new JavaScriptSerializer{MaxJsonLength=524288,RecursionLimit=20}.DeserializeObject(json) as Dictionary<string,object>;
                if(doc!=null&&doc.ContainsKey("hidden")&&doc["hidden"] is object[])
                    foreach(object o in (object[])doc["hidden"])if(o is string)hidden.Add((string)o);
            }
        }catch{}
        return list;
    }
    void EditPlan(PlanRecord existing){
        if(privacy||preview)return;
        string[] statusLabels={"生效中","已暂停","已取消","已到期","未启用"};
        string[] statusValues={"active","paused","cancelled","expired","inactive"};
        string[] presets={"ChatGPT / OpenAI","Claude","Google Gemini / Antigravity","Cursor","Grok","WorkBuddy","DeepSeek","GitHub Copilot"};
        using(var f=DialogBox(existing==null?"星轨 · 添加订阅":"星轨 · 编辑订阅",526,442)){
            Note(f,existing==null?"添加订阅日期":"编辑订阅日期",24,14,470,40,20);
            Note(f,"平台 / 服务名称（可直接输入）",26,64,470,22,13);
            var plat=new ComboBox{DropDownStyle=ComboBoxStyle.DropDown,Font=Ui.F(15),FlatStyle=FlatStyle.Flat,BackColor=Ui.C(0x2B2D2B),ForeColor=Ui.Ink};
            plat.Items.AddRange(presets);plat.Text=existing==null?"":existing.Platform;plat.SetBounds(26,90,474,34);f.Controls.Add(plat);
            Note(f,"套餐名称（选填，如 Plus / Pro / Max）",26,134,470,22,13);
            var planBox=new TextBox{Font=Ui.F(15),BackColor=Ui.C(0x282A29),ForeColor=Ui.Ink,BorderStyle=BorderStyle.FixedSingle,MaxLength=60,Text=existing==null?"":existing.Plan};
            planBox.SetBounds(26,160,474,30);f.Controls.Add(planBox);
            Note(f,"日期类型",26,204,220,22,13);Note(f,"当前状态",272,204,220,22,13);
            var kind=Picker(f,26,230,228,new[]{"到期日","续费日"},existing!=null&&!existing.IsExpiry?1:0);
            int stIdx=existing==null?0:Array.IndexOf(statusValues,existing.Status=="canceled"?"cancelled":existing.Status);
            var st=Picker(f,272,230,228,statusLabels,stIdx<0?0:stIdx);
            Note(f,"到期 / 续费日期（取消勾选表示未提供日期）",26,278,470,22,13);
            var due=new DateTimePicker{ShowCheckBox=true,Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd",Font=Ui.F(15)};
            due.SetBounds(26,304,474,36);
            due.Value=existing!=null&&existing.Date!=DateTime.MaxValue?existing.Date:DateTime.Today.AddMonths(1);
            due.Checked=existing==null||existing.Date!=DateTime.MaxValue;
            f.Controls.Add(due);
            if(existing!=null){
                var del=new GlassButton{Glyph="",Text="删除",Style=4,Font=Ui.F(14,true)};
                del.SetBounds(24,370,116,43);
                del.Click+=delegate{
                    if(OrbitNotice.Show(f,"删除「"+existing.Platform+"」的订阅记录？","移除订阅",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
                    HashSet<string> hidden;var list=ReadLocalPlans(out hidden);
                    list.RemoveAll(x=>string.Equals(x.Platform,existing.Platform,StringComparison.OrdinalIgnoreCase));
                    hidden.Add(existing.Platform);
                    if(SubscriptionData.SaveLocal(list,hidden)){txt("已删除订阅 "+existing.Platform);f.Close();SyncPlans();}
                    else OrbitNotice.Show(f,"无法保存订阅记录，请检查本机写入权限。");
                };
                f.Controls.Add(del);
                ActionButton(f,"取消",152,370,140,delegate{f.Close();});
            }else ActionButton(f,"取消",24,370,220,delegate{f.Close();});
            var save=new GlassButton{Glyph="",Text="保存订阅",Style=1,Font=Ui.F(14,true)};
            save.SetBounds(existing!=null?304:256,370,existing!=null?196:244,43);
            save.Click+=delegate{
                string name=plat.Text.Trim();
                if(name.Length==0){OrbitNotice.Show(f,"请填写平台或服务名称。");plat.Focus();return;}
                HashSet<string> hidden;var list=ReadLocalPlans(out hidden);
                if(existing!=null){
                    list.RemoveAll(x=>string.Equals(x.Platform,existing.Platform,StringComparison.OrdinalIgnoreCase));
                    if(!string.Equals(existing.Platform,name,StringComparison.OrdinalIgnoreCase))hidden.Add(existing.Platform);
                }
                list.RemoveAll(x=>string.Equals(x.Platform,name,StringComparison.OrdinalIgnoreCase));
                hidden.Remove(name);
                var rec=new PlanRecord{
                    Platform=name,Plan=planBox.Text.Trim(),IsExpiry=kind.SelectedIndex==0,
                    Date=due.Checked?due.Value.Date:DateTime.MaxValue,
                    RawDate=due.Checked?due.Value.ToString("yyyy-MM-dd"):"",
                    Status=statusValues[st.SelectedIndex]
                };
                list.Add(rec);
                if(SubscriptionData.SaveLocal(list,hidden)){txt("已保存订阅 "+name);f.Close();SyncPlans();}
                else OrbitNotice.Show(f,"无法保存订阅记录，请检查本机写入权限。");
            };
            f.Controls.Add(save);f.AcceptButton=save;
            f.ShowDialog(this);
        }
    }
    void ShowPlans(bool show){if(show&&!preview&&!Access.Plans){Permissions();if(!Access.Plans)return;}
        if(privacy)show=false;
        if(show&&ipSheet.Visible)ShowIP(false);
        sheet.Visible=show;
        if(show){sheet.BringToFront();if(!preview)SyncPlans();}
        btnPlans.Text=show?"返回":"订阅";btnPlans.Glyph=show?"again":"calendar";btnPlans.Invalidate();
        foreach(Control c in Controls)if(c!=sheet&&c!=ipSheet&&c.Top>=65&&c.Top<560)c.Visible=!show;
        if(!show)ApplyState();LayoutOrbit();
    }
    static bool IsDue(PlanRecord p,DateTime today){
        return p.Date>=today&&p.Date<=today.AddDays(3)&&p.Condition!="已取消"&&p.Condition!="已到期"&&p.Condition!="未启用"&&p.Condition!="已暂停";
    }
    readonly HashSet<string> reminded=new HashSet<string>();
    void Remind(SubscriptionData data){
        var lines=new List<string>();var today=DateTime.Today;
        foreach(var p in data.Plans)if(IsDue(p,today)&&reminded.Add(p.Platform+"|"+p.Plan+p.Label+p.Detail+today.ToString("yyyyMMdd")))
            lines.Add(p.Platform+" · "+p.Label+" "+p.Detail);
        if(lines.Count==0)return;
        bool trusted=data.Source.StartsWith("本地订阅接口")||data.Source.StartsWith("本机订阅记录")||data.Source.StartsWith("已保存订阅");
        Notify("星轨 · 订阅提醒",privacy?lines.Count+" 项订阅将在三天内到期或续费。":string.Join("，",lines.GetRange(0,Math.Min(3,lines.Count)))+(trusted?"":"（本地记录，请核实）"),false);
    }
    void SyncPlans(){
        if(!Access.Plans||preview||loadingPlans||IsDisposed||!IsHandleCreated)return;
        loadingPlans=true;sheet.refresh.Enabled=false;nextSync=uptime.ElapsedMilliseconds+600000;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate{
            var data=SubscriptionData.Load();
            try{BeginInvoke(new Action(delegate{
                loadingPlans=false;sheet.refresh.Enabled=true;if(!Access.Plans)return;
                if(!data.Success&&sheet.list.Controls.Count>0){sheet.Status="同步失败，保留上次读取的记录";sheet.Invalidate();}
                else sheet.ShowData(data);
                if(!data.Success||data.Source.StartsWith("本地备份"))nextSync=uptime.ElapsedMilliseconds+60000;
                if(data.Success)Remind(data);
            }));}catch{}
        });
    }
}
