using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

// 自包含 HTTP/HTTPS 转发中继：带上游 Basic 认证，支持 CONNECT 隧道、明文 HTTP 转发、PAC
public class ProxyCore
{
    public string ListenAddress = "0.0.0.0";
    public int ListenPort = 8899;
    public string UpHost = "";
    public int UpPort = 0;
    public string UpUser = "";
    public string UpPass = "";
    public int MaxConnections = 15;
    public int ConnectTimeoutMs = 8000;
    public bool UsePac = true;

    public bool IsRunning { get { return running; } }
    public string LastError = "";
    public Action<string> Log = delegate { };

    long errStamp = 0;

    // 同一个错误短时间内只写一次日志，避免刷屏
    void ErrLog(string msg)
    {
        LastError = msg;
        long now = DateTime.Now.Ticks;
        if (now - errStamp > TimeSpan.TicksPerSecond * 3)
        {
            errStamp = now;
            Log(msg);
        }
    }

    volatile bool running = false;
    public sealed class Target {
        public readonly string Host,Auth,User,Pass;
        public readonly int Port;
        public volatile bool Socks5;
        public Target(string h,int p,string u,string pw){
            string raw=h??"";
            if(raw.StartsWith("socks5h://",StringComparison.OrdinalIgnoreCase)){Socks5=true;raw=raw.Substring(10);}
            else if(raw.StartsWith("socks5://",StringComparison.OrdinalIgnoreCase)){Socks5=true;raw=raw.Substring(9);}
            Host=raw;Port=p;User=u??"";Pass=pw??"";
            Auth=string.IsNullOrEmpty(u)?null:"Basic "+Convert.ToBase64String(Encoding.UTF8.GetBytes(u+":"+pw));
        }
    }
    public volatile Target Destination;
    public volatile ProxyCore ParentRoute;
    public long Sent,Count;
    public readonly Queue<string> Events=new Queue<string>();
    readonly HashSet<TcpClient> sessions=new HashSet<TcpClient>();
    void Record(string state){
        lock(Events){if(Events.Count>=250)Events.Dequeue();Events.Enqueue(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+","+state);}
    }
    public void Apply(Target t){
        UpHost=t.Host;UpPort=t.Port;Destination=t;LastError="";
    }
    int activeCount = 0;
    public long Received;
    readonly object evidenceLock=new object();
    Target seen;
    DateTime seenAt;
    public DateTime LastReply {
        get{lock(evidenceLock)return running&&seen!=null&&ReferenceEquals(seen,(ParentRoute??this).Destination)?seenAt:DateTime.MinValue;}
    }
    void MarkReply(Target t){
        lock(evidenceLock){
            if(!running||!ReferenceEquals(t,(ParentRoute??this).Destination))return;
            seen=t;seenAt=DateTime.Now;
        }
    }
    readonly HashSet<TcpClient> upstreams=new HashSet<TcpClient>();
    void CloseUpstream(TcpClient up){
        lock(upstreams)upstreams.Remove(up);
        try{up.Close();}catch{}
    }

    public static string[] PacDomains = new string[]
    {
        "google.com", "googleapis.com", "gstatic.com", "googleusercontent.com", "youtube.com",
        "withgoogle.com", "ggpht.com", "google-analytics.com", "googletagmanager.com",
        "x.com", "twitter.com", "twimg.com", "t.co",
        "openai.com", "chatgpt.com", "oaistatic.com", "oaiusercontent.com",
        "facebook.com", "fbcdn.net", "instagram.com", "cdninstagram.com", "whatsapp.com",
        "telegram.org", "t.me", "telesco.pe",
        "github.com", "githubusercontent.com", "wikipedia.org",
        "reddit.com", "discord.com", "discordapp.com", "netflix.com", "spotify.com",
        "ipify.org", "ipinfo.io", "ip-api.com", "ip.sb", "ident.me", "whatismyipaddress.com",
        "antigravity.google", "gemini.google.com", "anthropic.com", "claude.ai"
    };

