using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

public class AppItem
{
    public string Name = "";
    public string Path = "";
    public bool Enabled = true;
    public bool Chromium = true;
}

public partial class ManagerForm : Form
{
    const string DefaultListen = "8899";

    string baseDir, iniPath;
    ProxyCore core;
    System.Windows.Forms.Timer tick;

    string cfgHost = "", cfgPort = "", cfgUser = "", cfgPass = "", cfgListen = DefaultListen;
    List<AppItem> apps = new List<AppItem>();

    static string BestLocalIp()
    {
        try
        {
            string best = null;
            int bestScore = -99;
            foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                string desc = (ni.Name + " " + ni.Description).ToLower();
                bool virt = desc.Contains("vpn") || desc.Contains("tap") || desc.Contains("tailscale")
                    || desc.Contains("radmin") || desc.Contains("virtual") || desc.Contains("vmware")
                    || desc.Contains("hyper-v") || desc.Contains("zerotier") || desc.Contains("wintun");
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                    string s = ua.Address.ToString();
                    if (s.StartsWith("169.254.") || s.StartsWith("127.")) continue;
                    int sc = 0;
                    if (s.StartsWith("192.168.")) sc = 6;
                    else if (s.StartsWith("10.")) sc = 5;
                    else if (s.StartsWith("172."))
                    {
                        string[] parts = s.Split('.');
                        int o = 0;
                        if (int.TryParse(parts[1], out o) && o >= 16 && o <= 31) sc = 5;
                    }
                    if (virt) sc -= 4;
                    if (sc > bestScore) { bestScore = sc; best = s; }
                }
            }
            if (best != null) return best;
        }
        catch { }
        return "127.0.0.1";
    }
    bool f1Registered;
    protected override void OnHandleDestroyed(EventArgs e){
        if(f1Registered)UnregisterHotKey(Handle,HotId);f1Registered=false;base.OnHandleDestroyed(e);
    }
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    const int HotId = 0x5A01;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { if(!preview&&Access.Key) f1Registered=RegisterHotKey(Handle, HotId, 0x4000, 0x70); } catch { }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == HotId)
        {
            privacy = !privacy;
            ApplyPrivacy();

            return;
        }
        base.WndProc(ref m);
    }
    string exitIp = "-";
    string geoText = "";


    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);


    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd,int cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [STAThread]
    public static void Main()
    {
        SetProcessDPIAware();
        int minW,minIo;ThreadPool.GetMinThreads(out minW,out minIo);ThreadPool.SetMinThreads(Math.Max(minW,64),Math.Max(minIo,64));
        InstallQr();if(UserChoice()||ForwardWeb())return;
        bool created = false;
        oneInstance = new System.Threading.Mutex(true, "星轨_Orbit_SingleInstance_v2", out created);
        if (!created)
        {
            IntPtr existing = FindWindow(null, "星轨 2.0 预发布版 · ORBIT by LIDE");
            if (existing != IntPtr.Zero) { ShowWindow(existing, 9); SetForegroundWindow(existing); return; }
            OrbitNotice.Show("星轨已在运行。请返回已打开的窗口。",
                "星轨", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Application.EnableVisualStyles();
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768;
        Application.SetCompatibleTextRenderingDefault(false);
        if(!Access.Start())return;Application.Run(new ManagerForm());
    }

    static System.Threading.Mutex oneInstance;

    public ManagerForm()
    {
        baseDir = Path.GetDirectoryName(Application.ExecutablePath);
        iniPath = Path.Combine(baseDir, "proxy.ini");
        LoadConfig();LoadEnv();
        RepairPaths();
        AutoDiscover();
        BuildUi();
        RenderApps();
        if (cfgHost.Length > 0 && HostError(cfgHost)=="" && PortOk(cfgPort)&&PortOk(cfgListen)) StartProxy();

        tick = new System.Windows.Forms.Timer();
        tick.Interval = 1000;
        int interval=0; tick.Tick += delegate { Maintenance(interval);PollLines();Daily(false);if(interval%30==0)Daily(true);RenderExposure();if(++interval%30==0)AuditNetwork();if(interval%8==0){phoneIp="";UpdatePhoneHint();} RefreshUi();if(uptime.ElapsedMilliseconds>=nextSync)SyncPlans(); };
        Shown+=delegate{InitTray();WatchNetwork();StartBroker();AuditNetwork();SyncPlans();RefreshUi();InitOrb();};
        tick.Start();

        FormClosing += delegate { if (core != null) {StopMobile();core.Stop();} };
    }

    // ---------- 配置 ----------
    static bool PortOk(string s)
    {
        int n;
        return int.TryParse(s, out n) && n >= 1 && n <= 65535;
    }

    void LoadConfig()
    {
        
        foreach (string raw in ReadSettings())
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string k = line.Substring(0, eq).Trim();
            string v = line.Substring(eq + 1).Trim();
            switch (k)
            {
                case "host": cfgHost = v; break;
                case "port": cfgPort = v; break;
                case "user": cfgUser = v; break;
                case "pass": cfgPass = v; break;
                case "listen": cfgListen = PortOk(v) ? v : DefaultListen; break;
                case "app":
                    {
                        string[] p = v.Split('|');
                        if (p.Length >= 3)
                        {
                            var a = new AppItem();
                            a.Name = p[0]; a.Path = p[1];
                            a.Enabled = p[2] == "1";
                            a.Chromium = p.Length > 3 ? p[3] == "1" : GuessChromium(p[1]);
                            apps.Add(a);
                        }
                        break;
                    }
            }
        }
        if (apps.Count == 0) SeedDefaultApps();
    }

    void SeedDefaultApps()
    {
        string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string p86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        AddIfExists("Antigravity", Path.Combine(la, @"Programs\antigravity\Antigravity.exe"));
        AddIfExists("Gemini", Path.Combine(la, @"Google\Gemini\Gemini.exe"));
        AddIfExists("Chrome", Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"));
        AddIfExists("Edge", Path.Combine(p86, @"Microsoft\Edge\Application\msedge.exe"));
    }

    void AddIfExists(string name, string path)
    {
        if (!File.Exists(path)) return;
        var a = new AppItem();
        a.Name = name; a.Path = path; a.Enabled = false; a.Chromium = GuessChromium(path);
        apps.Add(a);
    }

    // 换电脑后自动把失效的路径重新找回来
    void RepairPaths()
    {
        foreach (AppItem a in apps)
        {
            if (File.Exists(a.Path)) continue;
            string found = Locate(a.Name);
            if (found != null) { a.Path = found; a.Chromium = GuessChromium(found); }
        }
    }

    // 本机装了但列表里没有的常见程序，自动补进来（默认不勾选）
    void AutoDiscover()
    {
        string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string p86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string[][] known = new string[][]
        {
            new string[] { "Antigravity", Path.Combine(la, @"Programs\antigravity\Antigravity.exe") },
            new string[] { "Gemini", Path.Combine(la, @"Google\Gemini\Gemini.exe") },
            new string[] { "Chrome", Path.Combine(pf, @"Google\Chrome\Application\chrome.exe") },
            new string[] { "Edge", Path.Combine(p86, @"Microsoft\Edge\Application\msedge.exe") }
        };
        foreach (string[] k in known)
        {
            if (!File.Exists(k[1])) continue;
            bool has = false;
            foreach (AppItem a in apps) { if (a.Name.Equals(k[0], StringComparison.OrdinalIgnoreCase)) { has = true; break; } }
            if (has) continue;
            var na = new AppItem();
            na.Name = k[0]; na.Path = k[1]; na.Enabled = false; na.Chromium = GuessChromium(k[1]);
            apps.Add(na);
        }
    }

    static string Locate(string name)
    {
        try
        {
            string[] keys = new string[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + name + ".exe",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\" + name + ".exe"
            };
            foreach (string k in keys)
            {
                using (var hk = Registry.LocalMachine.OpenSubKey(k))
                {
                    if (hk != null)
                    {
                        object v = hk.GetValue("");
                        if (v != null && File.Exists(v.ToString())) return v.ToString();
                    }
                }
                using (var hk = Registry.CurrentUser.OpenSubKey(k))
                {
                    if (hk != null)
                    {
                        object v = hk.GetValue("");
                        if (v != null && File.Exists(v.ToString())) return v.ToString();
                    }
                }
            }
        }
        catch { }

        string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string p86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string n = name.ToLower();
        string[] cands = null;
        if (n == "antigravity") cands = new string[] { Path.Combine(la, @"Programs\antigravity\Antigravity.exe") };
        else if (n == "gemini")
        {
            var found = new List<string>();
            found.Add(Path.Combine(la, @"Google\Gemini\Gemini.exe"));
            try
            {
                string root = Path.Combine(la, @"Google\Gemini");
                if (Directory.Exists(root))
                    foreach (string d in Directory.GetDirectories(root))
                        found.Add(Path.Combine(d, "Gemini.exe"));
            }
            catch { }
            cands = found.ToArray();
        }
        else if (n == "chrome") cands = new string[] { Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"), Path.Combine(p86, @"Google\Chrome\Application\chrome.exe") };
        else if (n == "edge") cands = new string[] { Path.Combine(p86, @"Microsoft\Edge\Application\msedge.exe"), Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe") };
        if (cands != null)
            foreach (string c in cands) if (File.Exists(c)) return c;
        return null;
    }

    bool SaveConfig()
    {
        if(locked)return false;
        var sb = new StringBuilder();
        sb.AppendLine("host=" + cfgHost);
        sb.AppendLine("port=" + cfgPort);
        sb.AppendLine("user=" + cfgUser);
        sb.AppendLine("pass=" + cfgPass);
        sb.AppendLine("listen=" + cfgListen);
        foreach (AppItem a in apps)
            sb.AppendLine("app=" + a.Name + "|" + a.Path + "|" + (a.Enabled ? "1" : "0") + "|" + (a.Chromium ? "1" : "0"));
        try { Store(sb.ToString());return true; }
        catch (Exception) { if(!preview)OrbitNotice.Show(this,"无法写入配置，请检查程序所在文件夹是否可写，以及磁盘空间是否充足。","星轨",MessageBoxButtons.OK,MessageBoxIcon.Warning);return false; }
    }

    void StartProxy(bool hot = false)
    {
        LoadEnv();ResetChecks();
        if(core!=null&&core.IsRunning&&(hot||core.ListenPort==int.Parse(cfgListen))){
            core.Apply(new ProxyCore.Target(cfgHost,int.Parse(cfgPort),cfgUser,cfgPass));
            exitIp="-";geoText="";ApplyState();txt("已应用线路。新连接使用新出口，已有连接可能保留旧出口。");
            if(!preview)RefreshUi();return;
        }
        if (core != null) { {StopMobile();core.Stop();} core = null; }
        int wantPort = int.Parse(cfgListen);
        ProxyCore good = null;
        int usedPort = wantPort;
        for (int i = 0; i <= 4 && wantPort+i<=65535; i++)
        {
            usedPort = wantPort + i;
            var t = new ProxyCore{ListenAddress="127.0.0.1"};
            t.ListenPort = usedPort;
            t.UpHost = cfgHost;
            t.UpPort = int.Parse(cfgPort);
            t.UpUser = cfgUser;
            t.UpPass = cfgPass;
            t.MaxConnections = 128;
            t.ConnectTimeoutMs = 8000;
            t.Log = delegate (string s) { if(core==null||core==t)Log(s); };
            if (t.Start()) { good = t; break; }
        }
        if (good == null)
        {
            if(fixedApps.Count==0)CloseChannels();
            if(guard.Enabled&&launched.Active)OnLost("本地监听启动失败，请检查端口。");
            Log("端口 " + wantPort + " 到 " + (wantPort + 4) + " 都被占着，请更换本地端口。");
            ApplyState();
            return;
        }
        if (usedPort != wantPort)
        {
            cfgListen = usedPort.ToString();
            if (privacy && edit != null && edit.Length > 4) edit[4] = cfgListen;
            slotListen.Box.Text = privacy ? "••••" : cfgListen;
            SaveConfig();
            Log("原端口 " + wantPort + " 被占用，已自动改用 " + usedPort + "（已经开着的程序需要重开一次）");
        }
        core = good;foreach(var ch in ports)if(!fixedApps.ContainsKey(ch.Key))ch.Value.ParentRoute=core;
        exitIp = "-";geoText="";
        txt("正在检测出口…");
        ApplyState();
    }

    void OnAddClick()
    {
        var dlg = new OpenFileDialog();
        dlg.Title = "选择要走这条 IP 的程序";
        dlg.Filter = "程序 (*.exe)|*.exe";
        if (dlg.ShowDialog() != DialogResult.OK) return;
        var a = new AppItem();
        a.Path = dlg.FileName;
        a.Name = Path.GetFileNameWithoutExtension(dlg.FileName);
        a.Enabled = true;
        a.Chromium = GuessChromium(a.Path);
        if(apps.Exists(p=>string.Equals(a.Path,p.Path,StringComparison.OrdinalIgnoreCase))){txt("该应用已经在列表中。");return;}
        apps.Add(a);
        SaveConfig();
        RenderApps();
        Log("已添加 " + a.Name);
    }

    static bool GuessChromium(string path)
    {
        string n = Path.GetFileName(path).ToLower();
        return n=="codex.exe"||n=="chatgpt.exe"||n == "chrome.exe" || n == "msedge.exe" || n == "brave.exe" || n == "chromium.exe"
            || n == "antigravity.exe" || n == "code.exe" || n == "opera.exe" || n == "vivaldi.exe"
            || n == "gemini.exe";
    }

    bool StartOne(AppItem a,Session s){
        var channel=s==null?Channel(a):s.Channel;
        string proxy="http://127.0.0.1:"+channel.ListenPort;
        var psi=new ProcessStartInfo(a.Path){WorkingDirectory=Path.GetDirectoryName(a.Path),UseShellExecute=false};
        var p=Rule(a);
        int area=s!=null?s.Area:p.Area<0?city:p.Area;
        int z=s!=null?s.Zone:p.Zone<0?area:p.Zone;
        SetArea(psi,area,z);
        if(handOff||s!=null){
            psi.EnvironmentVariables["BROWSER"]=Application.ExecutablePath;
            psi.EnvironmentVariables["ORBIT_WEB_PIPE"]=broker;
            psi.EnvironmentVariables["ORBIT_ROUTE"]=s!=null?s.Token:WebKey(a);
        }
        foreach(string k in new[]{"HTTP_PROXY","HTTPS_PROXY","ALL_PROXY"})psi.EnvironmentVariables[k]=proxy;
        if(a.Chromium&&!IsClaude(a))psi.Arguments="--proxy-server="+proxy+(area>0?" --accept-lang="+locales[area]+" --lang="+locales[area]:"");
        if(preview)throw new InvalidOperationException();
        var proc=Process.Start(psi);
        bool tracked=(s==null?launched:s.Group).Track(proc);
        if(tracked&&s==null)mainApps[a.Path]=proc;
        return tracked;
    }
    void LaunchChecked(){
        if(core==null||!core.IsRunning){
            if(!privacy){editMode=true;LayoutOrbit();Guide();}
            else txt("请先退出隐私模式并启动转发。");
            return;
        }
        if(!apps.Exists(a=>a.Enabled)){OrbitNotice.Show(this,"请打开应用右侧的开关。列表中没有想用的应用时，点「添加应用」，也可以拖入快捷方式。","先选择应用");return;}
        int started=0,waiting=0,skip=0,handoff=0,number=0;
        var notes=new List<string>();
        foreach(var a in apps){
            if(!a.Enabled)continue;
            number++;
            string label=privacy?"应用 "+number:a.Name;
            Action<string> skipped=delegate(string reason){skip++;notes.Add(label+"　"+reason);};
            try{
                if(!File.Exists(a.Path)){skipped("找不到程序，请重新添加。");continue;}
                if(MainRunning(a)){skipped("已由星轨启动，无需重复打开。");continue;}
                Session existing;
                if(fixedApps.TryGetValue(a.Path,out existing)){
                    existing.Group.Prune();
                    if(existing.Group.Active||existing.Launch){skipped("已在运行或正在验证。");continue;}
                    Release(existing);
                }
                var p=Rule(a);
                string block=StrictIssue(a,p);
                if(block!=""){skipped(block+"。请点应用旁的线路设置核对。");continue;}
                if(AlreadyRunning(a)){skipped("程序已在运行，请完全退出后再启动。");continue;}
                if(!string.IsNullOrEmpty(p.Route)){
                    if(!ValidLine(p.Route)){skipped("专线配置不完整，请重新指定线路。");continue;}
                    var s=CreateLine(a,p);CheckLine(s);waiting++;continue;
                }
                if(!health.Verified||health.Failures>0){skipped("主线尚未验证通过，请等待连接或重新检测。");continue;}
                if(StartOne(a,null))started++;
                else{handoff++;notes.Add(label+"　启动器已移交，星轨无法确认应用是否沿用线路。");}
            }catch{skipped("未能启动，请核对程序路径和线路配置。");}
        }
        string result="已启动 "+started+" · 专线验证中 "+waiting+" · 跳过 "+skip+(handoff>0?" · 待确认 "+handoff:"");
        Log(result);
        if(notes.Count>0)OrbitNotice.Show(this,result+"\n\n"+string.Join("\n\n",notes),"应用启动结果");
    }
    static bool AlreadyRunning(AppItem a){
        bool running=false;
        foreach(var proc in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(a.Path)))using(proc){
            try{
                if(proc.HasExited)continue;
                if(string.Equals(proc.MainModule.FileName,a.Path,StringComparison.OrdinalIgnoreCase))running=true;
            }catch(System.ComponentModel.Win32Exception){try{if(!proc.HasExited)running=true;}catch{}}
            catch{}
        }
        return running;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if ((core != null && core.IsRunning)||fixedApps.Count>0)
        {
            using(var prompt=new ExitPrompt()){
                if(prompt.ShowDialog(this)!=DialogResult.OK){e.Cancel=true;return;}
            }
        }
        base.OnFormClosing(e);
    }

    void Log(string msg)
    {
        txt(msg);
        try { if(!preview) RecordState(msg); } catch { }
    }
}




