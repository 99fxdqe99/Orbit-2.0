using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Threading;
using System.Drawing.Drawing2D;
public partial class ManagerForm{
    class Plot:Control{
        public List<PointSample> Data=new List<PointSample>();
        public Plot(){DoubleBuffered=true;BackColor=Ui.C(0x1C1E1D);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;Ui.Ready(g);
            int count=Data.Count;var values=Data.Where(p=>p.Ms>=0).ToList();
            double peak=values.Count==0?1:Math.Max(1,values.Max(p=>p.Ms));
            Ui.Text(g,"出口检测耗时",Ui.F(15,true),Ui.Ink,16,7,180,32);
            string summary=count==0?"运行后开始记录":count+" 次    ·    成功 "+values.Count+" 次    ·    "+(values.Count>0?"平均 "+values.Average(p=>p.Ms).ToString("0")+" ms":"暂无成功样本");
            Ui.Text(g,summary,Ui.F(13),Ui.Sub,201,7,440,32);
            for(int i=0;i<3;i++)using(var p=new Pen(Ui.C(0x353735)))g.DrawLine(p,18,49+i*28,Width-18,49+i*28);
            PointF? previous=null;
            using(var pen=new Pen(Ui.C(0x8AE7B5),2)){
                for(int i=0;i<count;i++){
                    var x=20+(Width-40)*i/(float)Math.Max(1,count-1);
                    if(Data[i].Ms<0){g.FillEllipse(Brushes.Salmon,x-3,102,6,6);previous=null;continue;}
                    var pt=new PointF(x,105-(float)(Data[i].Ms*56/peak));
                    if(previous.HasValue)g.DrawLine(pen,previous.Value,pt);
                    g.FillEllipse(pen.Brush,x-2.5f,pt.Y-2.5f,5,5);previous=pt;
                }
            }
            Ui.Text(g,count==0?"红点表示检测失败。耗时包含网络请求。":Data[0].Time+"    →    "+Data[count-1].Time+"     ·     红点为失败     ·     峰值 "+peak+" ms",Ui.F(12),Ui.Sub,16,111,635,27);
        }
    }
    void BrowserTest(Session s,Form owner,AppItem app){
        if(preview||privacy)return;
        try{
            int area,zone;ResolveBrowser(s,app,out area,out zone);
            string lang=area==0?"":locales[area],tz=zone==0?"":tzNames[zone];
            string html=@"<!doctype html><meta charset=utf-8><meta http-equiv='Content-Security-Policy' content=""default-src 'none'; style-src 'unsafe-inline';script-src 'unsafe-inline'""><title>星轨 · 浏览器自检</title>
<meta name=viewport content='width=device-width, initial-scale=1'>
<style>body{background:#101211;color:#f3f5f4;font:16px/1.6 'Segoe UI','Microsoft YaHei UI',sans-serif;max-width:690px;margin:7vh auto;padding:20px}article{background:#202321;padding:4px 24px;border-radius:22px;margin:18px 0;border:1px solid #363935}b{color:#9ae8bd}small{color:#bfc3bf}section{padding:21px 0}section+section{border-top:1px solid #393c39}strong{float:right;font-size:14px;border-radius:20px;padding:3px 13px;color:#9aebbc;background:#224333}strong[data-state=warn]{color:#ffd59e;background:#493421}strong[data-state=auto]{color:#dedede;background:#393b3a}p{margin:6px 0 0;color:#d6dad7;overflow-wrap:anywhere}h1{font-size:27px;margin:12px 0 4px}</style>
<b>O R B I T　/　2.0</b><h1>浏览器环境核对</h1><small id=summary>正在读取当前窗口的设置…</small><article id=out></article>
<small>仅在本地核对当前浏览器，未上传结果。时差按本次检查时间计算。相同时差可能对应多个地区。此页不验证网络出口、其他应用或账户状态。</small>
<script>
const now=new Date(),lang='@LANG',zone='@ZONE';
const read=fn=>{try{return fn()||''}catch(e){return ''}};
const clock=z=>new Intl.DateTimeFormat('en-GB',{timeZone:z,hourCycle:'h23',year:'numeric',month:'numeric',day:'numeric',hour:'numeric',minute:'numeric'});
const offset=z=>{
 const fields={};clock(z).formatToParts(now).forEach(x=>fields[x.type]=Number(x.value));
 const min= Math.round((Date.UTC(fields.year,fields.month-1,fields.day,fields.hour,fields.minute)-Math.floor(now.getTime()/60000)*60000)/60000);
 return format(min);
};
const format=m=>Number.isFinite(m)?'UTC'+(m<0?'-':'+')+String(Math.floor(Math.abs(m)/60)).padStart(2,'0')+':'+String(Math.abs(m)%60).padStart(2,'0'):'';
const canonical=z=>clock(z).resolvedOptions().timeZone;
let warn=0,match=0;
function row(title,want,got,enabled,normalize=x=>x){
 const a=read(()=>normalize(want)),b=read(()=>normalize(got));
 const state=!got?'warn':!enabled?'auto':a&&a===b?'ok':'warn';
 if(state==='warn')warn++;if(state==='ok')match++;
 const section=document.createElement('section');
 function add(tag,value){const e=document.createElement(tag);e.textContent=value;section.appendChild(e);return e}
 add('strong',state==='warn'?'请核对':state==='ok'?'一致':'跟随系统').dataset.state=state;
 add('div',title);add('p','实测　'+(got||'无法读取'));if(enabled)add('small','预期　'+(want||'无法计算'));
 document.getElementById('out').appendChild(section);
}
row('浏览器语言',lang,navigator.language,!!lang,x=>x.toLowerCase());
row('时区',zone,read(()=>Intl.DateTimeFormat().resolvedOptions().timeZone),!!zone,canonical);
row('当前 UTC 偏移',zone?read(()=>offset(zone)):'',format(-now.getTimezoneOffset()),!!zone);
document.getElementById('summary').textContent=warn?warn+' 项与预设不一致或无法读取。浏览器可能沿用 Windows 时区。':match?match+' 项与预设一致。':'当前跟随系统，以下为浏览器实测值。';
</script>";
            Directory.CreateDirectory(homeDir);
            string path=Path.Combine(homeDir,"browser-check-"+area+"-"+zone+".html");
            File.WriteAllText(path,html.Replace("@LANG",lang).Replace("@ZONE",tz),Encoding.UTF8);
            string issue=OpenWeb("",s,new Uri(path).AbsoluteUri,app);
            if(issue!=null)OrbitNotice.Show(owner,issue);
        }catch{OrbitNotice.Show(owner,"浏览器自检页打开失败。");}
    }
    void ExpiryForm(){
        if(privacy||locked)return;
        using(var f=DialogBox("星轨 · 线路有效期",514,330)){
            string[] keys=routes.Keys.ToArray();
            Note(f,"线路到期日",24,14,452,42,20);
            var line=Picker(f,25,72,460,keys,Array.IndexOf(keys,current));
            var due=new DateTimePicker{ShowCheckBox=true,Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd",Font=Ui.F(16)};
            due.SetBounds(25,119,460,36);f.Controls.Add(due);
            Action display=delegate{int days=Days(line.Text);due.Value=days==int.MaxValue?DateTime.Today.AddDays(30):DateTime.Today.AddDays(days);due.Checked=days!=int.MaxValue;};
            display();line.SelectedIndexChanged+=delegate{display();};
            Note(f,"按购买记录填写，取消勾选可清除。星轨运行时会在到期前 3 天内提醒。与软件订阅日期分开保存。",25,171,461,66,14);
            ActionButton(f,"保存有效期",22,253,467,delegate{
                if(due.Checked)extras.Due[line.Text]=due.Value.ToString("yyyy-MM-dd");else extras.Due.Remove(line.Text);
                if(SaveConfig()){DueAlerts();f.Close();}
            });f.ShowDialog(this);
        }
    }
    void Center(){
        if(privacy||locked){txt("请先退出隐私模式并确认配置可读取。");return;}
        using(var f=DialogBox("星轨  ·  环境体检中心",724,626))
        using(var timer=new System.Windows.Forms.Timer{Interval=1000}){
            var targets=new List<AppItem>{null};targets.AddRange(apps);
            Note(f,"环境体检中心",24,14,310,47,23);
            var choose=Picker(f,352,23,346,targets.Select(a=>a==null?"主线概览":a.Name).ToArray(),preview&&apps.Count>0?1:0);
            var result=Note(f,"",26,67,671,38,18);
            var names=new[]{"连接线路","实测出口","地区偏好","线路有效期","应用验证","浏览器"};
            var info=new Label[6];
            for(int i=0;i<6;i++){
                int x=27+i%2*342,y=112+i/2*73;
                Note(f,names[i],x,y,320,20,13);
                info[i]=Note(f,"",x,y+20,323,44,14);info[i].ForeColor=Ui.Ink;
            }
            var plot=new Plot();plot.SetBounds(25,335,674,141);f.Controls.Add(plot);
            var note=Note(f,"",26,480,675,39,13);
            var check=ActionButton(f,"重新核对",22,525,161,delegate{
                var a=targets[choose.SelectedIndex];Session s;
                if(a!=null&&fixedApps.TryGetValue(a.Path,out s)){if(!preview)CheckLine(s);}
                else if(a!=null&&!string.IsNullOrEmpty(Rule(a).Route)){OrbitNotice.Show(f,"固定线路在启动该应用前自动验证。此处不会启动应用。");}
                else if(!preview){health.Next=0;RefreshUi();}
            });
            ActionButton(f,"浏览器自检",190,525,163,delegate{
                var a=targets[choose.SelectedIndex];Session s=null;
                if(a!=null&&!fixedApps.TryGetValue(a.Path,out s)&&!string.IsNullOrEmpty(Rule(a).Route)){OrbitNotice.Show(f,"请先启动此应用的固定线路。");return;}
                BrowserTest(s,f,a);
            });
            ActionButton(f,"线路有效期",361,525,162,delegate{ExpiryForm();});
            ActionButton(f,"模板与快照",532,525,168,delegate{ManageSets();});
            Note(f,"端口回传可能包含专用浏览器，不代表全部流量。浏览器自检仅核对当前窗口的语言和时区。",26,578,685,30,13);
            Action refresh=delegate{
                if(privacy){f.Close();return;}
                var a=targets[choose.SelectedIndex];Session s=null;var r=a==null?new AppRule():Rule(a);
                if(a!=null)fixedApps.TryGetValue(a.Path,out s);
                bool pinned=s!=null||!string.IsNullOrEmpty(r.Route);
                string name=s!=null?s.Route:pinned?r.Route:current;
                int area=s!=null?s.Area:r.Area<0?(pinned?AreaFor(name):city):r.Area;
                int zone=s!=null?s.Zone:r.Zone<0?area:r.Zone;
                var h=s!=null?s.Health:pinned?null:health;
                bool verified=h!=null&&h.Verified&&h.Failures==0&&(s!=null||(core!=null&&core.IsRunning));
                var issue=StrictIssue(a,r);
                bool busy=s==null?!pinned&&pending!=null:s.Busy;
                var days=Days(name);
                string ip=s!=null?s.Ip:exitIp,geo=s!=null?s.Geo:geoText;
                bool fail=h!=null&&h.Failures>0;
                string why=issue!=""?issue:!ValidLine(name)?"线路信息不完整":days<0?"已超过记录的到期日":fail?"当前线路连接失败":!verified?(busy?"正在重新检测":pinned?"尚未启动专线":"尚未验证主线"):"";
                result.Text=why==""?"●  线路已验证   ·   仍需核对应用实际行为":"●  "+why;
                result.ForeColor=Ui.C(why==""?0x8EE9B6:fail?0xFF867F:0xFFD188);
                info[0].Text=name+"   ·   "+(pinned?"固定线路":"跟随主线")+(IsClaude(a)?"   ·   严格":"");
                info[1].Text=verified?ip+"\n"+geo:"暂无本次有效检测";
                info[2].Text=(area==0?"系统语言":locales[area])+"   /   "+(zone==0?"系统时区":tzNames[zone]);
                string dueKey=FindDueKey(name);
                info[3].Text=days==int.MaxValue||dueKey==null?"尚未填写":extras.Due[dueKey]+"   ·   "+(days<0?"请核实到期状态":days==0?"今天到期":"剩余 "+days+" 天");
                ProxyCore ch=null;if(a!=null)ports.TryGetValue(a.Path,out ch);
                info[4].Text=a==null?"从右上角选择应用":!File.Exists(a.Path)?"程序路径无效":ch==null?"未观察到专用端口":ch.LastReply!=DateTime.MinValue?"本线路端口回传 "+ch.LastReply.ToString("HH:mm:ss")+" · 包括错误响应":"当前线路尚无端口回传";
                bool edge=s!=null?s.Edge:EdgeFor(name);
                info[5].Text=(edge?"Edge":"Chrome")+(Locate(edge?"Edge":"Chrome")==null?" · 未找到程序":" · 可打开离线自检页");
                plot.Data=TraceOf(name);plot.Invalidate();
                note.Text=IsClaude(a)?"Claude 仅检查本机程序、专线和连接。不会更改系统环境或预测封号。":"最近 60 次检测，按线路汇总。包含请求和解析时间，无法代表纯网络延迟。";
                check.Enabled=!busy;
            };
            choose.SelectedIndexChanged+=delegate{refresh();};refresh();timer.Tick+=delegate{refresh();};timer.Start();
            if(preview){f.Opacity=0;f.Shown+=delegate{f.BeginInvoke(new Action(delegate{using(var b=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(b,new Rectangle(Point.Empty,f.Size));b.Save("center.png");}f.Close();}));};}
            f.ShowDialog(this);
        }
    }
}