    public bool Start()
    {
        if(Destination==null)Destination=new Target(UpHost,UpPort,UpUser,UpPass);
        // 1) 正常绑定
        bool ok = TryBind(false);
        // 2) 半秒后再试（多半是上次刚退出，端口还没释放完）
        if (!ok) { Thread.Sleep(500); ok = TryBind(false); }

        bool reused = false;
        
        if (!ok)
        {
            if (ListenPort < 1 || ListenPort > 65535)
                Log("本地端口 " + ListenPort + " 不合法（要 1 到 65535 之间），请改成 8899 这类端口再点「启动」");
            else
                Log("启动失败: " + startError);
            return false;
        }
        Log("线路已启动，监听 " + ListenAddress + ":" + ListenPort + " → " + UpHost + ":" + UpPort
            + (reused ? "（端口复用）" : ""));
        return true;
    }

    string startError = "";
    Socket sock;

    bool TryBind(bool reuse)
    {
        try
        {
            var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            if (reuse) s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            s.Bind(new IPEndPoint(IPAddress.Parse(ListenAddress), ListenPort));
            s.Listen(500);ListenPort=((IPEndPoint)s.LocalEndPoint).Port;
            sock = s;
            running = true;
            var t = new Thread(AcceptLoop);
            t.IsBackground = true;
            t.Start();
            return true;
        }
        catch (Exception ex) { startError = ex.Message; return false; }
    }

    public void Stop()
    {
        running = false;
        lock(evidenceLock)seen=null;
        lock(upstreams){foreach(var up in upstreams)try{up.Close();}catch{} upstreams.Clear();}
        try { if (sock != null) sock.Close(); } catch { }
        lock(sessions){foreach(var c in sessions)try{c.Close();}catch{}}Log("线路已停止");
    }

    void AcceptLoop()
    {
        var listener=sock;
        while (running && object.ReferenceEquals(listener,sock))
        {
            TcpClient client = null;
            try
            {
                Socket sc = listener.Accept();
                client = new TcpClient();
                client.Client = sc;
            }
            catch (SocketException ex) {
                if(running && (ex.SocketErrorCode==SocketError.ConnectionReset||ex.SocketErrorCode==SocketError.ConnectionAborted)) continue;
                if(running && object.ReferenceEquals(sock,listener)){running=false;try{listener.Close();}catch{}}
                break;
            }
            catch { if(running && object.ReferenceEquals(sock,listener))running=false;break; }
            if (!running||!object.ReferenceEquals(listener,sock)) { try { client.Close(); } catch { } break; }

            if (Interlocked.Increment(ref activeCount) > MaxConnections)
            {
                Interlocked.Decrement(ref activeCount);
                try
                {
                    var ns = client.GetStream();
                    byte[] b = Encoding.ASCII.GetBytes("HTTP/1.1 503 Busy\r\nContent-Length: 0\r\n\r\n");
                    ns.Write(b, 0, b.Length);
                    ns.Flush();
                }
                catch { }
                try { client.Close(); } catch { }
                continue;
            }
            var destination=(ParentRoute??this).Destination;
            lock(sessions){if(!running){client.Close();Interlocked.Decrement(ref activeCount);break;}sessions.Add(client);}
            Interlocked.Increment(ref Count);Record("accepted");
            var worker = new Thread(delegate (object o)
            {
                var c = (TcpClient)o;
                try { Handle(c,destination); }
                catch { }
                finally {lock(sessions)sessions.Remove(c);Record("closed");try { c.Close(); } catch { } Interlocked.Decrement(ref activeCount); }
            }, 262144);
            worker.IsBackground = true;
            worker.Start(client);
        }
    }

