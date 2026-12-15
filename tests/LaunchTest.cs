using System;
using System.Net.Sockets;
using System.Net;
using System.IO;
using System.Text;
using System.Threading;
using System.Diagnostics;
public partial class ManagerForm{
 ManagerForm(int unused){baseDir=AppDomain.CurrentDomain.BaseDirectory;}
 static void AssertRun(bool good,string label){if(!good)throw new Exception(label);Console.WriteLine("PASS "+label);}
 static int ChildTrial(){
  var uri=new Uri(Environment.GetEnvironmentVariable("HTTPS_PROXY"));
  if(uri.Host!="127.0.0.1"||Environment.GetEnvironmentVariable("HTTP_PROXY")!=Environment.GetEnvironmentVariable("ALL_PROXY")||Environment.GetEnvironmentVariable("HTTP_PROXY")!=uri.OriginalString)return 3;
  using(var tcp=new TcpClient(uri.Host,uri.Port)){
   tcp.ReceiveTimeout=5000;
   var stream=tcp.GetStream();
   var meta=Environment.GetEnvironmentVariable("LANG")+"/"+Environment.GetEnvironmentVariable("TZ")+"/"+Environment.GetEnvironmentVariable("ORBIT_ROUTE");
   var data=Encoding.ASCII.GetBytes("GET http://orbit.test/ HTTP/1.1\r\nHost: orbit.test\r\nX-Test: "+meta+"\r\n\r\n");
   stream.Write(data,0,data.Length);
   return new StreamReader(stream).ReadToEnd().EndsWith("OK")?0:4;
  }
 }
 static string AcceptTest(TcpListener server){
  var r=server.BeginAcceptTcpClient(null,null);if(!r.AsyncWaitHandle.WaitOne(7000))throw new Exception("local child timeout");
  using(var tcp=server.EndAcceptTcpClient(r)){
   tcp.ReceiveTimeout=5000;
   var stream=tcp.GetStream();var reader=new StreamReader(stream);string row,meta="";
   while(!string.IsNullOrEmpty(row=reader.ReadLine()))if(row.StartsWith("X-Test: "))meta=row.Substring(8);
   var bytes=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nOK");
   stream.Write(bytes,0,bytes.Length);return meta;
  }
 }
 [STAThread]public static int Trial(){
 var exe=Process.GetCurrentProcess().MainModule.FileName;
 if(Path.GetFileName(exe).StartsWith("TestChild"))return ChildTrial();
 var a=new TcpListener(IPAddress.Loopback,0);var b=new TcpListener(IPAddress.Loopback,0);
 a.Start();b.Start();
 using(var m=new ManagerForm(0)){
 var main=new AppItem{Path=Path.Combine(m.baseDir,"TestChildMain.exe"),Chromium=false};
 var fixedItem=new AppItem{Path=Path.Combine(m.baseDir,"TestChildFixed.exe"),Chromium=false};
 m.core=new ProxyCore{ListenAddress="127.0.0.1",ListenPort=0,UpHost="127.0.0.1",UpPort=((IPEndPoint)a.LocalEndpoint).Port};
 Session s=null;
 try{
 if(!m.core.Start())throw new Exception("listen");
 m.handOff=true;
 m.rules[main.Path]=new AppRule{Area=6,Zone=1};
 m.rules[fixedItem.Path]=new AppRule{Area=1,Zone=6,Route="test-only"};
 m.routes["test-only"]=new[]{"127.0.0.1",((IPEndPoint)b.LocalEndpoint).Port.ToString(),"","","8899"};
 s=m.CreateLine(fixedItem,m.Rule(fixedItem));
 AssertRun(m.StartOne(main,null)&&m.StartOne(fixedItem,s),"production StartOne tracks two helper apps");
 var first=AcceptTest(a);var second=AcceptTest(b);
 AssertRun(first=="ja_JP.UTF-8/America/New_York/"+m.WebKey(main),"main helper route, language, timezone, link token");
 AssertRun(second=="en_US.UTF-8/Asia/Tokyo/"+s.Token,"fixed helper route, language, timezone, link token");
 AssertRun(m.ports[main.Path].ListenPort!=s.Channel.ListenPort,"different application ports");
 for(int i=0;i<40&&(m.launched.Active||s.Group.Active);i++){Thread.Sleep(50);m.launched.Prune();s.Group.Prune();}
 AssertRun(m.ports[main.Path].LastReply!=DateTime.MinValue&&s.Channel.LastReply!=DateTime.MinValue,"both response paths observed");
 AssertRun(!m.launched.Active&&!s.Group.Active,"helpers exited normally");
 return 0;
 }finally{
 a.Stop();b.Stop();if(s!=null)m.Release(s);m.core.Stop();foreach(var ch in m.ports.Values)ch.Stop();m.launched.Dispose();
 }
 }
 }
}
public class LaunchEntry{[STAThread]public static int Main(){return ManagerForm.Trial();}}
