using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Diagnostics;

namespace QiKey {
    internal sealed class ShortcutDialog:Frame {
        internal static readonly string[] Names={"显示 / 隐藏","输入账号","输入密码","一起输入","复制动态验证码"};
        internal static bool Suitable(Keys code) {
            if(code==Keys.None)return true;
            var k=code&Keys.KeyCode;
            var mod=code&Keys.Modifiers;
            return (mod==(Keys.Control|Keys.Alt) || mod==(Keys.Control|Keys.Shift) ||
                mod==(Keys.Alt|Keys.Shift) || mod==(Keys.Control|Keys.Alt|Keys.Shift)) &&
                ((k>=Keys.A && k<=Keys.Z)||(k>=Keys.D0 && k<=Keys.D9)||(k>=Keys.F1 && k<=Keys.F11));
        }
        static string Format(Keys code) {
            return code==Keys.None?"":new KeysConverter().ConvertToString(code);
        }
        internal ShortcutDialog(Keys[] current,Func<Keys[],string> apply) {
            Header("快捷键",466,414);
            var values=(Keys[])current.Clone();
            Say("点击框后按两种修饰键及字母、数字或 F1–F11。",20,51,435,24);
            var feedback=Say("可用 Ctrl、Alt、Shift。留空即不启用。",20,310,431,37);
            for(int i=0;i<Names.Length;i++) {
                int index=i;
                Say(Names[i],20,87+44*i,119,36);
                var b=new TextBox{ReadOnly=true,Text=Format(values[i]),ShortcutsEnabled=false};
                InputBox(b,141,87+i*44,227,35,"未绑定");
                b.KeyDown+=delegate(object sender,KeyEventArgs e) {
                    e.SuppressKeyPress=true;e.Handled=true;
                    if(e.KeyCode==Keys.ControlKey||e.KeyCode==Keys.Menu||e.KeyCode==Keys.ShiftKey)return;
                    if(e.KeyCode==Keys.Back||e.KeyCode==Keys.Delete){values[index]=Keys.None;b.Clear();return;}
                    if(!Suitable(e.KeyData)){feedback.Text="不合适的组合，请按两种修饰键加一个字母或数字。";return;}
                    if(values.Where((x,k)=>k!=index).Contains(e.KeyData)){feedback.Text="该组合已分配给其他动作。";return;}
                    values[index]=e.KeyData;b.Text=Format(e.KeyData);feedback.Text="点保存后生效。";
                };
                Cmd("清除",377,87+i*44,68,35,delegate {values[index]=Keys.None;b.Clear();});
            }
            Cmd("取消",239,355,91,38,Close);
            Cmd("保存",339,355,107,38,delegate{
                string error=apply(values);
                if(error==null)DialogResult=DialogResult.OK;
                else feedback.Text=error;
            },true);
        }
    }
    internal sealed partial class FloatWindow {
        [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr w,int id,uint mod,uint vk);
        [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr w,int id);
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int vk);
        const int HotId=0x57A0;
        static string Config {get{return Path.Combine(Path.GetDirectoryName(Settings.FileName),"keys.dpapi");}}
        Keys[] shortcuts=new Keys[5];
        readonly bool[] registered=new bool[5];
        readonly Timer release=new Timer{Interval=30};
        void ReleaseKeys() {
            release.Stop();
            for(int i=0;i<5;i++)if(registered[i]){
                UnregisterHotKey(Handle,HotId+i);registered[i]=false;
            }
        }
        int Register(Keys[] map) {
            int error=-1;
            for(int i=0;i<5;i++){
                var k=map[i];if(k==Keys.None)continue;
                uint mod=0x4000;
                if((k&Keys.Control)!=0)mod|=2;
                if((k&Keys.Alt)!=0)mod|=1;
                if((k&Keys.Shift)!=0)mod|=4;
                registered[i]=ShortcutDialog.Suitable(k) && RegisterHotKey(Handle,HotId+i,mod,(uint)(k&Keys.KeyCode));
                if(!registered[i])error=i;
            }
            return error;
        }
        void LoadKeys(){
            release.Tick+=Released;
            try {
                if(!File.Exists(Config))return;
                var bytes=ProtectedData.Unprotect(File.ReadAllBytes(Config),null,DataProtectionScope.CurrentUser);
                if(bytes.Length!=20)throw new InvalidDataException();
                var map=Enumerable.Range(0,5).Select(i=>(Keys)BitConverter.ToInt32(bytes,i*4)).ToArray();
                if(!map.All(ShortcutDialog.Suitable))throw new InvalidDataException();
                shortcuts=map;
                int error=Register(map);
                if(error>=0)Info(ShortcutDialog.Names[error]+"快捷键被占用，请重新设置。",true);
            } catch {Info("快捷键配置不可读，可重新设置。",true);}
        }
        string ApplyKeys(Keys[] map) {
            if(!map.All(ShortcutDialog.Suitable))return "快捷键组合不可用。";
            if(map.Where(x=>x!=Keys.None).GroupBy(x=>x).Any(x=>x.Count()>1))return "快捷键不能重复。";
            ReleaseKeys();int error=Register(map);
            if(error>=0) {ReleaseKeys();Register(shortcuts);return ShortcutDialog.Names[error]+"的组合已被占用，请更换。";}
            try {
                if(map.All(x=>x==Keys.None)){if(File.Exists(Config))File.Delete(Config);}
                else {
                    Directory.CreateDirectory(Path.GetDirectoryName(Config));
                    var data=map.SelectMany(x=>BitConverter.GetBytes((int)x)).ToArray();
                    File.WriteAllBytes(Config,ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser));
                }
                shortcuts=(Keys[])map.Clone();return null;
            }catch {ReleaseKeys();Register(shortcuts);return "无法保存快捷键设置。";}
        }
        void ConfigureShortcuts(){
            menu.Hide();
            using(var dialog=new ShortcutDialog(shortcuts,ApplyKeys))
                if(dialog.ShowDialog(this)==DialogResult.OK)Info("快捷键设置已保存。");
        }
        int pending;
        Entry previous;
        TypeOnce previousTarget;
        readonly Stopwatch elapsed=new Stopwatch();
        void Shortcut(int messageId){
            int i=messageId-HotId;
            if(!Enabled || i<0 || i>=5 || !registered[i] || release.Enabled)return;
            if(i==0) {
                if(Visible && WindowState!=FormWindowState.Minimized)WindowState=FormWindowState.Minimized;
                else {Show();WindowState=FormWindowState.Normal;BringToFront();}
                return;
            }
            if(choice==null || !Visible || WindowState==FormWindowState.Minimized || menu.Visible)return;
            try {
                previousTarget=i==4?null:new TypeOnce();
                previous=choice;pending=i;
                elapsed.Restart();release.Start();
            }catch(RuleException ex){Info(ex.Message,true);}
        }
        void Released(object sender,EventArgs args){
            if(!Enabled || !Visible || previous!=choice || WindowState==FormWindowState.Minimized ||
                elapsed.ElapsedMilliseconds>1200 || menu.Visible){release.Stop();return;}
            foreach(int k in new[]{16,17,18,91,92,(int)(shortcuts[pending]&Keys.KeyCode)})
                if(GetAsyncKeyState(k)<0)return;
            release.Stop();
            if(pending==4){CopyCode();return;}
            destination=previousTarget;EnterChoice(pending==3?0:pending);
        }
    }
}