    void Handle(TcpClient client,Target destination)
    {
        // 读超时必须为 0：流式响应（SSE / 模型逐字吐 token）可能长时间没有数据，
        // 设成 8 秒会在思考期间被强判断流，表现为 unexpected EOF
        client.NoDelay = true;                 // 关 Nagle，小包立刻发，省每个包最多 40ms
        client.ReceiveBufferSize = 262144;
        client.SendBufferSize = 262144;
        client.ReceiveTimeout = 0;
        client.SendTimeout = 30000;
        NetworkStream cs = client.GetStream();

        string first = ReadLine(cs);
        if (first == null) return;
        string[] parts = first.Split(' ');
        if (parts.Length < 2) return;
        string method = parts[0].ToUpper();
        string target = parts[1];

        string localIp = ((IPEndPoint)client.Client.LocalEndPoint).Address.ToString();
        string localPath = null;
        if (method == "GET")
        {
            if (target.StartsWith("/")) localPath = target.Split('?')[0];
            else
            {
                Uri u;
                if (Uri.TryCreate(target, UriKind.Absolute, out u) && u.Scheme == "http" && u.Port == ListenPort &&
                    (u.Host == localIp || u.Host == "127.0.0.1" || u.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)))
                    localPath = u.AbsolutePath;
            }
        }
        if (localPath != null && (localPath.Equals("/orbit-setup", StringComparison.OrdinalIgnoreCase) || localPath.Equals("/orbit.pac", StringComparison.OrdinalIgnoreCase)))
        {
            DrainHeaders(cs);
            string ip = localIp, hp = ip + ":" + ListenPort;
            bool setup = localPath.Equals("/orbit-setup", StringComparison.OrdinalIgnoreCase);
            string content=setup?(@"<!doctype html><html lang=""zh""><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1""><title>星轨 · 手机共享</title><style>body{background:#141615;color:#f3f4f2;font:16px/1.65 system-ui;margin:9vh auto;padding:0 6%;max-width:480px}small{color:#88e9b0;letter-spacing:2px}section{border:1px solid #383d39;border-radius:24px;padding:18px;background:#222523}input,button{display:block;width:100%;box-sizing:border-box;border:0;border-radius:14px;font:500 15px system-ui;padding:14px}input{background:#151715;color:white;margin:10px 0}button{color:#142319;background:#a1f1c3}p{color:#c1c5c2}summary{padding:10px 0;font-weight:600}details{border-bottom:1px solid #343836}</style><small>◎　星轨　/　2.0</small><h1>连接电脑主线路</h1><p>扫码已打开说明页。保存 Wi-Fi 设置后才会生效。</p><section>自动配置网址<input readonly id=""url"" value=""http://HOSTPORT/orbit.pac""><button id=""copy"">复制网址</button></section><details id=""apple""><summary>iPhone</summary><p>设置 → 无线局域网 → 当前网络旁的 ⓘ → 配置代理 → 自动。粘贴网址，点「存储」。</p></details><details id=""android""><summary>安卓</summary><p>打开当前 WLAN 的网络详情，编辑网络 → 高级选项 → 代理 → 自动配置，粘贴网址并保存。不同机型名称可能不同。</p></details><p>没有自动选项？选「手动」，服务器填 HOSTONLY，端口填 PORTONLY，无需认证。</p><p>仅支持代理的请求走主线路。请在手机浏览器核对公网 IP。停止共享前，将此 Wi-Fi 的代理恢复为原设置。</p><script>document.getElementById(/Android/i.test(navigator.userAgent)?'android':'apple').open=true;const u=document.getElementById('url');u.onclick=()=>u.select();document.getElementById('copy').onclick=function(){u.focus();u.select();u.setSelectionRange(0,u.value.length);let ok=false;try{ok=document.execCommand('copy')}catch(e){}this.textContent=ok?'已复制，请前往 Wi-Fi 设置':'长按上方网址复制'}</script></html>").Replace("HOSTPORT",hp).Replace("HOSTONLY",ip).Replace("PORTONLY",ListenPort.ToString()):"function FindProxyForURL(url, host){return 'PROXY "+hp+"';}";
            byte[] payload=Encoding.UTF8.GetBytes(content);
            byte[] headers=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nCache-Control: no-store\r\nContent-Type: "+(setup?"text/html; charset=utf-8":"application/x-ns-proxy-autoconfig")+"\r\nContent-Length: "+payload.Length+"\r\nConnection: close\r\n\r\n");
            cs.Write(headers,0,headers.Length);cs.Write(payload,0,payload.Length);cs.Flush();return;
        }
        // PAC 请求
        if (localPath != null && localPath.Equals("/proxy.pac", StringComparison.OrdinalIgnoreCase))
        {
            DrainHeaders(cs);
            string pac = BuildPac("PROXY " + localIp + ":" + ListenPort);
            byte[] body = Encoding.UTF8.GetBytes(pac);
            var sb = new StringBuilder();
            sb.Append("HTTP/1.1 200 OK\r\n");
            sb.Append("Content-Type: application/x-ns-proxy-autoconfig\r\n");
            sb.Append("Content-Length: ").Append(body.Length).Append("\r\n");
            sb.Append("Connection: close\r\n\r\n");
            byte[] head = Encoding.UTF8.GetBytes(sb.ToString());
            cs.Write(head, 0, head.Length);
            cs.Write(body, 0, body.Length);
            cs.Flush();
            return;
        }

