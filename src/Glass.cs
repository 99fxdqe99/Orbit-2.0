using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Reflection;
[assembly:AssemblyCompany("LIDE")]
[assembly:AssemblyTitle("星轨 ORBIT · 预发布版")]
[assembly:AssemblyInformationalVersion("2.0.0-preview")]
[assembly:AssemblyVersion("2.0.0.0")]
[assembly:AssemblyFileVersion("2.0.0.0")]

static class Ui {
    public static Color Ink=C(0xF4F4F2), Sub=C(0xABAEA9), Blue=C(0xEAECE7), Mint=C(0x08AC69);
    public static Color C(int n){return Color.FromArgb(255,(n>>16)&255,(n>>8)&255,n&255);}
    public static Color A(int a,Color c){return Color.FromArgb(a,c);}
    public static Color Mix(Color a,Color b,float w){
        w=Math.Min(1,Math.Max(0,w));return Color.FromArgb((int)(a.R+(b.R-a.R)*w),(int)(a.G+(b.G-a.G)*w),(int)(a.B+(b.B-a.B)*w));
    }
    static bool haveNoto=Array.Exists(FontFamily.Families,f=>f.Name=="Noto Sans SC Medium");
    static Dictionary<string,Font> fonts=new Dictionary<string,Font>();
    public static Font F(float size,bool bold=false,string face="Microsoft YaHei UI"){
        if(face=="Microsoft YaHei UI"&&haveNoto){face=bold?"Noto Sans SC Medium":"Noto Sans SC";bold=false;}
        if(face=="Segoe UI"&&bold){face="Segoe UI Semibold";bold=false;}
        string k=face+size+bold;if(!fonts.ContainsKey(k))fonts[k]=new Font(face,size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        return fonts[k];
    }
    public static void Ready(Graphics g){g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;}
    public static GraphicsPath Round(RectangleF r,float s){
        float d=Math.Min(s*2,Math.Min(r.Width,r.Height));var p=new GraphicsPath();
        p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
    }
    public static void Plate(Graphics g,RectangleF r,float rad,Color top,Color bottom,Color rim){
        using(var path=Round(r,rad))using(var b=new LinearGradientBrush(new RectangleF(r.X,r.Y-1,r.Width,r.Height+2),top,bottom,90f)){
            g.FillPath(b,path); if(rim.A>0)using(var p=new Pen(rim,1))g.DrawPath(p,path);
        }
    }
    public static void Shadow(Graphics g,RectangleF r,float radius,int spread,int depth,int strength,Color col){
        for(int i=spread;i>0;i--){
            var q=r;q.Offset(0,depth);q.Inflate(i*.72f,i*.65f);
            using(var p=Round(q,radius+i*.65f))using(var b=new SolidBrush(A(Math.Max(1,(int)(strength*Math.Pow(1-i/(spread+1f),2))),col)))g.FillPath(b,p);
        }
    }
    public static void Text(Graphics g,string s,Font f,Color c,int x,int y,int w,int h,bool center=false,bool layered=false){
        if(string.IsNullOrEmpty(s))return;
        g.TextRenderingHint=(f.Size>=18||layered)?System.Drawing.Text.TextRenderingHint.AntiAliasGridFit:System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using(var sf=new StringFormat(StringFormat.GenericTypographic))using(var brush=new SolidBrush(c)){
            sf.Alignment=center?StringAlignment.Center:StringAlignment.Near;
            sf.LineAlignment=StringAlignment.Center;
            sf.Trimming=StringTrimming.EllipsisCharacter;
            sf.FormatFlags=StringFormatFlags.NoWrap;
            g.DrawString(s,f,brush,new RectangleF(x,y,w,h),sf);
        }
    }
    public static void Mark(Graphics g,string id,float x,float y,Color color,float scale=1){
        var st=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(scale,scale);
        using(var p=new Pen(color,1.7f)){p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
        switch(id){
        case "close":g.DrawLine(p,5,5,15,15);g.DrawLine(p,5,15,15,5);break;
        case "min":g.DrawLine(p,4,10,16,10);break;
        case "plus":g.DrawLine(p,4,10,16,10);g.DrawLine(p,10,4,10,16);break;
        case "stop": using(var z=Round(new RectangleF(4,4,12,12),3))g.DrawPath(p,z);break;
        case "play":g.DrawPolygon(p,new[]{new Point(5,3),new Point(16,10),new Point(5,17)});break;
        case "power":g.DrawArc(p,3,3,14,14,-53,286);g.DrawLine(p,10,1,10,9);break;
        case "again":g.DrawArc(p,3,3,14,14,-90,300);g.DrawLine(p,3,3,3,7);g.DrawLine(p,3,7,7,7);break;
        case "launch":g.DrawLine(p,4,16,16,4);g.DrawLine(p,6,4,16,4);g.DrawLine(p,16,4,16,14);break;
        case "copy":using(var path=Round(new RectangleF(7,7,10,11),2))g.DrawPath(p,path);g.DrawLines(p,new[]{new Point(4,13),new Point(2,13),new Point(2,2),new Point(12,2),new Point(12,4)});break;
        case "apps":for(int j=0;j<2;j++)for(int i=0;i<2;i++)using(var path=Round(new RectangleF(2+i*9,2+j*9,6.4f,6.4f),2))g.DrawPath(p,path);break;
        case "settings":for(int i=0;i<2;i++){int h=6+8*i,l=7+6*i;g.DrawLine(p,2,h,l-3,h);g.DrawLine(p,l+3,h,18,h);g.DrawEllipse(p,l-2.6f,h-2.6f,5.2f,5.2f);}break;
        case "info":g.DrawEllipse(p,2,2,16,16);g.DrawLine(p,10,9,10,14);g.DrawLine(p,10,6,10,6.1f);break;
        case "eye":case "hide":
            g.DrawBezier(p,1,10,6,2,14,2,19,10);g.DrawBezier(p,1,10,6,18,14,18,19,10);g.DrawEllipse(p,7.5f,7.5f,5,5);
            if(id=="hide")g.DrawLine(p,3,2,17,18);break;
        case "scan":g.DrawEllipse(p,2,2,12,12);g.DrawLine(p,12.5f,12.5f,18,18);g.DrawLine(p,5,8,11,8);break;
        case "calendar":
            using(var z=Round(new RectangleF(2,4,16,14),3))g.DrawPath(p,z);
            g.DrawLine(p,2,8,18,8);g.DrawLine(p,6,2,6,5);g.DrawLine(p,14,2,14,5);break;
        case "orb":g.DrawEllipse(p,2,2,16,16);g.DrawEllipse(p,7,7,6,6);break;
        case "swap":
            p.Width=2.1f;g.DrawLines(p,new[]{new Point(2,7),new Point(17,7),new Point(13,3)});
            g.DrawLines(p,new[]{new Point(18,13),new Point(3,13),new Point(7,17)});break;
        }}
        g.Restore(st);
    }
    public static void Orbit(Graphics g,float x,float y,float scale,float angle){
        var st=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(scale,scale);g.RotateTransform(angle);
        using(var br=new LinearGradientBrush(new Rectangle(-50,-50,100,100),Color.White,C(0x848581),70))
        using(var p=new Pen(br,7)){
            g.DrawEllipse(p,-35,-35,70,70);
            g.RotateTransform(-37);p.Width=5;g.DrawEllipse(p,-51,-15,102,30);
            g.FillEllipse(Brushes.White,38,-15,14,14);
        }g.Restore(st);
    }
    public static Bitmap Brand(int size){
        var b=new Bitmap(size,size);
        using(var hi=new Bitmap(512,512))using(var g=Graphics.FromImage(hi)){
            Ready(g);g.ScaleTransform(4,4);
            Plate(g,new RectangleF(1,1,126,126),32,C(0x373936),C(0x090A09),A(120,Color.White));
            Orbit(g,64,64,1,0);
            using(var dest=Graphics.FromImage(b)){Ready(dest);dest.DrawImage(hi,0,0,size,size);}
        }return b;
    }
    public static Bitmap Backdrop(int width,int height){
        var b=new Bitmap(width,height);
        using(var g=Graphics.FromImage(b)){
            Ready(g);g.Clear(C(0x111211));
            using(var path=new GraphicsPath()){
                path.AddEllipse(-80,16,590,535);
                using(var br=new PathGradientBrush(path)){br.CenterColor=C(0x292C29);br.SurroundColors=new[]{C(0x111211)};g.FillPath(br,path);}
            }
            Orbit(g,42,32,.36f,0);Text(g,"O R B I T",F(18,true,"Segoe UI"),Ink,71,11,79,40);Text(g,"2.0",F(12,true,"Segoe UI"),Sub,151,12,34,40);
            using(var pen=new Pen(C(0x30312F))){g.DrawLine(pen,0,63,884,63);g.DrawLine(pen,30,562,854,562);}
            Mark(g,"info",28,578,Sub,.85f);
        }return b;
    }
}
class Dial:Control{
    public string Quality="",Flag="";public bool Warn;public string Time="00:00:00",State="未启动",Detail="等待连接";
    public Color Tint=Ui.Sub;
    public float Angle;
    public Dial(){DoubleBuffered=true;SetStyle(ControlStyles.SupportsTransparentBackColor,true);BackColor=Color.Transparent;}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;Ui.Ready(g);var save=g.Save();g.TranslateTransform(146,146);
        using(var grad=new LinearGradientBrush(new Rectangle(-146,-146,292,292),Ui.C(0x90938D),Ui.C(0x222420),62))
        using(var p=new Pen(grad,1)){
            foreach(int r in new[]{112,133,142})g.DrawEllipse(p,-r,-r,r*2,r*2);
            for(int i=0;i<120;i++){g.DrawLine(p,0,-126,0,i%5==0?-117:-122);g.RotateTransform(3);}
        }
        using(var p=new Pen(Tint,2))g.DrawArc(p,-112,-112,224,224,Angle-136,136);
        g.RotateTransform(Angle);
        for(int i=13;i>3;i--)using(var br=new SolidBrush(Ui.A(11,Tint)))g.FillEllipse(br,112-i,-i,i*2,i*2);
        using(var br=new SolidBrush(Tint))g.FillEllipse(br,108,-4,8,8);
        g.Restore(save);
        Ui.Text(g,State,Ui.F(14,true),Tint,0,70,292,28,true);
        Ui.Text(g,Time,Ui.F(38,false,"Segoe UI"),Ui.Ink,0,95,292,56,true);
        Ui.Text(g,Detail,Ui.F(13),Ui.Sub,40,149,212,24,true);
        Ui.Text(g,Quality,Ui.F(14,true),Warn?Ui.C(0xFFAE69):Ui.Ink,42,180,208,24,true);
        Ui.Text(g,Flag,Ui.F(12),Warn?Ui.C(0xFFAE69):Ui.Sub,64,204,164,21,true);
    }
}

