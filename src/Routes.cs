using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using System.Drawing;
using System.Web.Script.Serialization;

public partial class ManagerForm {
    Dictionary<string,string[]> routes=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
    string current="默认线路";
    GlassButton pick;
    bool locked;
    string Vault {get{return iniPath+".v3";}}
    string[] Current(){return new[]{cfgHost,cfgPort,cfgUser,cfgPass,cfgListen};}
    string[] ReadSettings(){
        if(!File.Exists(Vault))return File.Exists(iniPath)?File.ReadAllLines(iniPath):new string[0];
        try{
            var json=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Vault),null,DataProtectionScope.CurrentUser));
            var doc=new JavaScriptSerializer().Deserialize<Storage>(json);
            if(doc.profiles==null||doc.config==null||!doc.profiles.ContainsKey(doc.selected))throw new InvalidDataException();
            routes=new Dictionary<string,string[]>(doc.profiles,StringComparer.OrdinalIgnoreCase);current=doc.selected;
            extras=doc.extra??new Extras();if(doc.bindings!=null)rules=new Dictionary<string,AppRule>(doc.bindings,StringComparer.OrdinalIgnoreCase);
            return doc.config.Split('\n');
        }catch{locked=true;OrbitNotice.Show("无法读取本用户的加密配置。为保护旧数据，本次不写入配置。");return new string[0];}
    }
    public class Storage {public Extras extra;public Dictionary<string,AppRule> bindings;public string selected,config;public Dictionary<string,string[]> profiles;}
    void Store(string config){
        if(locked)return;
        routes[current]=Current();
        string data=new JavaScriptSerializer().Serialize(new Storage{extra=extras,config=config,selected=current,profiles=routes,bindings=rules});
        var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(data),null,DataProtectionScope.CurrentUser);
        string tmp=Vault+"."+Guid.NewGuid().ToString("N");
        File.WriteAllBytes(tmp,bytes);
        if(File.Exists(Vault))File.Replace(tmp,Vault,Vault+".bak");else File.Move(tmp,Vault);
    }
    void RouteUI(){
        routes[current]=Current();
        pick=Btn(current+"  ▾","",0,87,365,254,40,delegate{MenuRoutes();},"切换线路或将输入内容另存为新线路");
    }
    void MenuRoutes(){
        if(privacy||locked)return;
        var menu=new ContextMenuStrip{Font=Ui.F(14),BackColor=Color.White,Padding=new Padding(5)};
        foreach(string key in routes.Keys.OrderByDescending(x=>Favorite(x))){
            string name=key;
            var item=new ToolStripMenuItem((Favorite(name)?"★  ":"")+name.Replace("&","&&")){Checked=name==current,Height=32};
            item.Click+=delegate{if(current!=name)SwitchTo(name);};menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Favorite(current)?"取消收藏":"收藏当前线路",null,delegate{ToggleFavorite();});
        menu.Items.Add("加密备份…",null,delegate{Backup();});
        menu.Items.Add("从备份合并线路…",null,delegate{ImportSaved();});
        menu.Items.Add("编辑线路信息",null,delegate{editMode=true;LayoutOrbit();});
        menu.Items.Add("＋  将当前输入另存为新线路",null,delegate{NewRoute();});
        if(routes.Count>1)menu.Items.Add("移除当前线路…",null,delegate{
            if(rules.Values.Any(p=>string.Equals(p.Route,current,StringComparison.OrdinalIgnoreCase))){txt("该线路有应用绑定，请先解除绑定。");return;}
            if(OrbitNotice.Show(this,"移除「"+current+"」并切换到另一条线路？","移除线路",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
            string old=current;
            foreach(string n in routes.Keys.Where(k=>!string.Equals(k,old,StringComparison.OrdinalIgnoreCase)).OrderByDescending(k=>ValidLine(k))){
                SwitchTo(n);if(!string.Equals(current,old,StringComparison.OrdinalIgnoreCase))break;
            }
            if(!string.Equals(current,old,StringComparison.OrdinalIgnoreCase)){
                string dueKey=FindDueKey(old);if(dueKey!=null)extras.Due.Remove(dueKey);
                routes.Remove(old);
                try{string env=Path.Combine(homeDir,"env-"+HashKey(old)+".txt");if(File.Exists(env))File.Delete(env);}catch{}
                try{string star=FavoritePath(old);if(File.Exists(star))File.Delete(star);}catch{}
                SaveConfig();
            }
        });
        menu.Show(pick,0,pick.Height);
    }
    void NewRoute(){
        if(slotHost.Box.Text.Trim()==""||!PortOk(slotPort.Box.Text.Trim())||!PortOk(slotListen.Box.Text.Trim())){txt("请先填好新线路的地址和端口，再另存。");return;}
        using(var dlg=new Form{FormBorderStyle=FormBorderStyle.FixedDialog,Text="另存为新线路",ClientSize=new Size(340,132),StartPosition=FormStartPosition.CenterParent,Font=Ui.F(14),BackColor=Ui.C(0x222322),MaximizeBox=false,MinimizeBox=false}){
            var input=new TextBox{MaxLength=12,Text="线路 "+(routes.Count+1)};input.SetBounds(22,23,296,34);
            var save=new GlassButton{Text="保存并切换",Glyph="swap",Style=1,DialogResult=DialogResult.OK};save.SetBounds(156,70,164,44);
            dlg.Controls.Add(input);dlg.Controls.Add(save);dlg.AcceptButton=save;
            if(dlg.ShowDialog(this)!=DialogResult.OK||privacy)return;
            string name=input.Text.Trim();
            if(name.Length==0||routes.ContainsKey(name)){txt("请使用未重复的线路名称。");return;}
            string previous=current;routes[current]=Current();current=name;
            if(!OnSaveClick()){routes.Remove(name);current=previous;return;}
            pick.Text=name+"  ▾";editMode=core==null;LayoutOrbit();
        }
    }
    void SwitchTo(string name){
        if(privacy||locked||!routes.ContainsKey(name))return;
        var v=(string[])routes[name].Clone();if(v.Length!=5)return;
        if(core!=null&&core.IsRunning){if(v[0]==""||!PortOk(v[1])){txt("线路信息不完整，已保留当前线路。");return;}}
        if(ipSheet.Visible)ShowIP(false);if(sheet.Visible)ShowPlans(false);editMode=false;
        string previous=current;var old=Current();var target=routes[name];routes[current]=old;current=name;pick.Text=name+"  ▾";
        slotHost.Box.Text=cfgHost=v[0];slotPort.Box.Text=cfgPort=v[1];slotUser.Box.Text=cfgUser=v[2];slotPass.Box.Text=cfgPass=v[3];slotListen.Box.Text=cfgListen=v[4];
        if(!SaveConfig()){
            routes[name]=target;current=previous;RestoreLine(old);pick.Text=current+"  ▾";
            slotHost.Box.Text=cfgHost;slotPort.Box.Text=cfgPort;slotUser.Box.Text=cfgUser;slotPass.Box.Text=cfgPass;slotListen.Box.Text=cfgListen;
            ApplyState();return;
        }
        if(cfgHost.Length>0&&PortOk(cfgPort)&&PortOk(cfgListen))StartProxy(true);
        else{ResetChecks();if(core!=null){StopMobile();core.Stop();}core=null;ApplyState();txt("请填写线路信息。");}
    }
}
