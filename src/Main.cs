using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Threading;
using System.IO;

namespace QiKey {
    internal sealed class EditDialog:Frame {
        readonly TextBox note=new TextBox(),login=new TextBox(),secret=new TextBox();
        internal string Saved;
        internal EditDialog(Vault vault,Entry item,string[] categories,string initial) {
            bool fresh=item==null;
            Header(fresh?"新增":"编辑",354,478);
            int y=55;
            foreach(var field in new[]{note,login,secret}){
                string label=field==note?"备注":field==login?"账号":fresh?"密码":"密码   ·   留空保留原密码";
                Say(label,20,y,310,24);
                InputBox(field,20,y+24,314,36,null);field.ShortcutsEnabled=false;
                field.MaxLength=field==note?200:field==login?512:1024;
                field.ContextMenu=new ContextMenu();
                if(field==secret) {field.UseSystemPasswordChar=true;field.ImeMode=ImeMode.Disable;}
                y+=72;
            }
            // Permit deliberate paste into the editor. Copy/cut are disabled here.
            foreach(var field in new[]{note,login,secret}) field.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.Modifiers==Keys.Control && e.KeyCode==Keys.V) {
                    e.SuppressKeyPress=true;
                    try {((TextBox)sender).Paste();}catch{}
                }
                if(e.Modifiers==Keys.Control && e.KeyCode==Keys.A) ((TextBox)sender).SelectAll();
            };
            if(!fresh){note.Text=item.Title;login.Text=item.Login;}
            Say("分类    ·    可直接输入新名称",20,270,314,24);
            var category=Categories(categories,fresh?initial:item.Category,20,295,314);
            Totp binding=fresh?null:item.Otp;
            var bind=Cmd(binding==null?"＋ 绑定验证器":"管理验证器",20,345,142,38,delegate{});
            Say("可只保存验证器",173,347,160,33);
            bind.Click+=delegate{
                using(var d=new BindDialog(binding)){
                    if(d.ShowDialog(this)!=DialogResult.OK)return;
                    binding=d.Result;bind.Text=binding==null?"＋ 绑定验证器":"管理验证器";
                    if(binding!=null) {
                        if(note.Text=="" && binding.Issuer!="")note.Text=binding.Issuer;
                        if(login.Text=="" && binding.Label!="")login.Text=binding.Label;
                    }
                }
            };
            Cmd("取消",118,414,89,40,Close);
            var save=Cmd("保存",216,414,118,40,delegate{},true);
            save.Click+=delegate {
                try {
                    Saved=vault.Save(fresh?null:item.Id,note.Text,login.Text,secret.Text,category.Text,binding);
                    DialogResult=DialogResult.OK;
                } catch(ArgumentException ex){MessageBox.Show(this,ex.Message,"请检查");}
                catch {MessageBox.Show(this,"未保存，请检查本机加密库和文件权限。","栖钥");}
            };
            Shown+=delegate {Activate();note.Focus();};
            FormClosed+=delegate {secret.Clear();};
        }
    }

    internal sealed partial class FloatWindow:Frame {
        readonly Vault vault=new Vault(Settings.FileName);
        readonly Panel rows=new Panel{AutoScroll=true,BackColor=Color.White};
        readonly Panel menu=new Panel{BackColor=Color.FromArgb(204,224,217),Visible=false};
        readonly Label tip=new Label{ForeColor=Palette.Dim,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
        readonly Tap go,one,two,more,add,ai,otpCopy;
        readonly Label otpValue;
        readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer{Interval=500};
        readonly int height;
        Tap copyAccount,copyPassword;
        bool CanLogin {get{return choice!=null && !String.IsNullOrEmpty(choice.Login);}}
        bool CanSecret {get{return choice!=null && !String.IsNullOrEmpty(choice.Encrypted);}}
        readonly TextBox search=new TextBox{MaxLength=200};
        readonly ComboBox folders;
        bool loading;
        string[] names=new string[0];
        string CurrentCategory { get {return folders.SelectedIndex>1?folders.Text:"";} }
        readonly System.Windows.Forms.Timer clear=new System.Windows.Forms.Timer{Interval=15000};

        readonly Font titleFont=Palette.Font(11,true),smallFont=Palette.Font(9);
        readonly List<Panel> panels=new List<Panel>();
        List<Entry> items;
        Entry choice;
        TypeOnce destination;
        const string Guide="先点目标框。一起输入顺序为账号 → Tab → 密码";

        protected override bool ShowWithoutActivation {get {return true;}}
        protected override CreateParams CreateParams {
            get { var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x40000;return cp; }
        }
        protected override void WndProc(ref Message m) {
            if(m.Msg==0x0312){Shortcut((int)m.WParam);return;}
            if(m.Msg==0x21){
                if((search.Parent!=null && search.Parent.RectangleToScreen(search.Parent.ClientRectangle).Contains(Cursor.Position)) ||
                   (folders!=null && folders.Parent.RectangleToScreen(folders.Parent.ClientRectangle).Contains(Cursor.Position))){
                    m.Result=(IntPtr)1;return;
                }
                m.Result=(IntPtr)3;return;
            } // MA_NOACTIVATE
            base.WndProc(ref m);
        }
        internal FloatWindow() {
            int h=Math.Max(356,Math.Min(465,(int)(Screen.PrimaryScreen.WorkingArea.Height/scale)-40));
            height=h; Header("栖钥简版",382,h,true);
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition=FormStartPosition.Manual;
            var screen=Screen.PrimaryScreen.WorkingArea;
            Location=new Point(screen.Right-Width-S(20),Math.Max(screen.Top,screen.Top+(screen.Height-Height)/2));
            ai=Cmd("AI 整理",144,13,76,31,Organize);
            ai.Idle=ai.BackColor=Color.FromArgb(232,236,250);ai.ForeColor=Color.FromArgb(70,83,139);
            add=Cmd("＋ 新增",227,13,75,31,()=>Edit(null));
            folders=Categories(names,"",16,59,126,true);
            InputBox(search,150,59,216,36,"搜索备注或账号");
            search.Width-=S(21);
            var reset=Cmd("×",336,64,24,25,()=>search.Clear());
            reset.Idle=reset.BackColor=Color.White; reset.ForeColor=Palette.Dim;reset.BringToFront();
            search.MouseDown+=delegate{Activate();search.Focus();};
            search.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Escape)search.Clear();};
            search.TextChanged+=delegate {if(!loading)Filter(choice==null?null:choice.Id);};
            folders.SelectedIndexChanged+=delegate {if(!loading)Filter(choice==null?null:choice.Id);};
            Place(rows,16,108,350,h-209);Palette.Round(rows,S(9));
            otpValue=Say("",17,h-148,222,41,true);otpValue.ForeColor=Palette.Teal;
            otpCopy=Cmd("复制验证码",248,h-145,118,35,CopyCode);
            clock.Tick+=delegate{RefreshCode();};
            tip.Font=Palette.Font(8.6f);Place(tip,17,h-99,294,37);
            more=Cmd("更多",317,h-96,49,30,()=>{menu.Visible=!menu.Visible;menu.BringToFront();});
            more.Idle=more.BackColor=Palette.Paper;more.Font=smallFont;
            go=Cmd("一起输入",16,h-59,134,43,()=>EnterChoice(0),true);
            one=Cmd("输入账号",158,h-59,100,43,()=>EnterChoice(1));
            two=Cmd("输入密码",266,h-59,100,43,()=>EnterChoice(2));
            go.Font=Palette.Font(11,true);
            one.MouseDown+=TakeTarget;two.MouseDown+=TakeTarget;
            Place(menu,225,h-96-182,141,182);
            string[] labels={"快捷键","复制账号","复制密码","编辑","删除"};
            Action[] actions={ ConfigureShortcuts,()=>Copy(false),()=>Copy(true),()=>Edit(choice),Delete };
            for(int i=0;i<labels.Length;i++) {
                int index=i;
                var action=new Tap(labels[i],false,()=>{menu.Hide();actions[index]();});
                action.SetBounds(S(1),S(1+i*36),S(139),S(36));
                action.Idle=action.BackColor=Color.White;
                if(i==4)action.ForeColor=Color.Firebrick; if(i==1)copyAccount=action;if(i==2)copyPassword=action;

                menu.Controls.Add(action);
            }
            go.MouseDown+=TakeTarget;
            Click+=delegate {menu.Hide();};
            Deactivate+=delegate {menu.Hide();};
            clear.Tick+=delegate {
                if(Clip.Clear(Handle)){clear.Stop();clear.Interval=15000;Info(Guide);}
                else {clear.Interval=700;Info("剪贴板占用，正在重试清理。");}
            };
            FormClosing+=delegate {clock.Stop();clear.Stop();Clip.Clear(Handle);ReleaseKeys();};
            Shown+=delegate{LoadKeys();};
            Reload(null);
        }
        void Info(string text,bool error=false) {tip.Text=text;tip.ForeColor=error?Color.Firebrick:Palette.Dim;}
        void SelectItem(Entry e) {
            menu.Hide();choice=e;ApplyChoice();
            foreach(var p in panels) {
                bool selected=p.Tag==choice;
                p.BackColor=selected?Palette.Mint:Color.White;
                p.Controls[0].BackColor=selected?Palette.Teal:Palette.Paper;
                p.Controls[0].ForeColor=selected?Color.White:Palette.Dim;
                p.Controls[3].Text=selected?"✓":"";
            }
            Info(Guide);
        }
        void Reload(string id) {
            loading=true;
            try {
                items=vault.List();
                names=items.Select(x=>x.Category).Where(x=>!String.IsNullOrWhiteSpace(x)).Distinct().OrderBy(x=>x).ToArray();
                folders.Items.Clear();folders.Items.Add("全部分类");folders.Items.Add("未分类");folders.Items.AddRange(names);
                folders.SelectedIndex=0;search.Clear();add.Enabled=ai.Enabled=true;
            } catch {
                items=new List<Entry>();add.Enabled=ai.Enabled=false;
            }finally{loading=false;}
            Filter(id);
        }
        void Filter(string id){
            menu.Hide();choice=null;destination=null;rows.SuspendLayout();
            while(rows.Controls.Count!=0)rows.Controls[0].Dispose();
            panels.Clear();rows.AutoScrollPosition=Point.Empty;
            try {
                string q=search.Text.Trim();
                var visible=items.Where(x=>(folders.SelectedIndex<=0 || (x.Category??"")==CurrentCategory) &&
                    ((x.Title??"").IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0 || x.Login.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
                if(visible.Count==0){
                    string empty=items.Count>0?"没有匹配的账号":add.Enabled?"点「新增」保存账号，或用 AI 整理一段文字":"无法读取加密库，原文件未改动";
                    rows.Controls.Add(new Label{Text=empty,TextAlign=ContentAlignment.MiddleCenter,ForeColor=Palette.Dim,Dock=DockStyle.Fill});
                    Info(items.Count>0?"试试其他关键词，或切换分类。":"数据使用当前 Windows 用户加密。");return;
                }
                int y=0;
                var pick=visible.FirstOrDefault(x=>x.Id==id)??visible[0];
                int width=rows.Width-(S(64)*visible.Count>S(height-209-(pick.Otp!=null?50:0))?SystemInformation.VerticalScrollBarWidth:0);
                foreach(var item in visible) {
                    var panel=new Panel{Tag=item};panel.SetBounds(0,y,width,S(64));
                    string name=String.IsNullOrEmpty(item.Title)?"未填写备注":item.Title;
                    var avatar=new Badge{Text=System.Globalization.StringInfo.GetNextTextElement(name),Font=titleFont,TextAlign=ContentAlignment.MiddleCenter};
                    avatar.SetBounds(S(12),S(14),S(38),S(38));Palette.Round(avatar,S(11));
                    panel.Controls.Add(avatar);
                    var title=new Label{Text=name,Font=titleFont};
                    var account=new Label{Text=item.Login,Font=smallFont,ForeColor=Palette.Dim};
                    title.SetBounds(S(62),S(9),width-S(106),S(25));
                    account.SetBounds(S(62),S(34),width-S(106),S(24));
                    var tick=new Label{Font=titleFont,ForeColor=Palette.Teal,TextAlign=ContentAlignment.MiddleCenter};
                    tick.SetBounds(width-S(35),S(18),S(24),S(28));
                    panel.Controls.AddRange(new Control[]{title,account,tick});
                    foreach(var c in panel.Controls.Cast<Control>().Concat(new Control[]{panel})) {
                        var label=c as Label;
                        if(label!=null){label.AutoEllipsis=true;label.UseMnemonic=false;label.BackColor=Color.Transparent;}
                        c.Cursor=Cursors.Hand;
                        c.MouseClick+=delegate(object sender,MouseEventArgs e) {
                            SelectItem(item);if(e.Button==MouseButtons.Right){menu.Show();menu.BringToFront();}
                        };
                        c.DoubleClick+=delegate {Edit(item);};
                    }
                    rows.Controls.Add(panel);panels.Add(panel);y+=S(64);
                }
                if(visible.Count>0) {
                    SelectItem(pick);
                    rows.ScrollControlIntoView(panels.Single(x=>x.Tag==choice));
                }
            } catch {
                choice=null;add.Enabled=ai.Enabled=false;Info("加密库无法读取。原文件未改动。",true);
            } finally {
                rows.ResumeLayout();ApplyChoice();
            }
        }
        void ApplyChoice(){
            destination=null;
            one.Enabled=copyAccount.Enabled=CanLogin;
            two.Enabled=copyPassword.Enabled=CanSecret;
            go.Enabled=CanLogin && CanSecret;
            bool bound=choice!=null && choice.Otp!=null;
            rows.Height=S(height-209-(bound?50:0));Palette.Round(rows,S(9));
            foreach(var row in panels) row.Width=rows.ClientSize.Width;
            otpValue.Visible=otpCopy.Visible=clock.Enabled=bound;
            foreach(Control action in menu.Controls)
                if(action.Text=="编辑" || action.Text=="删除")action.Enabled=choice!=null;
            RefreshCode();
        }
        void RefreshCode(){
            if(choice==null || choice.Otp==null){otpValue.Text="";return;}
            long time=Totp.Now;
            otpValue.Text=choice.Otp.Code(time)+"     ·     "+choice.Otp.Remaining(time)+" 秒";
        }
        void CopyCode(){
            if(choice==null||choice.Otp==null)return;
            try {
                Clip.Copy(Handle,choice.Otp.Code(Totp.Now),true);
                clear.Stop();clear.Interval=15000;clear.Start();Info("验证码已复制，15 秒后清除本次复制。");
            }catch{Info("剪贴板不可用，请重试。",true);}
        }
        void TakeTarget(object sender,MouseEventArgs e) {
            destination=null;
            if(e.Button!=MouseButtons.Left)return;
            try {destination=new TypeOnce();} catch(RuleException ex){Info(ex.Message,true);}
        }
        void EnterChoice(int mode) {
            var target=destination;destination=null;if((mode!=2 && !CanLogin)||(mode!=1 && !CanSecret))return;
            if(choice==null || target==null){Info("先点目标输入框，再点这里的输入。",true);return;}
            try {
                target.Enter(mode==2?null:choice.Login,mode==1?null:vault.ReadPassword(choice.Id));
                Info(mode==0?"已发送账号、Tab 和密码。请核对。":mode==1?"已发送账号，请核对。":"已发送密码，请核对。");
            } catch(RuleException ex){Info(ex.Message,true);}
            catch {Info("无法读取或输入，请检查本机密码库。",true);}
        }
        void Edit(Entry item) {
            menu.Hide();
            using(var dialog=new EditDialog(vault,item,names,CurrentCategory))
                if(dialog.ShowDialog(this)==DialogResult.OK) Reload(dialog.Saved);
        }
        void Organize() {
            menu.Hide();
            using(var dialog=new OrganizeDialog(vault,names,CurrentCategory))
                if(dialog.ShowDialog(this)==DialogResult.OK) Reload(dialog.Saved);
        }
        bool Ask(string msg) {
            return MessageBox.Show(this,msg,"栖钥简版",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2)==DialogResult.Yes;
        }
        void Delete() {
            if(choice==null || !Ask("永久删除选中的这条记录？此操作无法撤销。"))return;
            try {vault.Delete(choice.Id);Reload(null);}
            catch {Info("删除失败，文件未更新。",true);}
        }
        void Copy(bool password) {
            if(choice==null || (password && !Ask("复制密码后，其他程序可能读取剪贴板。15 秒后将尝试清除本次复制。继续吗？")))return;
            try {
                Clip.Copy(Handle,password?vault.ReadPassword(choice.Id):choice.Login,password);
                clear.Stop();
                if(password){clear.Interval=15000;clear.Start();}
                Info(password?"密码已复制，15 秒后清除本次复制。":"账号已复制。");
            }catch {Info("复制失败，请稍后重试。",true);}
        }
    }
    static class Program {
        [STAThread] static void Main() {
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
            Qr.Install();
            bool first;
            using(var mutex=new Mutex(true,@"Local\QiKey.Simple.875c41."+Settings.FileName.ToUpperInvariant().GetHashCode().ToString("X"),out first)) {
                if(!first) {MessageBox.Show("栖钥简版已运行，请从任务栏打开。","栖钥简版");return;}
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException+=delegate {MessageBox.Show("操作未完成，请检查输入位置或文件权限。","栖钥简版");};
                try {Application.Run(new FloatWindow());}
                catch {MessageBox.Show("无法启动，请检查 Windows 环境。","栖钥简版");}
            }
        }
    }
}





