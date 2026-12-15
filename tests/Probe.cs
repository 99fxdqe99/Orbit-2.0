using System;
using System.Reflection;
using System.Diagnostics;
using System.IO;
public class Probe{
 public static void Main(string[] args){
 int port=int.Parse(args[0]);
 var parent=new ProxyCore{ListenAddress="127.0.0.1",ListenPort=0,UpHost="127.0.0.1",UpPort=port};
 parent.Apply(new ProxyCore.Target("127.0.0.1",port,"",""));var p=new ProxyCore{ListenAddress="127.0.0.1",ListenPort=0,ParentRoute=parent};
 if(!p.Start())throw new Exception("listen");
 Console.WriteLine(p.ListenPort);
 string cmd;
 while((cmd=Console.ReadLine())!=null){
 if(cmd.StartsWith("testproxy ")){parent.Apply(new ProxyCore.Target("socks5://127.0.0.1",int.Parse(cmd.Substring(10)),"example","dummy-test"));Console.WriteLine("ready");}
 else if(cmd=="reply")Console.WriteLine(p.LastReply==DateTime.MinValue?"empty":"data");
 else if(cmd.StartsWith("v6 ")){parent.Apply(new ProxyCore.Target("[::1]",int.Parse(cmd.Substring(3)),"",""));Console.WriteLine("v6");}
 else if(cmd=="node"){
 var cfg=new ProcessStartInfo("node.exe","-e \"console.log(Intl.DateTimeFormat().resolvedOptions().timeZone)\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
 int i=int.Parse(args[2]);
 typeof(ManagerForm).GetMethod("SetArea",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{cfg,i,i});
 using(var proc=Process.Start(cfg)){Console.WriteLine(proc.StandardOutput.ReadLine());proc.WaitForExit();}
 }
 else if(cmd.StartsWith("app ")){
 var psi=new ProcessStartInfo(args[1],cmd.Substring(4)){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
 int area=int.Parse(args[2]);
 typeof(ManagerForm).GetMethod("SetArea",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{psi,area,area});
 using(var child=Process.Start(psi)){child.ErrorDataReceived+=delegate(object sender,DataReceivedEventArgs ev){if(ev.Data!=null&&area==1)Console.Error.WriteLine(ev.Data);};child.BeginErrorReadLine();var output=child.StandardOutput.ReadToEnd();child.WaitForExit();Console.Error.WriteLine(area+" exit="+child.ExitCode);if(!output.Contains("ORBIT_TEST"))File.WriteAllText("failure"+area+".html",output);Console.WriteLine(output.Contains("ORBIT_TEST")?"page ok":"page failed");}
 }else if(cmd=="stop"){p.Stop();Console.WriteLine("stopped");}
 else if(cmd=="guard"){
 var type=typeof(ManagerForm).Assembly.GetType("LaunchGroup");
 var group=Activator.CreateInstance(type);
 var pi=new ProcessStartInfo("powershell.exe","-NoProfile -NonInteractive -Command Start-Sleep -Seconds 8"){UseShellExecute=false,CreateNoWindow=true};
 using(var first=Process.Start(pi))using(var other=Process.Start(pi)){
 type.GetMethod("Track").Invoke(group,new object[]{first});
 using(var wait=Process.GetProcessById(first.Id)){
 type.GetMethod("End").Invoke(group,new object[]{0});
 Console.WriteLine(wait.WaitForExit(3000)&&!other.HasExited?"guard ok":"guard fail");}
 other.WaitForExit();Console.WriteLine("guard finished");}
 }else{parent.Apply(new ProxyCore.Target("127.0.0.1",int.Parse(cmd),"",""));Console.WriteLine("changed");}}
 p.Stop();}
}





