using System;
using Microsoft.Win32;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Drawing;
public partial class ManagerForm {
    static readonly string[] tzNames={"","America/New_York","America/Chicago","America/Denver","America/Los_Angeles","Europe/London","Asia/Tokyo","Asia/Singapore","Europe/Berlin","Asia/Shanghai"};
    static readonly string linkFile=Path.Combine(homeDir,"web-session.txt");
    void PrepareEnvironment(ProcessStartInfo psi){
        if(city>0){
            psi.EnvironmentVariables["TZ"]=tzNames[city];
            psi.EnvironmentVariables["LANG"]=locales[city].Replace('-','_')+".UTF-8";
        }
    }
    void RegisterChoice(Form owner){
        if(preview)return;
        if(OrbitNotice.Show(owner,"将星轨添加到当前用户的可选浏览器列表，随后打开 Windows 默认应用设置。\\n\\n如你手动将 HTTPS 交给星轨，所有调用默认浏览器的 HTTPS 链接都会先询问打开方式，包括桌面软件。可随时在系统设置改回原浏览器。\\n\\n只注册选项，不自动更改默认值。继续吗？".Replace("\\n","\n"),"外部链接选择器",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
        try{
            string id="Orbit.Local.Web",cap=@"Software\OrbitLocal\Capabilities",exe=Application.ExecutablePath;
            using(var k=Registry.CurrentUser.CreateSubKey(@"Software\Classes\"+id)){
                k.SetValue("","星轨 · 链接选择器");k.SetValue("URL Protocol","");
                using(var cmd=k.CreateSubKey(@"shell\open\command"))cmd.SetValue("","\""+exe+"\" --choose \"%1\"");
                using(var icon=k.CreateSubKey("DefaultIcon"))icon.SetValue("",exe+",0");
            }
            using(var k=Registry.CurrentUser.CreateSubKey(cap)){
                k.SetValue("ApplicationName","星轨 · 链接选择器");k.SetValue("ApplicationDescription","选择星轨当前线路或普通浏览器打开网页");k.SetValue("ApplicationIcon",exe+",0");
                using(var urls=k.CreateSubKey("URLAssociations"))urls.SetValue("https",id);
            }
            using(var k=Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))k.SetValue("OrbitLocal",cap);
            Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=OrbitLocal"){UseShellExecute=true});
        }catch{OrbitNotice.Show(owner,"无法完成注册或打开设置，请检查 Windows 默认应用设置。");}
    }
    static bool Dispatch(string name,string key,string url){
        if(name==null||name.Length!=41||!name.StartsWith("OrbitWeb-")||key==null||key.Length!=24||!WebAddress(url))return false;
        try{using(var client=new NamedPipeClientStream(".",name,PipeDirection.Out,PipeOptions.None,TokenImpersonationLevel.Identification)){
            client.Connect(1800);var bytes=Encoding.UTF8.GetBytes(key+url);client.Write(bytes,0,bytes.Length);return true;
        }}catch{return false;}
    }
    static bool UserChoice(){
        var args=Environment.GetCommandLineArgs();
        if(args.Length<2||args[1]!="--choose")return false;
        if(args.Length!=3||!WebAddress(args[2])||!args[2].StartsWith("https://",StringComparison.OrdinalIgnoreCase))return true;
        string url=new Uri(args[2]).AbsoluteUri;
        Application.EnableVisualStyles();
        using(var f=DialogBox("星轨  ·  打开链接",480,248)){
            f.StartPosition=FormStartPosition.CenterScreen;f.TopMost=true;
            Note(f,"选择打开方式",24,15,430,45,20);
            Note(f,new Uri(url).IdnHost,24,60,430,30,15);
            Note(f,"只显示目标域名。请核对当前线路和登录来源。",24,91,430,28,13);
            ActionButton(f,"使用星轨 · 选择线路",21,127,438,delegate{
                try{
                    string name=File.ReadAllText(linkFile);
                    if(Dispatch(name,"USER-CHOICE-000000000000",url)){f.Close();return;}
                }catch{}
                OrbitNotice.Show(f,"请先打开星轨 2.0，并等待线路验证通过。");
            });
            foreach(string b in new[]{"Chrome","Edge"}){
                var path=Locate(b);
                ActionButton(f,"普通 "+b,b=="Chrome"?21:244,181,215,delegate{
                    try{Process.Start(new ProcessStartInfo(path,"\""+url+"\""){UseShellExecute=false});f.Close();}catch{OrbitNotice.Show(f,"无法启动所选浏览器。");}
                }).Enabled=path!=null;
            }
            f.ShowDialog();
        }return true;
    }
}