        if (method == "CONNECT")
        {
            DoConnect(client, cs, target,destination);
            return;
        }

        DoHttp(client, cs, method, target,destination);
    }

    static bool ReadExact(Stream s,byte[] buf,int count){
        int off=0;
        while(off<count){
            int n=s.Read(buf,off,count-off);
            if(n<=0)return false;
            off+=n;
        }
        return true;
    }
    bool Socks5Handshake(NetworkStream us,Target destination,string destHost,int destPort){
        us.ReadTimeout=ConnectTimeoutMs;
        bool hasAuth=!string.IsNullOrEmpty(destination.User);
        byte[] greet=hasAuth?new byte[]{5,2,0,2}:new byte[]{5,1,0};
        us.Write(greet,0,greet.Length);Interlocked.Add(ref Sent,greet.Length);us.Flush();
        byte[] rep=new byte[2];
        if(!ReadExact(us,rep,2)||rep[0]!=5||rep[1]==0xFF){
            ErrLog("SOCKS5 代理握手失败或不支持当前认证方式");return false;
        }
        if(rep[1]==2){if(!hasAuth)return false;
            byte[] ub=Encoding.UTF8.GetBytes(destination.User),pb=Encoding.UTF8.GetBytes(destination.Pass);
            if(ub.Length>255||pb.Length>255){ErrLog("SOCKS5 用户名或密码过长");return false;}
            byte[] auth=new byte[3+ub.Length+pb.Length];
            auth[0]=1;auth[1]=(byte)ub.Length;Buffer.BlockCopy(ub,0,auth,2,ub.Length);
            auth[2+ub.Length]=(byte)pb.Length;Buffer.BlockCopy(pb,0,auth,3+ub.Length,pb.Length);
            us.Write(auth,0,auth.Length);Interlocked.Add(ref Sent,auth.Length);us.Flush();
            if(!ReadExact(us,rep,2)||rep[0]!=1||rep[1]!=0){
                Record("upstream_rejected");ErrLog("认证失败：SOCKS5 用户名或密码不对");return false;
            }
        }else if(rep[1]!=0){ErrLog("SOCKS5 代理要求不支持的认证方式");return false;}
        string cleanHost=destHost.Trim('[',']');
        IPAddress ip;
        byte[] req;
        if(IPAddress.TryParse(cleanHost,out ip)){
            byte[] ab=ip.GetAddressBytes();
            req=new byte[6+ab.Length];
            req[0]=5;req[1]=1;req[2]=0;req[3]=(byte)(ab.Length==4?1:4);
            Buffer.BlockCopy(ab,0,req,4,ab.Length);
            req[4+ab.Length]=(byte)(destPort>>8);req[5+ab.Length]=(byte)(destPort&0xFF);
        }else{
            byte[] hb=Encoding.UTF8.GetBytes(cleanHost);
            if(hb.Length>255)return false;
            req=new byte[7+hb.Length];
            req[0]=5;req[1]=1;req[2]=0;req[3]=3;req[4]=(byte)hb.Length;
            Buffer.BlockCopy(hb,0,req,5,hb.Length);
            req[5+hb.Length]=(byte)(destPort>>8);req[6+hb.Length]=(byte)(destPort&0xFF);
        }
        us.Write(req,0,req.Length);Interlocked.Add(ref Sent,req.Length);us.Flush();
        byte[] head=new byte[4];
        if(!ReadExact(us,head,4)||head[0]!=5||head[1]!=0){
            Record("upstream_rejected");ErrLog("SOCKS5 上游拒绝连接（错误码 "+(head[0]==5?head[1].ToString():"协议异常")+"）");return false;
        }
        int skip=head[3]==1?6:head[3]==4?18:0;
        if(head[3]==3){int len=us.ReadByte();if(len<0)return false;skip=len+2;}
        if(skip==0)return false;
        if(skip>0){byte[] drain=new byte[skip];if(!ReadExact(us,drain,skip))return false;}
        us.ReadTimeout=System.Threading.Timeout.Infinite;
        return true;
    }
    void DoConnect(TcpClient client, NetworkStream cs, string target,Target destination)
    {
        DrainHeaders(cs);

        string host = target;
        int port = 443;
        int bracket = target.LastIndexOf(']');
        int idx = target.LastIndexOf(':');
        if (idx > 0 && idx > bracket)
        {
            host = target.Substring(0, idx);
            if (!int.TryParse(target.Substring(idx + 1), out port) || port < 1 || port > 65535)
            {
                RejectHttp(cs, 400, "Bad Request");
                return;
            }
        }

        if (destination.Socks5)
        {
            TcpClient sup = ConnectUpstream(destination);
            if (sup == null)
            {
                Record("connect_failed");
                ErrLog("连不上服务器 " + destination.Host + ":" + destination.Port + " —— 检查地址、端口，以及本机网络");
                WriteSimple(cs, "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\n\r\n");
                return;
            }
            try
            {
                NetworkStream sus = sup.GetStream();
                if (!Socks5Handshake(sus, destination, host, port))
                {
                    WriteSimple(cs, "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\n\r\n");
                    return;
                }
                WriteSimple(cs, "HTTP/1.1 200 Connection Established\r\n\r\n");
                PipeBoth(cs, sus, destination, sup);
            }
            catch { }
            finally { CloseUpstream(sup); }
            return;
        }

        var authHeader=destination.Auth;TcpClient up = ConnectUpstream(destination);
        if (up == null)
        {
            Record("connect_failed");
            ErrLog("连不上服务器 " + destination.Host + ":" + destination.Port + " —— 检查地址、端口，以及本机网络");
            WriteSimple(cs, "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\n\r\n");
            return;
        }

        try
        {
            NetworkStream us = up.GetStream();
            var sb = new StringBuilder();
            sb.Append("CONNECT ").Append(host).Append(':').Append(port).Append(" HTTP/1.1\r\n");
            sb.Append("Host: ").Append(host).Append(':').Append(port).Append("\r\n");
            if (authHeader != null) sb.Append("Proxy-Authorization: ").Append(authHeader).Append("\r\n");
            sb.Append("\r\n");
            byte[] req = Encoding.ASCII.GetBytes(sb.ToString());
            us.Write(req, 0, req.Length);Interlocked.Add(ref Sent,req.Length);
            us.Flush();

            us.ReadTimeout=ConnectTimeoutMs;
            string status = ReadLine(us);
            if (status == null || !status.StartsWith("HTTP/", StringComparison.OrdinalIgnoreCase))
            {
                if(authHeader!=null){
                    ErrLog("当前代理未返回 HTTP 响应。SOCKS5 线路请明确填写 socks5:// 前缀。");
                    RejectHttp(cs,502,"Bad Gateway");return;
                }
                // Only try another protocol without credentials.
                CloseUpstream(up); up = null;
                TcpClient sup = ConnectUpstream(destination);
                if (sup != null)
                {
                    try
                    {
                        NetworkStream sus = sup.GetStream();
                        if (Socks5Handshake(sus, destination, host, port))
                        {
                            destination.Socks5 = true;
                            WriteSimple(cs, "HTTP/1.1 200 Connection Established\r\n\r\n");
                            PipeBoth(cs, sus, destination, sup);
                            return;
                        }
                    }
                    catch { }
                    finally { CloseUpstream(sup); }
                }
                WriteSimple(cs, "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\n\r\n");
                return;
            }
            DrainHeaders(us);
            us.ReadTimeout=System.Threading.Timeout.Infinite;

            if (status.Split(' ').Length<2||status.Split(' ')[1]!="200")
            {
                Record("upstream_rejected");if (status.IndexOf("407") >= 0) ErrLog("认证失败：用户名或密码不对（上游返回 407）");
                else if (status.IndexOf("429") >= 0) ErrLog("上游限速了，稍等一会儿再试");
                else ErrLog("上游拒绝了这次连接：" + status.Trim());
                WriteSimple(cs, "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\n\r\n");
                return;
            }

            WriteSimple(cs, "HTTP/1.1 200 Connection Established\r\n\r\n");
            PipeBoth(cs,us,destination,up);
        }
        catch { }
        finally { if (up != null) CloseUpstream(up); }
    }

    static void RejectHttp(NetworkStream s,int code,string reason){
        WriteSimple(s,"HTTP/1.1 "+code+" "+reason+"\r\nConnection: close\r\nContent-Length: 0\r\n\r\n");
    }
    void CopyBody(NetworkStream src,NetworkStream dst,long remaining,byte[] buf){
        while(remaining>0){
            int n=src.Read(buf,0,(int)Math.Min(remaining,buf.Length));
            if(n<=0)throw new EndOfStreamException();
            dst.Write(buf,0,n);remaining-=n;Interlocked.Add(ref Sent,n);
        }
    }
    void UploadBody(NetworkStream src,NetworkStream dst,long length,bool chunked){
        byte[] buf=new byte[32768];
        if(!chunked){CopyBody(src,dst,length,buf);return;}
        for(;;){
            string line=ReadLine(src);long count;
            if(line==null||!long.TryParse(line.Split(';')[0],System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture,out count)||count<0)throw new InvalidDataException();
            if(count==0){
                do{line=ReadLine(src);if(line==null)throw new EndOfStreamException();}while(line.Length>0);
                WriteSimple(dst,"0\r\n\r\n");return;
            }
            WriteSimple(dst,count.ToString("x")+"\r\n");
            CopyBody(src,dst,count,buf);
            if(src.ReadByte()!=13||src.ReadByte()!=10)throw new InvalidDataException();
            WriteSimple(dst,"\r\n");
        }
    }
    void DoHttp(TcpClient client, NetworkStream cs, string method, string target,Target destination)
    {
        long length=-1;
        bool chunked=false,expect=false;
        string host=null;
        var headers = new List<string>();
        string line;
        while ((line = ReadLine(cs)) != null && line.Length > 0)
        {
            string lower = line.ToLowerInvariant();
            int split=line.IndexOf(':');
            if(split<=0||line.Substring(0,split).Trim().Length!=split){RejectHttp(cs,400,"Bad Request");return;}
            var value=line.Substring(split+1).Trim();
            if(lower.StartsWith("host:"))host=value;
            if(lower.StartsWith("content-length:")){
                if(length>=0||chunked||!long.TryParse(value,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out length)){
                    RejectHttp(cs,400,"Bad Request");return;
                }
            }
            if(lower.StartsWith("transfer-encoding:")){
                if(length>=0||chunked||!value.Equals("chunked",StringComparison.OrdinalIgnoreCase)){RejectHttp(cs,400,"Bad Request");return;}
                chunked=true;
            }
            if(lower.StartsWith("trailer:"))continue;
            if(lower.StartsWith("expect:")){
                if(!value.Equals("100-continue",StringComparison.OrdinalIgnoreCase)){RejectHttp(cs,417,"Expectation Failed");return;}
                expect=true;continue;
            }
            if (lower.StartsWith("proxy-connection:") || lower.StartsWith("proxy-authorization:")) continue;
            if (lower.StartsWith("connection:")) continue;
            headers.Add(line);
        }
        if(line==null)return;
        if(target.StartsWith("/")){
            if(string.IsNullOrWhiteSpace(host)){RejectHttp(cs,400,"Bad Request");return;}
            target="http://"+host+target;
        }

        if (destination.Socks5)
        {
            Uri u;
            if (!Uri.TryCreate(target, UriKind.Absolute, out u) || string.IsNullOrEmpty(u.Host))
            {
                RejectHttp(cs, 400, "Bad Request");
                return;
            }
            TcpClient sup = ConnectUpstream(destination);
            if (sup == null)
            {
                Record("connect_failed");
                ErrLog("连不上服务器 " + destination.Host + ":" + destination.Port + " —— 检查地址、端口，以及本机网络");
                WriteSimple(cs, "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\n\r\n");
                return;
            }
            try
            {
                NetworkStream sus = sup.GetStream();
                if (!Socks5Handshake(sus, destination, u.Host, u.Port))
                {
                    WriteSimple(cs, "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\n\r\n");
                    return;
                }
                var sb = new StringBuilder();
                sb.Append(method).Append(' ').Append(u.PathAndQuery).Append(" HTTP/1.1\r\n");
                foreach (string h in headers) sb.Append(h).Append("\r\n");
                sb.Append("Connection: close\r\n\r\n");
                byte[] req = Encoding.ASCII.GetBytes(sb.ToString());
                sus.Write(req, 0, req.Length); Interlocked.Add(ref Sent, req.Length);
                sus.Flush();
                if (length > 0 || chunked)
                {
                    if (expect) WriteSimple(cs, "HTTP/1.1 100 Continue\r\n\r\n");
                    UploadBody(cs, sus, length, chunked);
                }
                Pipe(sus, cs, destination);
            }
            catch { }
            finally { CloseUpstream(sup); }
            return;
        }

        var authHeader=destination.Auth;TcpClient up = ConnectUpstream(destination);
        if (up == null)
        {
            Record("connect_failed");
            ErrLog("连不上服务器 " + destination.Host + ":" + destination.Port + " —— 检查地址、端口，以及本机网络");
            WriteSimple(cs, "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\n\r\n");
            return;
        }

        try
        {
            NetworkStream us = up.GetStream();
            var sb = new StringBuilder();
            sb.Append(method).Append(' ').Append(target).Append(" HTTP/1.1\r\n");
            foreach (string h in headers) sb.Append(h).Append("\r\n");
            sb.Append("Connection: close\r\n");
            if (authHeader != null) sb.Append("Proxy-Authorization: ").Append(authHeader).Append("\r\n");
            sb.Append("\r\n");
            byte[] req = Encoding.ASCII.GetBytes(sb.ToString());
            us.Write(req, 0, req.Length);Interlocked.Add(ref Sent,req.Length);
            us.Flush();

            if(length>0||chunked){
                if(expect)WriteSimple(cs,"HTTP/1.1 100 Continue\r\n\r\n");
                UploadBody(cs,us,length,chunked);
            }
            Pipe(us,cs,destination);
        }
        catch { }
        finally { CloseUpstream(up); }
    }

    TcpClient ConnectUpstream(Target destination)
    {
        TcpClient up=null;
        try
        {
            IPAddress addr;
            var host=destination.Host.Trim('[',']');
            up=IPAddress.TryParse(host,out addr)?new TcpClient(addr.AddressFamily):new TcpClient();
            lock(upstreams){if(!running){up.Close();return null;}upstreams.Add(up);}
            var ar=up.BeginConnect(host,destination.Port,null,null);
            using (var wh = ar.AsyncWaitHandle)
            {
                if (!wh.WaitOne(ConnectTimeoutMs))
                {
                    CloseUpstream(up);
                    return null;
                }
            }
            up.EndConnect(ar);
            up.NoDelay = true;
            up.ReceiveBufferSize = 1048576;
            up.SendBufferSize = 262144;
            up.ReceiveTimeout = 0;       // 同上：流式响应不能有读超时
            up.SendTimeout = 30000;
            return up;
        }
        catch { if(up!=null)CloseUpstream(up);return null; }
    }

    // 单向转发 source → dest
    void Pipe(NetworkStream src,NetworkStream dst,Target route,TcpClient upload=null)
    {
        byte[] buf = new byte[65536];
        try
        {
            while (running)
            {
                int n = src.Read(buf, 0, buf.Length);
                if (n <= 0) break;
                dst.Write(buf, 0, n);
                if(upload!=null)Interlocked.Add(ref Sent,n);else{MarkReply(route);Interlocked.Add(ref Received,n);}
                dst.Flush();
            }
        }
        catch { }
        try { if(upload!=null)upload.Client.Shutdown(SocketShutdown.Send);else dst.Close(); } catch { }
    }

    void PipeBoth(NetworkStream a,NetworkStream b,Target destination,TcpClient up)
    {
        var t = new Thread(delegate () { Pipe(a,b,destination,up); }, 262144);
        t.IsBackground = true;
        t.Start();
        Pipe(b,a,destination);
        try { t.Join(500); } catch { }
    }

    static void WriteSimple(NetworkStream ns, string text)
    {
        try
        {
            byte[] b = Encoding.ASCII.GetBytes(text);
            ns.Write(b, 0, b.Length);
            ns.Flush();
        }
        catch { }
    }

    string ReadLine(NetworkStream ns)
    {
        var sb = new StringBuilder();
        byte[] one = new byte[1];
        try
        {
            while (true)
            {
                int n = ns.Read(one, 0, 1);
                if (n <= 0) return sb.Length > 0 ? sb.ToString() : null;
                if (one[0] == 10)
                {
                    string s = sb.ToString();
                    if (s.EndsWith("\r")) s = s.Substring(0, s.Length - 1);
                    return s;
                }
                if (one[0] != 13) sb.Append((char)one[0]);
                if (sb.Length > 32768) return null;
            }
        }
        catch { return null; }
    }

    void DrainHeaders(NetworkStream ns)
    {
        string line;
        while ((line = ReadLine(ns)) != null) { if (line.Length == 0) break; }
    }

    string LocalIp()
    {
        try
        {
            foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                foreach (var a in ni.GetIPProperties().UnicastAddresses)
                {
                    if (a.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        string ip = a.Address.ToString();
                        if (ip.StartsWith("192.168.") || ip.StartsWith("10.")) return ip;
                    }
                }
            }
        }
        catch { }
        return "127.0.0.1";
    }

    string BuildPac(string proxy)
    {
        var sb = new StringBuilder();
        sb.Append("function FindProxyForURL(url, host) {\n");
        sb.Append("  host = host.toLowerCase();\n");
        sb.Append("  var list = [");
        for (int i = 0; i < PacDomains.Length; i++)
        {
            if (i > 0) sb.Append(",");
            sb.Append("'").Append(PacDomains[i]).Append("'");
        }
        sb.Append("];\n");
        sb.Append("  for (var i = 0; i < list.length; i++) {\n");
        sb.Append("    if (host === list[i] || host.indexOf('.' + list[i], host.length - list[i].length - 1) >= 0) return '").Append(proxy).Append("';\n");
        sb.Append("  }\n");
        sb.Append("  return 'DIRECT';\n");
        sb.Append("}\n");
        return sb.ToString();
    }
}