class CaptionLabel:Label {
    protected override void OnPaint(PaintEventArgs e){Ui.Text(e.Graphics,Text,Font,ForeColor,1,0,Width-1,Height);}
}
class GlassButton:Button {
    public string Glyph;
    public int Style;
    bool hover,pressed;
    public GlassButton(){
        FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0;BackColor=Color.Transparent;UseVisualStyleBackColor=false;
        SetStyle(ControlStyles.SupportsTransparentBackColor|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
        Cursor=Cursors.Hand; TabStop=true;TextChanged+=delegate{Invalidate();};
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;pressed=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        // ButtonBase can skip background painting. Initialize the entire buffer on every redraw.
        var surface=Parent==null?null:Parent.BackgroundImage;
        g.Clear(Parent is Form?Ui.C(0x111211):Ui.C(0x1E201F));
        if(surface!=null)g.DrawImage(surface,ClientRectangle,Bounds,GraphicsUnit.Pixel);
        Ui.Ready(g);float d=pressed?2:0;
        RectangleF r=new RectangleF(2+d,2+d,Width-5-2*d,Height-5-2*d);
        bool primary=Style==1, big=Style==2||primary;
        var text=primary?Ui.C(0x161716):Style==3?Ui.Sub:Ui.Blue;
        if(!Enabled)text=Ui.C(0x9B9A98);
        if(Style==4){
            text=Ui.C(0xFF9991);
            Ui.Plate(g,r,12,Ui.C(hover?0x593733:0x402C2A),Ui.C(pressed?0x302120:0x392826),Ui.C(0x67423F));
        }
        else if(primary&&Enabled)Ui.Plate(g,r,12,Ui.C(hover?0xFFFFFF:0xF0F1EF),Ui.C(pressed?0xC4C6C3:0xE5E6E4),Color.Transparent);
        else if(big||hover)Ui.Plate(g,r,11,Ui.A(hover?33:13,Color.White),Ui.A(hover?30:10,Color.White),Ui.A(big?55:12,Color.White));
        int iw=Glyph==""?0:big?20:17;
        int tw=Text.Length==0?0:(int)Math.Ceiling(g.MeasureString(Text,Font,1024,StringFormat.GenericTypographic).Width)+2;
        int gap=tw*iw==0?0:6, x=(Width-tw-iw-gap)/2;
        if(iw>0)Ui.Mark(g,Glyph,x,(Height-iw)/2f,text,iw/20f);
        if(tw!=0)Ui.Text(g,Text,Font,text,x+iw+gap,0,tw+4,Height);
        if(Focused&&ShowFocusCues)using(var p=new Pen(primary?Color.White:Ui.Blue,1))using(var path=Ui.Round(new RectangleF(5,5,Width-11,Height-11),20)){p.DashStyle=DashStyle.Dot;g.DrawPath(p,path);}
    }
}

class Slot:Panel {
    public TextBox Box;
    bool focused;
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessage(IntPtr h,int m,IntPtr w,string s);
    public Slot(string name,string value,string hint,int width){
        DoubleBuffered=true;BackColor=Color.Transparent;Size=new Size(width,40);
        Box=new TextBox{Font=Ui.F(15,false,"Segoe UI"),BorderStyle=BorderStyle.None,ForeColor=Ui.Ink,BackColor=Ui.C(0x262725),Text=value,AccessibleName=name};
        Box.SetBounds(13,(40-Box.PreferredHeight)/2,width-26,Box.PreferredHeight);
        Box.GotFocus+=delegate{focused=true;Invalidate();}; Box.LostFocus+=delegate{focused=false;Invalidate();};
        Box.HandleCreated+=delegate{SendMessage(Box.Handle,0x1501,(IntPtr)1,hint);};
        Controls.Add(Box);
        MouseDown+=delegate{Box.Focus();};
    }
    protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;Ui.Ready(g);
        if(focused)Ui.Plate(g,new RectangleF(0,0,Width-1,Height-1),13,Ui.C(0xD7D6D4),Ui.C(0xD3D2D0),Color.Transparent);
        Ui.Plate(g,new RectangleF(2,2,Width-5,Height-5),11,Ui.C(0x262725),Ui.C(0x262725),focused?Ui.Blue:Ui.C(0x40413F));
    }
}

