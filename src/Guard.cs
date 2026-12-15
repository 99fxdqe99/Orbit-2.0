using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using System.Drawing;

// Keep the actual Process and its handle. Never reopen by name or enumerate unrelated processes.
class LaunchGroup:IDisposable {
    readonly List<Process> children=new List<Process>();
    public bool Active {get{return children.Count>0;}}
    public void Prune(){
        for(int i=children.Count-1;i>=0;i--){
            try{if(!children[i].HasExited)continue;}catch{}
            children[i].Dispose();children.RemoveAt(i);
        }
    }
    public bool Track(Process p){
        if(p==null)return false;
        try{
            Prune();
            if(p.Handle!=IntPtr.Zero&&!p.HasExited){children.Add(p);return true;}
        }catch{}
        p.Dispose();return false;
    }
    static void KillTree(Process process){
        try{
            using(var tk=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"taskkill.exe"),"/PID "+process.Id+" /T /F"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true})){
                if(tk!=null)tk.WaitForExit(2000);
            }
        }catch{}
        if(!process.HasExited)process.Kill();
    }
    public int End(out int failed){
        int count=0;failed=0;Prune();
        for(int i=children.Count-1;i>=0;i--){
            var process=children[i];
            try{if(!process.HasExited){KillTree(process);count++;}}
            catch{failed++;continue;}
            process.Dispose();children.RemoveAt(i);
        }
        return count;
    }
    public void Dispose(){foreach(var process in children)process.Dispose();children.Clear();}
}
public partial class ManagerForm {
    readonly LaunchGroup launched=new LaunchGroup();
    readonly AppItem guard=new AppItem{Name="断线强退",Enabled=true};
    readonly string guardSetting=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LocalRelayUI","stop-on-loss.txt");
    bool gentle;
    long deadline=-1;
    Form countdown;
    Label clockText;
    GlassButton mode;
    void GuardUI(){
        if(!preview)try{var pref=File.ReadAllText(guardSetting).Trim();guard.Enabled=pref!="0";gentle=pref=="gentle";}catch{}
        var control=new ToggleRow(guard,true);
        control.SetBounds(447,415,385,56);Controls.Add(control);
        tip.SetToolTip(control,"强退不会等待保存。严格模式首轮失败即强退，普通模式重试三次后再倒计时。");
        mode=Btn("","",2,586,425,130,37,delegate{
            if(health.Failures>0||System.Linq.Enumerable.Any(fixedApps.Values,x=>x.Health.Failures>0)){txt("请等线路恢复后再切换保护模式。");return;}
            gentle=!gentle;GuardPrefs();
        },"点击切换严格或普通模式。普通模式重试三次后倒计时 10 秒。");
        control.Controls.Add(mode);mode.SetBounds(139,10,130,37);mode.BringToFront();ModeCaption();
        control.Changed+=delegate{CancelDeadline();GuardPrefs();};
    }
    void ModeCaption(){mode.Text=gentle?"普通 · 10 秒":"严格 · 立即";mode.Enabled=guard.Enabled;}
    void GuardPrefs(){
        ModeCaption();txt(!guard.Enabled?"强退已关闭，连接异常时仍会提醒。":gentle?"普通模式：重试三次后倒计时 10 秒，期间可取消。":"严格模式：首轮失败即强退，未保存内容会丢失。");
        if(!preview)try{Directory.CreateDirectory(Path.GetDirectoryName(guardSetting));File.WriteAllText(guardSetting,!guard.Enabled?"0":gentle?"gentle":"1");}catch{txt("无法保存，设置仅本次生效。");}
    }
    void CancelDeadline(){
        deadline=-1;if(countdown!=null){var f=countdown;countdown=null;f.Dispose();}
    }
    string EndManaged(){
        int failed;int closed=launched.End(out failed);
        return "已强退 "+closed+" 个受管进程。"+(failed>0?failed+" 个无法关闭。":"");
    }
    void OnLost(string reason){
        drops++;string message=reason;
        if(guard.Enabled&&launched.Active)message+=gentle?"将重试原线路三次，再倒计时。":EndManaged();
        Log(message);Notify("转发连接异常",message+"正在自动重试。",true);
    }
    void FailureStep(){
        if(health.Failures!=4||!gentle||!guard.Enabled||!launched.Active||deadline>=0)return;
        deadline=uptime.ElapsedMilliseconds+10000;
        health.Next=uptime.ElapsedMilliseconds+2000;
        if(preview)return;
        countdown=DialogBox("星轨 · 断线保护",418,208);countdown.TopMost=true;
        countdown.StartPosition=FormStartPosition.CenterScreen;
        clockText=Note(countdown,"10 秒后关闭受管应用",24,14,374,44,20);
        Note(countdown,"重试三次仍未连通，请立即保存工作。\\n线路恢复后将自动取消强退。".Replace("\\n","\n"),24,60,374,62,14);
        ActionButton(countdown,"本次不强退",20,140,180,delegate{CancelDeadline();txt("已取消本次强退，继续重试原线路。");});
        ActionButton(countdown,"立即强退",213,140,180,delegate{CancelDeadline();if(guard.Enabled&&health.Failures>0)Log(EndManaged());});
        countdown.FormClosed+=delegate{deadline=-1;countdown=null;};countdown.Show();
    }
    void CheckDeadline(){
        if(deadline<0)return;
        if(!guard.Enabled||!launched.Active||!gentle||health.Failures==0){CancelDeadline();return;}
        int seconds=(int)Math.Ceiling((deadline-uptime.ElapsedMilliseconds)/1000.0);
        if(seconds>0){if(countdown!=null)clockText.Text=seconds+" 秒后关闭受管应用";return;}
        if(pending!=null&&uptime.ElapsedMilliseconds<deadline+6500){if(countdown!=null)clockText.Text="正在等待最后一次复检结果…";return;}
        CancelDeadline();var result=EndManaged();Log(result);Notify("断线保护",result,true);
    }
}
