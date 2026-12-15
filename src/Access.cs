using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
class OrbitSheet:Form{
 protected Bitmap bg;
 protected void Init(int w,int h,string title){
 Text=title;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.CenterParent;AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(w,h);DoubleBuffered=true;BackColor=Ui.C(0x202120);
 using(var r=Ui.Round(ClientRectangle,26))Region=new Region(r);
 BackgroundImage=bg=new Bitmap(w,h);
 using(var g=Graphics.FromImage(bg)){
 Ui.Ready(g);g.Clear(BackColor);Ui.Plate(g,new RectangleF(1,1,w-2,h-2),26,Ui.C(0x303230),Ui.C(0x171818),Ui.C(0x5a5c59));
 Ui.Orbit(g,47,43,.39f,0);Ui.Text(g,"星轨    /    2.0   预发布版    ·    开发者 LIDE",Ui.F(14,true),Ui.Sub,78,24,w-110,38);
 Ui.Text(g,title,Ui.F(23,true),Ui.Ink,29,74,w-58,39);}
 }
 protected GlassButton Add(string s,int x,int w,DialogResult result,int style){
 var b=new GlassButton{Text=s,Glyph="",Style=style,Font=Ui.F(15,true),DialogResult=result};b.SetBounds(x,Height-69,w,43);Controls.Add(b);return b;}
 protected override void Dispose(bool d){if(d&&bg!=null){BackgroundImage=null;bg.Dispose();}base.Dispose(d);}
}
class OrbitNotice:OrbitSheet{
 public OrbitNotice(string msg,string title,MessageBoxButtons buttons){
 bool ask=buttons!=MessageBoxButtons.OK,yes=buttons==MessageBoxButtons.YesNo;
 title=title.Replace("星轨 · ","").Trim();if(title=="星轨")title=ask?"继续操作？":"操作提示";
 var font=Ui.F(15);var flags=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl;
 int h=TextRenderer.MeasureText(msg,font,new Size(416,9999),flags).Height;
 int max=Math.Min(410,Screen.FromPoint(Cursor.Position).WorkingArea.Height-235);
 Init(480,Math.Min(max,h)+222,title);
 if(h<=max){using(var g=Graphics.FromImage(bg))TextRenderer.DrawText(g,msg,font,new Rectangle(30,125,416,h+5),Ui.Ink,flags);}
 else Controls.Add(new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Text=msg.Replace("\r","").Replace("\n","\r\n"),Bounds=new Rectangle(30,125,420,max),BackColor=BackColor,ForeColor=Ui.Ink,BorderStyle=BorderStyle.None,Font=font});
 if(ask){
 var cancel=Add("取消",28,200,yes?DialogResult.No:DialogResult.Cancel,2);CancelButton=cancel;AcceptButton=cancel;ActiveControl=cancel;
 bool remove=title.Contains("移除");Add(remove?"确认移除":title.Contains("时区")?"更改时区":title.Contains("外部链接")?"打开设置":"继续",240,212,yes?DialogResult.Yes:DialogResult.OK,remove?4:1);
 }else CancelButton=AcceptButton=Add("知道了",28,424,DialogResult.OK,1);
 }
 public static DialogResult Show(string msg,string title="星轨",MessageBoxButtons buttons=MessageBoxButtons.OK,MessageBoxIcon icon=MessageBoxIcon.None){return Show(null,msg,title,buttons,icon);}
 public static DialogResult Show(IWin32Window owner,string msg,string title="星轨",MessageBoxButtons buttons=MessageBoxButtons.OK,MessageBoxIcon icon=MessageBoxIcon.None,MessageBoxDefaultButton def=MessageBoxDefaultButton.Button1){
 using(var d=new OrbitNotice(msg,title,buttons)){if(owner==null)d.StartPosition=FormStartPosition.CenterScreen;return d.ShowDialog(owner);}}
}
class PhoneSheet:OrbitSheet{
 public PhoneSheet(string host,int port,Bitmap code){
 Init(618,422,"手机共享");
 string hp=host+":"+port;
 using(var g=Graphics.FromImage(bg)){
 Ui.Ready(g);
 Ui.Text(g,"iPhone   /   安卓",Ui.F(15,true),Ui.Sub,377,75,210,37);
 Ui.Plate(g,new RectangleF(29,135,196,196),18,Color.White,Color.White,Color.White);
 int modules=code.Width/7,side=modules*(186/modules);
 g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
 g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
 g.DrawImage(code,new Rectangle(127-side/2,233-side/2,side,side));
 Ui.Text(g,"01    连接同一 Wi-Fi，扫码复制网址",Ui.F(16,true),Ui.Ink,250,130,350,32);
 Ui.Text(g,"扫码仅打开配置页，手机还没有切换线路。",Ui.F(14),Ui.Sub,250,163,350,28);
 Ui.Text(g,"02    打开手机 Wi-Fi 详情",Ui.F(16,true),Ui.Ink,250,201,350,32);
 Ui.Text(g,"选择代理 → 自动，粘贴网址并保存。",Ui.F(14),Ui.Sub,250,232,350,29);
 Ui.Text(g,"03    在手机浏览器核对主线出口 IP",Ui.F(16,true),Ui.Ink,250,268,350,32);
 Ui.Text(g,"手动配置地址    "+hp,Ui.F(14),Ui.Sub,250,300,350,28);
 Ui.Text(g,"打不开？确认手机与电脑同 Wi-Fi、先关手机 VPN 并用相机扫码。",Ui.F(13),Ui.C(0x96E8BE),29,346,395,24);
 Ui.Text(g,"仅支持代理的请求生效。停用前请恢复手机原代理设置。",Ui.F(13),Ui.Sub,29,372,395,24);}
 CancelButton=Add("完成",440,148,DialogResult.Cancel,1);}
}
class FirstGuide:OrbitSheet{
 public FirstGuide(){
 Init(548,596,"新手 3 步上手");
 using(var g=Graphics.FromImage(bg)){
 Ui.Ready(g);
 Ui.Text(g,"新手只需做下面 3 步，底部进阶按钮平时不用管。",Ui.F(15),Ui.Sub,30,115,490,28);
 string[] titles={"填入或直接粘贴你的代理","启动转发，看到绿色「已连接」","先退出旧软件，再从星轨启动"};
 string[] tips={"支持 HTTP / SOCKS5，直接粘贴「IP:端口:账号:密码」会自动拆填。\n星轨不提供线路，请使用自己已有的代理地址。","等表盘变绿显示出口 IP，就说明线路通了。\n底部「环境体检 / 流量日志 / 专线」属于进阶功能，可先不管。","先彻底退出已打开的 AI 软件，再打开右侧开关点「启动所选应用」。\n手机扫码打不开时，确认同 Wi-Fi、关掉手机 VPN 并用相机扫。"};
 for(int i=0;i<3;i++){
 int y=156+i*104;
 Ui.Plate(g,new RectangleF(24,y,500,92),16,Ui.C(0x232524),Ui.C(0x232524),Ui.C(0x3D3F3D));
 Ui.Text(g,"0"+(i+1),Ui.F(15,true,"Segoe UI"),Ui.C(0x96E8BE),40,y+12,35,24);
 Ui.Text(g,titles[i],Ui.F(16,true),Ui.Ink,78,y+10,432,26);
 string[] lines=tips[i].Split('\n');
 for(int j=0;j<2;j++)Ui.Text(g,lines[j],Ui.F(13),Ui.Sub,78,y+39+22*j,432,22);
 }
 Ui.Text(g,"提示：右键右下角系统托盘图标可隐藏到托盘或开启开机自启。",Ui.F(13),Ui.Sub,30,476,492,28);}
 CancelButton=Add("知道了，去设置",28,492,DialogResult.Cancel,1);}
}
class AccessSwitch:CheckBox{
 public AccessSwitch(){DoubleBuffered=true;Cursor=Cursors.Hand;SetStyle(ControlStyles.UserPaint,true);}
 protected override void OnPaint(PaintEventArgs e){
 var g=e.Graphics;Ui.Ready(g);g.Clear(Ui.C(0x232524));Ui.Plate(g,new RectangleF(3,4,48,28),14,Ui.C(Checked?0x51D98B:0x525552),Ui.C(Checked?0x27B96B:0x464846),Focused&&ShowFocusCues?Color.White:Ui.C(Checked?0x86EBAE:0x646664));
 g.FillEllipse(Brushes.White,Checked?26:6,7,22,22);}
}
class Access:OrbitSheet{
 static string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LocalRelayUI","access33.txt");
 public static bool Lan,Plans,Ip,Key;
 AccessSwitch[] options=new AccessSwitch[4];
 Bitmap bgIntro;
 GlassButton btnLeft,btnRight;
 bool isFirst,onIntro;
 static Bitmap BuildIntro(int w,int h){
  var b=new Bitmap(w,h);
  using(var g=Graphics.FromImage(b)){
   Ui.Ready(g);g.Clear(Ui.C(0x202120));
   Ui.Plate(g,new RectangleF(1,1,w-2,h-2),26,Ui.C(0x303230),Ui.C(0x171818),Ui.C(0x5a5c59));
   Ui.Orbit(g,47,43,.39f,0);Ui.Text(g,"星轨    /    2.0   预发布版    ·    开发者 LIDE",Ui.F(14,true),Ui.Sub,78,24,w-110,38);
   Ui.Text(g,"欢迎使用星轨",Ui.F(23,true),Ui.Ink,29,74,w-58,39);
   Ui.Text(g,"本地 HTTP / SOCKS5 代理编排与运行环境保护工作台",Ui.F(15),Ui.Sub,30,115,480,28);
   Ui.Plate(g,new RectangleF(24,154,492,226),19,Ui.C(0x232524),Ui.C(0x232524),Ui.C(0x444644));
   string[] titles={"填入或粘贴你的 HTTP / SOCKS5 代理","等待表盘变绿显示「已连接」","勾选应用，通过星轨启动"};
   string[] tips={"支持直接粘贴「IP:端口:账号:密码」自动拆分填表，免驱动。","出口自动核对；底部「体检 / 日志 / 专线」新手可先不管。","先退出已打开的应用。启动后可在环境体检中核对连接。"};
   for(int i=0;i<3;i++){
    int y=154+i*75;if(i>0)using(var p=new Pen(Ui.C(0x353735)))g.DrawLine(p,44,y,494,y);
    Ui.Text(g,"0"+(i+1),Ui.F(15,true,"Segoe UI"),Ui.C(0x96E8BE),42,y+14,34,24);
    Ui.Text(g,titles[i],Ui.F(16,true),Ui.Ink,80,y+12,412,26);
    Ui.Text(g,tips[i],Ui.F(13),Ui.Sub,80,y+40,414,24);
   }
   Ui.Plate(g,new RectangleF(24,392,492,78),16,Ui.C(0x222925),Ui.C(0x1D221F),Ui.C(0x355143));
   Ui.Text(g,"●  合规与隐私说明",Ui.F(14,true),Ui.C(0x96E8BE),42,402,456,22);
   Ui.Text(g,"星轨不提供线路。代理凭据在本机加密保存，连接时发给代理服务方。",Ui.F(13),Ui.Ink,42,428,458,28);
  }
  return b;
 }
 void SetStep(bool intro){
  onIntro=intro;
  BackgroundImage=intro?bgIntro:bg;
  foreach(var sw in options)sw.Visible=!intro;
  if(intro){
   btnLeft.Text="退出";btnLeft.DialogResult=DialogResult.Cancel;CancelButton=btnLeft;
   btnRight.Text="下一步";AcceptButton=btnRight;
  }else{
   btnLeft.Text=isFirst?"上一步":"取消";btnLeft.DialogResult=isFirst?DialogResult.None:DialogResult.Cancel;
   CancelButton=isFirst?null:btnLeft;
   btnRight.Text=isFirst?"保存并进入":"保存设置";AcceptButton=btnRight;
  }
  Invalidate();
 }
 public Access(bool first){
  isFirst=first;
  Init(540,562,"权限与共享");
  if(first){StartPosition=FormStartPosition.CenterScreen;bgIntro=BuildIntro(540,562);}
  string[] names={"手机共享","IP 风险查询","订阅提醒","全局快捷键 F1"};
  string[] detail={"同一网络可免密使用主线路，仅在可信网络开启。","将出口 IP 提交给 IPQuery 和 IPLover 查询。","管理会员到期与续费日期，提前 3 天提醒。","在其他应用中也可用 F1 切换隐私模式。"};
  bool[] values={Lan,Ip,Plans,Key};
  using(var g=Graphics.FromImage(bg)){
   Ui.Ready(g);Ui.Text(g,"按需开启可选功能，之后随时可在主界面「权限」中调整。",Ui.F(15),Ui.Sub,30,114,485,32);
   Ui.Plate(g,new RectangleF(24,162,492,288),19,Ui.C(0x232524),Ui.C(0x232524),Ui.C(0x444644));
   for(int i=0;i<4;i++){
    int y=162+i*72;if(i>0)g.DrawLine(Pens.DimGray,45,y,493,y);
    Ui.Text(g,names[i],Ui.F(16,true),Ui.Ink,44,y+10,390,27);Ui.Text(g,detail[i],Ui.F(13),Ui.Sub,44,y+36,396,24);
    var b=options[i]=new AccessSwitch{Checked=values[i],AccessibleName=names[i],AccessibleDescription=detail[i]};b.SetBounds(441,y+18,55,36);Controls.Add(b);}
   Ui.Text(g,"星轨不提供线路。使用 SOCKS5 时请在地址前加 socks5://。",Ui.F(13),Ui.Sub,30,451,488,36);}
  btnLeft=Add(first?"退出":"取消",26,174,DialogResult.Cancel,2);
  btnRight=Add(first?"下一步":"保存设置",212,302,DialogResult.None,1);
  btnLeft.Click+=delegate{if(isFirst&&!onIntro)SetStep(true);};
  btnRight.Click+=delegate{
   if(onIntro){SetStep(false);return;}
   if(!Lan&&options[0].Checked&&OrbitNotice.Show(this,"可访问这台电脑共享端口的设备无需密码即可使用主线路。请仅在可信的私人网络开启。若 Windows 提示防火墙权限，请核对网络范围。共享在退出星轨后关闭。","开启手机共享？",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
   try{Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllText(file,(options[1].Checked?"1":"0")+(options[2].Checked?"1":"0")+(options[3].Checked?"1":"0"));}
   catch{OrbitNotice.Show(this,"无法保存，请检查本地应用数据目录的写入权限。");return;}
   Lan=options[0].Checked;Ip=options[1].Checked;Plans=options[2].Checked;Key=options[3].Checked;DialogResult=DialogResult.OK;};
  SetStep(first);
 }
 protected override void Dispose(bool d){if(d&&bgIntro!=null){if(BackgroundImage==bgIntro)BackgroundImage=null;bgIntro.Dispose();bgIntro=null;}base.Dispose(d);}
 public static bool Start(){
  try{string s=File.ReadAllText(file);if(System.Text.RegularExpressions.Regex.IsMatch(s,"^[01]{3}$")){Ip=s[0]=='1';Plans=s[1]=='1';Key=s[2]=='1';return true;}}catch{}
  using(var a=new Access(true))return a.ShowDialog()==DialogResult.OK;}
}
public partial class ManagerForm{
 GlassButton accessBtn;
 ProxyCore mobile;
 bool Sharing{get{return mobile!=null&&mobile.IsRunning;}}
 void StopMobile(){Access.Lan=false;if(mobile!=null)mobile.Stop();mobile=null;}
 void UpdateMobile(){
 if(preview)return;
 if(mobile!=null&&(!Access.Lan||mobile.ParentRoute!=core||core==null||!core.IsRunning||phoneIp!=mobile.ListenAddress||!Sharing)){StopMobile();Access.Lan=false;txt("手机共享已关闭，请重新确认网络。");}
 if(!Access.Lan||mobile!=null||core==null||!core.IsRunning)return;
 System.Net.IPAddress addr;
 if(System.Net.IPAddress.TryParse(phoneIp,out addr)&&addr.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork){
 var a=addr.GetAddressBytes();
 if(a[0]==10||a[0]==192&&a[1]==168||a[0]==172&&a[1]>=16&&a[1]<=31){
 var p=new ProxyCore{ListenAddress=phoneIp,ListenPort=core.ListenPort,ParentRoute=core,MaxConnections=48};
 if(p.Start()){mobile=p;return;}}}
 Access.Lan=false;OrbitNotice.Show(this,"未找到可用的私人局域网地址，或共享端口已占用。电脑转发不受影响。","手机共享未开启");}
 void Permissions(){
 using(var f=new Access(false))if(f.ShowDialog(this)!=DialogResult.OK)return;
 if(!Access.Ip)ClearIP();
 if(!Access.Plans&&sheet.Visible)ShowPlans(false);
 if(Access.Plans)SyncPlans();
 if(!Access.Key&&f1Registered){UnregisterHotKey(Handle,HotId);f1Registered=false;}
 if(Access.Key&&!f1Registered&&!preview){f1Registered=RegisterHotKey(Handle,HotId,0x4000,0x70);if(!f1Registered)OrbitNotice.Show(this,"F1 不可用，请在星轨窗口内按 F9。");}
 if(!Access.Lan)StopMobile();phoneIp="";UpdatePhoneHint();RefreshUi();AuditNetwork();}
}