class GlassList:Panel {
    public GlassList(){DoubleBuffered=true;BackColor=Color.Transparent;AutoScroll=true;TabStop=false;}
    protected override void OnScroll(ScrollEventArgs e){base.OnScroll(e);Invalidate(true);}
}

// Spring-driven switch. The moving lens samples the underlying track and shades its curved edge.
partial class ToggleRow:Control {
    public AppItem Item;
    public bool MaskIdentity;public event EventHandler Changed,Remove,Configure;public string Line="随主线",Area="线路环境";
    Bitmap icon;
    bool exists,hover,press,drag,overRemove,touch,removing;
    float pos,vel,push,speed,origin;
    int start;
    Stopwatch clock=new Stopwatch();
    System.Windows.Forms.Timer tween=new System.Windows.Forms.Timer();
    bool compact;
    public ToggleRow(AppItem item,bool compactMode=false){
        compact=compactMode;
        Item=item;pos=Item.Enabled?1:0;exists=File.Exists(item.Path);
        SetStyle(ControlStyles.Selectable|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.SupportsTransparentBackColor,true);
        BackColor=Color.Transparent;Cursor=Cursors.Hand;TabStop=true;
        AccessibleName=item.Name;AccessibleRole=AccessibleRole.CheckButton;AccessibleDescription=item.Enabled?"已选择":"未选择";
        try{if(exists)using(var ico=Icon.ExtractAssociatedIcon(item.Path))if(ico!=null)icon=ico.ToBitmap();}catch{}
        tween.Interval=15;tween.Tick+=Step;
    }
    protected override void Dispose(bool disposing){if(disposing){tween.Dispose();if(icon!=null)icon.Dispose();}base.Dispose(disposing);}
    void Animate(){if(!tween.Enabled){clock.Restart();tween.Start();}Invalidate();}
    void Step(object sender,EventArgs e){
        float dt=Math.Max(.001f,Math.Min(.042f,(float)clock.Elapsed.TotalSeconds));clock.Restart();
        float dest=Item.Enabled?1:0,down=press?1:0;
        for(int i=0;i<5;i++){
            float h=dt/5;
            if(!drag){vel+=(580*(dest-pos)-36*vel)*h;pos+=vel*h;}
            speed+=(800*(down-push)-42*speed)*h;push+=speed*h;
        }
        if(!press&&Math.Abs(dest-pos)<.002f&&Math.Abs(vel)<.03f&&Math.Abs(push)<.003f){pos=dest;vel=push=speed=0;tween.Stop();}
        Invalidate(new Rectangle(Width-110,0,110,Height));
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=overRemove=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;
        if(!compact&&e.X>=159&&e.X<Width-98&&Configure!=null){Configure(this,EventArgs.Empty);return;}
        Focus();start=e.X;origin=pos;touch=e.X>=Width-96;removing=!compact&&e.X>=Width-28;
        press=!removing;Capture=true;Animate();
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);if(overRemove!=(e.X>=Width-28)){overRemove=!overRemove;Invalidate();}
        if(press&&touch&&Math.Abs(e.X-start)>3)drag=true;
        if(drag){pos=Math.Max(0,Math.Min(1,origin+(e.X-start)/24f));vel=0;Invalidate();}
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
        base.OnMouseCaptureChanged(e);if(!Capture&&(press||removing)){drag=press=removing=false;Animate();}
    }
    protected override void OnMouseUp(MouseEventArgs e){
        if(e.Button!=MouseButtons.Left){base.OnMouseUp(e);return;}
        bool del=removing&&e.X>=Width-28&&ClientRectangle.Contains(e.Location);
        bool change=press&&(drag||ClientRectangle.Contains(e.Location));
        bool value=drag?pos>=.5f:!Item.Enabled;
        removing=press=drag=false;Capture=false;Animate();base.OnMouseUp(e);
        if(del){if(Remove!=null)Remove(this,EventArgs.Empty);return;}
        if(change)SetValue(value);
    }
    void SetValue(bool value){
        if(Item.Enabled!=value){Item.Enabled=value;AccessibleDescription=value?"已选择":"未选择";if(Changed!=null)Changed(this,EventArgs.Empty);}
        Animate();
    }
    protected override void OnKeyDown(KeyEventArgs e){
        if(e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter){SetValue(!Item.Enabled);e.SuppressKeyPress=true;}
        if(!compact&&e.KeyCode==Keys.Delete&&Remove!=null){e.SuppressKeyPress=true;Remove(this,EventArgs.Empty);return;}
        base.OnKeyDown(e);
    }
    static double Bound(double f){return Math.Max(0,Math.Min(1,f));}
    static double Sq(double x){return x*x;}
    static double Dist(double x,double y,double half){return Math.Sqrt(Sq(Math.Max(0,Math.Abs(x)-half))+y*y);}
    static int Blend(int a,int b,double q){return (int)(a+(b-a)*Bound(q));}
    static int Tint(int a,int b,double q){return (Blend(a>>16&255,b>>16&255,q)<<16)|(Blend(a>>8&255,b>>8&255,q)<<8)|Blend(a&255,b&255,q);}
    static int Track(double x,double y,double t){
        double d=Dist(x,y,12);
        int c=Tint(0xCFCECC,0x29CE69,t);
        c=Tint(c,0x484745,.15*Bound((d-10)/4)*Bound((3-y)/8));
        c=Tint(c,0xFFFFFF,.23*Bound((d-11)/3)*Bound((y-4)/8));
        return Tint(0xF6F5F3,c,Bound(14.5-d));
    }
    void Switch(Graphics g){
        int w=80,h=48;double t=Bound(pos),s=Bound(push+Math.Min(.7,Math.Abs(vel)/11)),cx=(pos-.5)*22;
        double radius=11.65+4.5*s,half=2.3+3.4*s;
        int[] pixels=new int[w*h];
        for(int j=0;j<h;j++)for(int i=0;i<w;i++){
            double x=i-39.5,y=j-23.5,dx=x-cx;
            double td=Dist(x,y,12),d=Dist(dx,y,half),edge=radius-d;
            double shadow=Dist(dx,y-2,half)-radius;
            if(td>16&&shadow>7&&edge<-2)continue;
            int col=Track(x,y,t);double alpha=Bound(14.6-td);
            double shade=.29*Math.Exp(-Math.Max(0,shadow)*.58);
            if(alpha<.01){col=0x434240;alpha=shade;}
            else col=Tint(col,0x383735,shade);
            if(edge>-.6){
                double curve=Bound(1-edge/4.8),bend=1-.72*curve*curve;
                int lens=Track(cx+dx*bend,y*bend,t);
                lens=Tint(lens,0xFFFFFF,.938-.61*s-.28*curve);
                lens=Tint(lens,0x7B7A78,(.15+.22*s)*Math.Exp(-Sq((edge-1.6)/.95))*Bound(.48+y/radius));
                lens=Tint(lens,0xFFFFFF,.86*Math.Exp(-Sq((edge-.52)/.62))+.49*Bound(-y/radius));
                lens=Tint(lens,0xFFFFFF,.52*Math.Exp(-Sq((y+radius*.56)/2.8))*Bound(1-Math.Abs(dx)/(radius+half)));
                double mix=Bound(edge+.55);col=Tint(col,lens,mix);alpha+=mix*(1-alpha);
            }
            pixels[j*w+i]=((int)(255*alpha)<<24)|col;
        }
        using(var b=new Bitmap(w,h,PixelFormat.Format32bppArgb)){
            var data=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            Marshal.Copy(pixels,0,data.Scan0,pixels.Length);b.UnlockBits(data);
            g.DrawImageUnscaled(b,compact?Width-79:Width-100,(Height-h)/2);
        }
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;Ui.Ready(g);
        if(compact){
            Ui.Mark(g,"power",10,18,Ui.Sub);Ui.Text(g,"断线强退",Ui.F(14),Ui.Ink,38,0,93,56);
            
            if(Focused&&ShowFocusCues)using(var p=new Pen(Ui.Blue))using(var z=Ui.Round(new Rectangle(1,1,Width-3,Height-3),10))g.DrawPath(p,z);
            Switch(g);return;
        }
        if(hover||Focused&&ShowFocusCues)Ui.Plate(g,new RectangleF(1,2,Width-3,Height-5),13,Ui.A(20,Color.White),Ui.A(20,Color.White),Focused&&ShowFocusCues?Ui.Blue:Color.Transparent);
        int mid=Height/2; if(!MaskIdentity&&icon!=null){ using(var attr=new ImageAttributes()){var cm=new ColorMatrix(new float[][]{new[]{.30f,.30f,.30f,0,0},new[]{.55f,.55f,.55f,0,0},new[]{.15f,.15f,.15f,0,0},new[]{0f,0,0,1,0},new[]{.16f,.16f,.16f,0,1}});attr.SetColorMatrix(cm);g.DrawImage(icon,new Rectangle(12,mid-12,24,24),0,0,icon.Width,icon.Height,GraphicsUnit.Pixel,attr);}}
        else {Ui.Plate(g,new RectangleF(12,mid-15,30,30),9,Ui.C(0xEEEDEB),Ui.C(0xE0DFDD),Color.White);Ui.Mark(g,"apps",17,mid-10,Ui.Blue);}
        Ui.Text(g,MaskIdentity?"应用已隐藏":Item.Name,Ui.F(15,true,"Segoe UI"),Ui.Ink,52,mid-12,107,24);
        Ui.Plate(g,new RectangleF(160,mid-21,Width-260,42),11,Ui.C(0x2C2E2C),Ui.C(0x272927),Ui.C(0x393D39));
        Ui.Text(g,Line,Ui.F(13,true),Ui.Ink,169,mid-20,Width-288,21);
        Ui.Text(g,exists?Area:"文件已移走",Ui.F(12),!exists||Area.StartsWith("异常")?Ui.C(0xFF9289):Area.StartsWith("已连接")?Ui.C(0x91EFC1):Ui.Sub,169,mid-1,Width-282,20);
        Ui.Text(g,"⌄",Ui.F(15),Ui.Sub,Width-121,mid-12,18,20);
        if(e.ClipRectangle.Right>=Width-100)Switch(g);
        if(hover||Focused&&ShowFocusCues)Ui.Mark(g,"close",Width-23,mid-9,overRemove?Ui.C(0xDB354E):Ui.Sub,.86f);
        if(!hover)using(var pen=new Pen(Ui.A(47,Ui.C(0x868583))))g.DrawLine(pen,56,Height-1,Width-32,Height-1);
    }
}



