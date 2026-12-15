using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Collections.Generic;

enum Signal { Idle, Checking, Online, Lost }

class FloatingOrb:Form {
    const int SizePx=70;
    [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend {public byte Op,Flags,Alpha,Format;}
    [DllImport("user32.dll",SetLastError=true)]static extern bool UpdateLayeredWindow(IntPtr h,IntPtr screen,ref Point loc,ref Size size,IntPtr dc,ref Point origin,uint key,ref Blend blend,int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.ExStyle|=0x80000|0x80|0x8000000;return cp;}}
    readonly Timer frame=new Timer{Interval=40};
    readonly Stopwatch clock=Stopwatch.StartNew();
    Signal signal;
    bool dragging;
    Point cursor,old;
    Signal lastSignal=(Signal)(-1);
    int lastIndex=-1;
    float lastExpansion=-1;
    bool lastLeft;
    string lastHeading,lastDetail;
    Point lastPos=new Point(int.MinValue,int.MinValue);
    ToolTip hint=new ToolTip();
    public Action BringHome,HideOrb,TestNow,Save;
    public FloatingOrb(){
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(284,SizePx);Cursor=Cursors.Hand;Text="转发状态";
        var menu=new ContextMenuStrip{ShowImageMargin=false};
        menu.Items.Add("打开主窗口",null,delegate{BringHome();});
        MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)restoredUntil=clock.ElapsedMilliseconds+4800;};
        menu.Items.Add("立即检测",null,delegate{TestNow();});
        menu.Items.Add("隐藏悬浮球",null,delegate{HideOrb();});ContextMenuStrip=menu;
        MouseDoubleClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)BringHome();};
        MouseDown+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left){dragging=true;cursor=Cursor.Position;old=AnchorPoint;Capture=true;}};
        MouseMove+=delegate{if(dragging){var p=Cursor.Position;Place(new Point(old.X+p.X-cursor.X,old.Y+p.Y-cursor.Y));}};
        MouseCaptureChanged+=delegate{if(!Capture&&dragging){dragging=false;if(Save!=null)Save();}};
        MouseUp+=delegate{if(dragging){dragging=false;Capture=false;Save();}};
        frame.Tick+=delegate{PaintFrame();};
        VisibleChanged+=delegate{if(Visible){PaintFrame();frame.Start();}else frame.Stop();};
        SetSignal(Signal.Idle);
    }
    public void Place(Point p){
        var r=Screen.FromPoint(new Point(p.X+35,p.Y+35)).WorkingArea;
        leftwards=p.X>r.Left+r.Width/2;Location=new Point(Math.Max(r.Left,Math.Min(p.X,r.Right-SizePx))-(leftwards?214:0),Math.Max(r.Top,Math.Min(p.Y,r.Bottom-SizePx)));
    }
    public void SetSignal(Signal next){
        if(signal==next&&hint.GetToolTip(this)!="")return;
        if(signal==Signal.Lost&&next==Signal.Online)restoredUntil=clock.ElapsedMilliseconds+2400;if(next!=Signal.Online)restoredUntil=0;frame.Interval=next==Signal.Idle?75:40;signal=next;string label=next==Signal.Online?"转发正常":next==Signal.Lost?"连接异常，正在重试":next==Signal.Checking?"检测中":"未启动";
        hint.SetToolTip(this,label+"  ·  双击打开，右键更多");AccessibleName=label;
        if(Visible){PaintFrame();frame.Start();}
    }
    static readonly Dictionary<int,Bitmap> frames=new Dictionary<int,Bitmap>();
    static void Light(Graphics g,float x,float y,float w,float h,Color color){
        using(var path=new GraphicsPath()){
            path.AddEllipse(x-w/2,y-h/2,w,h);
            using(var b=new PathGradientBrush(path)){
                b.CenterColor=color;b.SurroundColors=new[]{Ui.A(0,color)};
                g.FillPath(b,path);
            }
        }
    }
    public static Bitmap Render(Signal s,int step){
        step=s==Signal.Idle?0:step%48;
        int key=(int)s*48+step;
        Bitmap cached;
        if(frames.TryGetValue(key,out cached))return (Bitmap)cached.Clone();
        Color tint=Ui.C(s==Signal.Online?0x54F5AD:s==Signal.Checking?0xFFBC50:s==Signal.Lost?0xFF514B:0xC1C1BE);
        float a=step*7.5f-90, pulse=s==Signal.Lost?(float)(.76+.24*Math.Sin(a*Math.PI/180)):1;
        var result=new Bitmap(SizePx,SizePx,PixelFormat.Format32bppPArgb);
        using(var hi=new Bitmap(280,280,PixelFormat.Format32bppPArgb))using(var g=Graphics.FromImage(hi)){
            Ui.Ready(g);g.ScaleTransform(4,4);
            for(int i=7;i>0;i--)using(var b=new SolidBrush(Ui.A(14,Color.Black)))g.FillEllipse(b,9-i,12-i,52+2*i,52+2*i);
            using(var rim=new LinearGradientBrush(new Rectangle(6,6,58,58),Color.White,Color.Black,58f)){
                rim.InterpolationColors=new ColorBlend{Positions=new float[]{0,.15f,.31f,.54f,.74f,.87f,1},Colors=new[]{Ui.C(0x666663),Color.White,Ui.C(0x81827F),Ui.C(0x292B29),Ui.C(0x999B95),Ui.C(0xEFF0ED),Ui.C(0x383938)}};
                g.FillEllipse(rim,6,6,58,58);
            }
            Ui.Plate(g,new RectangleF(7.4f,7.4f,55.2f,55.2f),28,Ui.C(0x474945),Ui.C(0x101210),Ui.C(0x171916));
            using(var b=new SolidBrush(Ui.C(0x090B0A)))g.FillEllipse(b,9,9,52,52);
            var ring=new RectangleF(11,11,48,48);
            for(int i=6;i>=0;i--)using(var p=new Pen(Ui.A((int)(pulse*(i==0?(s==Signal.Lost?230:s==Signal.Idle?80:127):13)),tint),2.6f+i*1.3f))g.DrawEllipse(p,ring);
            if(s==Signal.Online||s==Signal.Checking){
                for(int i=0;i<64;i++){
                    float q=i/63f;
                    using(var p=new Pen(Ui.A((int)(255*q),Ui.Mix(tint,Color.White,(float)Math.Pow(q,9))),2.3f+q*.9f)){
                        p.StartCap=p.EndCap=LineCap.Round;g.DrawArc(p,ring,a-160+i*2.5f,2.6f);
                    }
                }
                float x=35+24*(float)Math.Cos(a*Math.PI/180),y=35+24*(float)Math.Sin(a*Math.PI/180);
                Light(g,x,y,18,18,Ui.A(225,tint));g.FillEllipse(Brushes.White,x-1.8f,y-1.8f,3.6f,3.6f);
            }
            Ui.Plate(g,new RectangleF(14,14,42,42),21,Ui.C(0x313430),Ui.C(0x090A09),Ui.A(150,Color.Black));
            Light(g,35,50,36,12,Ui.A((int)(pulse*74),tint));
            Light(g,28,20,31,11,Ui.A(70,Color.White));
            using(var pen=new Pen(Ui.A(105,Color.White),.8f))g.DrawArc(pen,15,15,40,40,211,84);
            if(s==Signal.Lost){
                using(var p=new Pen(Color.White,2.7f)){p.StartCap=p.EndCap=LineCap.Round;g.DrawLine(p,35,26,35,36);}
                g.FillEllipse(Brushes.White,33.4f,41,3.2f,3.2f);
            }else if(s==Signal.Idle)Ui.Mark(g,"power",25,25,Ui.Ink);
            else Ui.Orbit(g,35,35,.323f,0);
            using(var o=Graphics.FromImage(result)){Ui.Ready(o);o.InterpolationMode=InterpolationMode.HighQualityBicubic;o.DrawImage(hi,0,0,70,70);}
        }
        frames[key]=result;return (Bitmap)result.Clone();
    }

    public string Heading="未启动",Detail="双击打开助手";
    float expansion;
    bool leftwards;
    long restoredUntil;
    public static Bitmap Island(Signal s,int index,float t,bool left,string heading,string detail){
        var img=new Bitmap(284,70,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(img)){
            Ui.Ready(g);
            int extra=(int)(214*t),x=left?214-extra:0;
            if(extra>0){
                Ui.Plate(g,new RectangleF(x+7,7,56+extra,56),28,Ui.A(248,Ui.C(0x292B29)),Ui.A(249,Ui.C(0x111211)),Ui.A(105,Color.White));
                if(extra>145){
                    int start=left?x+26:75;
                    Ui.Text(g,heading,Ui.F(14,true),s==Signal.Online?Ui.C(0x91EFC1):s==Signal.Lost?Ui.C(0xFF928B):Color.White,start,11,extra-26,24,false,true);
                    Ui.Text(g,detail,Ui.F(12),Ui.C(0xDADAD8),start,34,extra-26,22,false,true);
                }
            }
            using(var orb=Render(s,index))g.DrawImageUnscaled(orb,left?214:0,0);
        }
        return img;
    }
    public Point AnchorPoint{get{return new Point(Left+(leftwards?214:0),Top);}}
    void PaintFrame(){
        if(!IsHandleCreated||!Visible||IsDisposed)return;
        var pt=Cursor.Position;
        bool open=!dragging&&(new Rectangle(AnchorPoint,new Size(70,70)).Contains(pt)||(expansion>.05f&&Bounds.Contains(pt))||clock.ElapsedMilliseconds<restoredUntil);
        expansion+=((open?1f:0f)-expansion)*.34f;
        if(expansion<.01f)expansion=0;if(expansion>.99f)expansion=1;
        int index=signal==Signal.Idle?0:(int)(clock.ElapsedMilliseconds/56%48);
        string title=Heading;
        if(signal==lastSignal&&index==lastIndex&&Math.Abs(expansion-lastExpansion)<.001f&&leftwards==lastLeft&&title==lastHeading&&Detail==lastDetail&&Location==lastPos)return;
        lastSignal=signal;lastIndex=index;lastExpansion=expansion;lastLeft=leftwards;lastHeading=title;lastDetail=Detail;lastPos=Location;
        using(var img=Island(signal,index,expansion,leftwards,title,Detail)){
            IntPtr image=img.GetHbitmap(Color.FromArgb(0));
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero),prev=SelectObject(dc,image);
            try{var origin=Point.Empty;var pos=Location;var size=ClientSize;var blend=new Blend{Alpha=255,Format=1};
                UpdateLayeredWindow(Handle,IntPtr.Zero,ref pos,ref size,dc,ref origin,0,ref blend,2);
            }finally{SelectObject(dc,prev);DeleteDC(dc);DeleteObject(image);}
        }
    }

    protected override void Dispose(bool disposing){
        if(disposing){frame.Dispose();hint.Dispose();if(ContextMenuStrip!=null)ContextMenuStrip.Dispose();}
        base.Dispose(disposing);
    }
}