sealed class ExitPrompt:Form {
    public readonly GlassButton stay,leave;
    readonly Bitmap bg;
    public ExitPrompt(){
        Text="退出星轨？";AccessibleDescription="退出会停止转发，使用此线路的连接将中断。";
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.CenterParent;
        AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(404,254);ShowInTaskbar=false;DoubleBuffered=true;
        BackColor=Ui.C(0x202120);
        using(var path=Ui.Round(new RectangleF(0,0,404,254),26))Region=new Region(path);
        bg=new Bitmap(404,254);
        using(var g=Graphics.FromImage(bg)){
            Ui.Ready(g);g.Clear(BackColor);
            Ui.Plate(g,new RectangleF(1,1,402,252),26,Ui.C(0x303230),Ui.C(0x1D1E1E),Ui.C(0x626560));
            Ui.Orbit(g,202,43,.51f,0);
            Ui.Text(g,"退出星轨？",Ui.F(21,true),Ui.Ink,0,77,404,35,true);
            Ui.Text(g,"退出后，当前线路的连接会中断。",Ui.F(15),Ui.C(0xC7C9C6),0,119,404,23,true);
            Ui.Text(g,"已打开的应用会继续运行。",Ui.F(15),Ui.C(0xC7C9C6),0,142,404,23,true);
        }
        BackgroundImage=bg;BackgroundImageLayout=ImageLayout.None;
        leave=new GlassButton{Text="停止并退出",Glyph="",Style=4,DialogResult=DialogResult.OK,Font=Ui.F(15,true),TabIndex=1};
        stay=new GlassButton{Text="继续运行",Glyph="",Style=1,DialogResult=DialogResult.Cancel,Font=Ui.F(15,true),TabIndex=0};
        leave.SetBounds(21,184,177,49);stay.SetBounds(206,184,177,49);
        Controls.Add(stay);Controls.Add(leave);AcceptButton=stay;CancelButton=stay;ActiveControl=stay;
    }
    protected override void Dispose(bool disposing){if(disposing&&bg!=null)bg.Dispose();base.Dispose(disposing);}
}