public partial class ManagerForm {
    FloatingOrb orb;
    GlassButton orbButton;
    readonly string prefs=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LocalRelayUI","orb.txt");
    void OrbUi(){
        orbButton=Btn("悬浮球","orb",0,434,14,108,36,delegate{
            if(orb==null)return;
            if(orb.Visible)orb.Hide();else orb.Show();SaveOrb();
        },"显示或隐藏桌面悬浮球");
    }
    void InitOrb(){
        if(preview)return;
        orb=new FloatingOrb();
        var selector=new ToolStripMenuItem("切换线路");
        orb.ContextMenuStrip.Items.Insert(1,selector);
        orb.ContextMenuStrip.Opening+=delegate{
            selector.Enabled=!privacy&&!locked&&Enabled;selector.DropDownItems.Clear();if(privacy)return;
            foreach(var key in routes.Keys){string name=key;var item=new ToolStripMenuItem(name.Replace("&","&&")){Checked=name==current};
                item.Click+=delegate{if(name!=current)SwitchTo(name);};selector.DropDownItems.Add(item);}
        };
        orb.BringHome=delegate{Show();WindowState=FormWindowState.Normal;Activate();};
        orb.TestNow=delegate{if(core!=null){health.Next=0;RefreshUi();}else orb.BringHome();};
        orb.HideOrb=delegate{orb.Hide();SaveOrb();};orb.Save=SaveOrb;
        var area=Screen.FromControl(this).WorkingArea;Point p=new Point(area.Right-84,area.Top+area.Height/3);
        bool visible=true;
        try{string[] a=File.ReadAllText(prefs).Split(',');p=new Point(int.Parse(a[0]),int.Parse(a[1]));visible=a[2]=="1";}catch{}
        orb.Place(p);UpdateOrb();if(visible)orb.Show();
    }
    void SaveOrb(){
        if(orb==null)return;
        try{Directory.CreateDirectory(Path.GetDirectoryName(prefs));File.WriteAllText(prefs,orb.AnchorPoint.X+","+orb.Top+","+(orb.Visible?"1":"0"));}catch{}
    }
    void UpdateOrb(){
        if(orb==null)return;
        var span=TimeSpan.FromMilliseconds(Math.Max(0,uptime.ElapsedMilliseconds-onlineSince));
        orb.Heading=core==null?"转发已停止":health.Failures>0?"连接异常":!health.Verified?"正在检测": "主线   "+(int)span.TotalHours+span.ToString(@"\:mm\:ss");
        orb.Detail=core==null?"双击打开助手":health.Failures>0?(pending!=null?"正在重试":Math.Max(0,(health.Next-uptime.ElapsedMilliseconds+999)/1000)+" 秒后重试"):privacy?"已隐藏线路信息":(probeMs>0?probeMs+" ms   ":"")+(current);
        orb.SetSignal(core==null?Signal.Idle:health.Failures>0?Signal.Lost:!health.Verified?Signal.Checking:Signal.Online);
    }
    void DestroyOrb(){if(orb!=null){orb.Dispose();orb=null;}}
}


