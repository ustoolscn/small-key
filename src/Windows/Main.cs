using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using Timer=System.Windows.Forms.Timer;
using Look=SmallKey.CardHit.Look;

namespace SmallKey {
    internal sealed partial class FloatWindow:Frame {
        readonly Vault vault=new Vault(Settings.FileName);
        readonly Timer clear=new Timer{Interval=15000},clock=new Timer{Interval=500},notice=new Timer{Interval=2500};
        readonly ToolTip help=new ToolTip();
        readonly List<Control> library=new List<Control>(),gate=new List<Control>(),details=new List<Control>();
        readonly TextBox admin=new TextBox{UseSystemPasswordChar=true},confirm=new TextBox{UseSystemPasswordChar=true};
        readonly TextBox search=new TextBox{MaxLength=200};
        readonly Label tip=new Label{TextAlign=ContentAlignment.MiddleCenter,UseMnemonic=false,BackColor=Art.Ink,ForeColor=Art.Gold};
        readonly Panel menu=new Panel{BackColor=Palette.Line,Visible=false},browser=new Panel{BackColor=Art.Ink,Visible=false};
        readonly ListBox rows=new ListBox{BorderStyle=BorderStyle.None,BackColor=Art.Ink,ForeColor=Art.Ivory,DrawMode=DrawMode.OwnerDrawFixed,IntegralHeight=false};
        readonly ComboBox folders=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=Palette.Mint,ForeColor=Art.Gold};
        readonly Label hint=new Label{BackColor=Color.Transparent,ForeColor=Art.Gold,UseMnemonic=false};
        readonly Image texture,bee;
        readonly CardHit submit,title,login,pass,otpCopy,go,one,two,next,prev,page,category,pencil,emptyAction,lookup,options;
        readonly Label heading;
        string[] names=new string[0];
        List<Entry> items=new List<Entry>(),visible=new List<Entry>();
        Entry choice;
        TypeOnce destination;
        bool loading,browsing,creating;
        int startX;
        string CurrentCategory {get{return folders.SelectedIndex>1?folders.Text:"";}}
        bool CanLogin {get{return choice!=null&&choice.Login.Length!=0;}}
        bool CanSecret {get{return choice!=null&&choice.Password.Length!=0;}}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x0312){Shortcut((int)m.WParam);return;}
            if(m.Msg==0x21 && vault!=null && vault.Unlocked && !browsing){m.Result=(IntPtr)3;return;}
            base.WndProc(ref m);
        }
        protected override void OnPaintBackground(PaintEventArgs e){
            if(texture==null){base.OnPaintBackground(e);return;}
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            g.DrawImageUnscaled(texture,0,0);
            g.DrawImage(bee,S(22),S(17),S(42),S(42));
            var before=g.Save();g.ScaleTransform(scale,scale);
            if(!browsing)Art.Chip(g,26,!vault.Unlocked?66:79);
            using(var path=Art.Shape(.5f,.5f,559,349,23))
            using(var gold=new LinearGradientBrush(new Rectangle(0,0,560,350),Art.Gold,Color.Transparent,35f))
            using(var pen=new Pen(gold,1.25f)){
                gold.InterpolationColors=new ColorBlend{Positions=new[]{0f,.35f,.63f,1f},Colors=new[]{Art.Gold,Color.FromArgb(40,Art.Gold),Color.FromArgb(128,Art.Gold),Art.Gold}};
                g.DrawPath(pen,path);
            }
            g.Restore(before);
        }
        CardHit Hit(string text,Look look,int x,int y,int w,int h,Action action,string symbol="",string desc=null){
            var btn=new CardHit(text,look,action,symbol);
            Place(btn,x,y,w,h);if(desc!=null)help.SetToolTip(btn,desc);return btn;
        }
        CardHit IconButton(string name,string symbol,int x,int y,Action action){
            return Hit(name,Look.Icon,x,y,31,30,action,symbol,name);
        }
        internal FloatWindow(){
            Text="小密";ShowInTaskbar=true;StartPosition=FormStartPosition.Manual;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            ClientSize=new Size(S(560),S(350));BackColor=Art.Ink;Palette.Round(this,S(24));
            texture=Art.ImageAt("Card.png",Width,Height);bee=Art.ImageAt("Bee.png",S(42),S(42));
            var screen=Screen.PrimaryScreen.WorkingArea;
            Location=new Point(screen.Right-Width-S(24),screen.Top+(screen.Height-Height)/2);
            var name=Say("小 密",71,17,120,42,true);name.Font=Palette.Font(16,true);name.BackColor=Color.Transparent;Drag(name);
            var handle=new Label{BackColor=Color.Transparent};Place(handle,18,12,51,50);Drag(handle);
            var bar=new Label{BackColor=Color.Transparent};Place(bar,191,10,115,52);Drag(bar);
            IconButton("最小化","\uE921",455,23,()=>WindowState=FormWindowState.Minimized);
            IconButton("退出小密","\uE8BB",505,23,Close);
            Place(tip,45,235,470,38);tip.Font=Palette.Font(9);Palette.Round(tip,S(10));tip.Hide();
            notice.Tick+=delegate{notice.Stop();tip.Hide();};
            heading=Say("",26,109,259,34,true);heading.BackColor=Color.Transparent;heading.Font=Palette.Font(15,true);
            InputBox(admin,26,151,246,37,"管理员密码");InputBox(confirm,26,198,246,37,"再次输入密码");
            submit=Hit("创建并进入",Look.Gold,26,252,246,40,EnterLibrary,"\uE72A");
            hint.Font=Palette.Font(8.5f);Place(hint,26,298,482,35);
            gate.AddRange(new Control[]{heading,admin.Parent,confirm.Parent,submit,hint});
            foreach(var box in new[]{admin,confirm})box.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.KeyCode==Keys.Enter){
                    e.SuppressKeyPress=true;
                    if(sender==admin&&creating)confirm.Focus();else EnterLibrary();
                }
            };
            lookup=IconButton("查找","\uE721",318,23,()=>Browse(!browsing));
            var add=Hit("＋ 新增",Look.Text,361,22,65,32,()=>Edit(null));add.Font=Palette.Font(11,true);
            options=IconButton("更多","\uE712",423,23,OpenMenu);
            library.AddRange(new Control[]{lookup,add,options});
            category=Hit("",Look.Category,111,78,159,35,()=>Browse(true));category.ForeColor=Art.Gold;
            title=Hit("",Look.Text,26,124,207,38,null);title.Font=Palette.Font(16,true);
            title.DoubleClick+=delegate{Edit(choice);};
            pencil=IconButton("编辑","\uE70F",237,129,()=>Edit(choice));
            login=Hit("",Look.Copy,26,161,248,28,()=>Copy(false),"","复制账号");
            login.Font=new Font("Consolas",12);
            pass=Hit("••••    ••••",Look.Copy,26,190,248,28,()=>Copy(true),"","复制密码");
            pass.Font=Palette.Font(12,true);
            prev=IconButton("上一条","\uE76B",24,238,()=>Step(-1));
            page=Hit("",Look.Index,59,237,67,33,()=>Browse(true),"\uE8B7","选择账号");page.ForeColor=Art.Gold;
            next=IconButton("下一条","\uE76C",127,238,()=>Step(1));
            otpCopy=Hit("",Look.Code,368,236,166,34,CopyCode,"","复制验证码");
            otpCopy.Font=new Font("Consolas",13,FontStyle.Bold);otpCopy.ForeColor=Art.Gold;
            go=Hit("一起输入",Look.Gold,26,288,163,40,()=>EnterChoice(0),"\uE72A","账号 → Tab → 密码");
            one=Hit("输入账号",Look.Dark,199,288,162,40,()=>EnterChoice(1),"\uE77B");
            two=Hit("输入密码",Look.Dark,371,288,163,40,()=>EnterChoice(2),"\uE8D7");
            foreach(var b in new[]{go,one,two}){b.MouseDown+=TakeTarget;b.Font=Palette.Font(10.5f,true);}
            details.AddRange(new Control[]{category,title,pencil,login,pass,prev,page,next,otpCopy,go,one,two});
            emptyAction=Hit("新增记录",Look.Gold,26,197,215,40,()=>{if(items.Count==0)Edit(null);else ResetFilter();});
            ConfigureBrowser();
            Place(menu,309,57,154,210);Palette.Round(menu,S(10));
            Click+=delegate{menu.Hide();tip.Hide();};
            MouseDown+=delegate(object sender,MouseEventArgs e){startX=e.X;};
            MouseUp+=delegate(object sender,MouseEventArgs e){
                if(vault.Unlocked&&!browsing && e.Button==MouseButtons.Left && Math.Abs(e.X-startX)>S(56))Step(e.X<startX?1:-1);
            };
            Deactivate+=delegate{menu.Hide();};
            clock.Tick+=delegate{RefreshCode();};
            clear.Tick+=delegate{if(Clip.Clear(Handle))clear.Stop();else clear.Interval=700;};
            Shown+=delegate{admin.Focus();};
            FormClosing+=delegate{ReleaseKeys();clear.Stop();clock.Stop();notice.Stop();Clip.Clear(Handle);vault.Lock();};
            FormClosed+=delegate{texture.Dispose();bee.Dispose();help.Dispose();clear.Dispose();notice.Dispose();clock.Dispose();release.Dispose();};
            LockCard();
        }
        void LockCard(){
            ReleaseKeys();previous=null;previousTarget=null;destination=null;choice=null;vault.Lock();
            if(IsHandleCreated)Clip.Clear(Handle);
            clock.Stop();menu.Hide();browser.Hide();browsing=false;tip.Hide();
            items.Clear();visible.Clear();names=new string[0];loading=true;
            search.Clear();folders.Items.Clear();rows.Items.Clear();loading=false;
            foreach(var c in details.Concat(library))c.Hide();
            title.Text=login.Text=category.Text=otpCopy.Text="";emptyAction.Hide();
            foreach(var c in gate)c.Show();
            creating=vault.NeedsSetup;admin.Clear();confirm.Clear();confirm.Parent.Visible=creating;
            heading.Text=creating?"设置管理员密码":"输入管理员密码";
            hint.Text="管理员密码只控制进入应用，SQLite 文件中的数据为明文。";
            submit.Text=creating?"创建并进入":"解锁";submit.Top=S(creating?250:207);
            Invalidate();if(Visible){Activate();admin.Focus();}
        }
        void EnterLibrary(){
            if(vault.Unlocked||!submit.Enabled)return;
            if(creating&&admin.Text!=confirm.Text){hint.Text="两次输入的密码不一致。";confirm.Clear();confirm.Focus();return;}
            submit.Enabled=false;
            try {
                if(creating)vault.Create(admin.Text,Legacy.Exists && AskImport());
                else vault.Unlock(admin.Text);
                admin.Clear();confirm.Clear();foreach(var c in gate)c.Hide();
                foreach(var c in library)c.Show();
                Reload(null);LoadKeys();Invalidate();
            }catch(RuleException ex){hint.Text=ex.Message;admin.Focus();admin.SelectAll();}
            catch {hint.Text="无法打开账号库，请检查数据库、系统版本和文件权限。";}
            finally{submit.Enabled=true;}
        }
        bool AskImport(){return Ask("是否将本机旧加密库的记录、验证器、快捷键和已存 API Key 导入小密？新库按明文保存，原文件保留。选择否可稍后在「更多」中导入。");}
        void OpenMenu(){
            if(menu.Visible){menu.Hide();return;}
            while(menu.Controls.Count>0)menu.Controls[0].Dispose();
            var acts=new List<KeyValuePair<string,Action>>();
            Action<string,Action> add=(text,fn)=>acts.Add(new KeyValuePair<string,Action>(text,fn));
            if(choice!=null&&!browsing){add("编辑记录",()=>Edit(choice));add("删除记录",Delete);}
            add("AI 整理",Organize);add("快捷键",ConfigureShortcuts);
            if(Legacy.Exists)add("导入旧库",()=>{
                if(!AskImport())return;
                try{vault.ImportLegacy();Reload(null);ReleaseKeys();LoadKeys();Info("已导入，跳过相同编号的记录。");}
                catch{Info("导入失败，请检查旧库。",true);}
            });
            add("锁定小密",LockCard);
            int y=1;
            foreach(var a in acts){
                var button=new Tap(a.Key,false,()=>{menu.Hide();a.Value();});
                button.SetBounds(S(1),S(y),S(152),S(34));menu.Controls.Add(button);y+=34;
            }
            menu.Height=S(y+1);Palette.Round(menu,S(10));menu.Show();menu.BringToFront();
        }
        void ConfigureBrowser(){
            Place(browser,24,68,512,259);Palette.Round(browser,S(15));
            InputBox(search,0,0,300,36,"搜索备注或账号");var frame=search.Parent;
            frame.Parent=browser;frame.Location=new Point(S(11),S(10));
            folders.SetBounds(S(353),S(15),S(147),S(28));browser.Controls.Add(folders);
            var reset=new Tap("×",false,()=>search.Clear());reset.SetBounds(S(314),S(10),S(31),S(36));browser.Controls.Add(reset);
            rows.ItemHeight=S(39);rows.SetBounds(S(10),S(54),S(492),S(195));browser.Controls.Add(rows);
            rows.DrawItem+=DrawItem;
            rows.MouseClick+=delegate(object sender,MouseEventArgs e){
                int i=rows.IndexFromPoint(e.Location);if(i<0)return;
                if(visible.Count==0){if(items.Count==0)Edit(null);else ResetFilter();return;}
                choice=visible[i];if(e.X>rows.ClientSize.Width-S(40))Edit(choice);else Browse(false);
            };
            search.TextChanged+=delegate{if(!loading)Filter(choice==null?null:choice.Id);};
            folders.SelectedIndexChanged+=delegate{if(!loading)Filter(choice==null?null:choice.Id);};
            foreach(var c in new Control[]{search,rows})c.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.KeyCode==Keys.Escape||e.KeyCode==Keys.Enter){
                    e.SuppressKeyPress=true;
                    if(e.KeyCode==Keys.Enter&&rows.SelectedIndex>=0&&visible.Count>0)choice=visible[rows.SelectedIndex];
                    Browse(false);
                }else if(sender==search && e.KeyCode==Keys.Down && rows.Items.Count>0)rows.Focus();
            };
        }
        void DrawItem(object sender,DrawItemEventArgs args){
            if(args.Index<0 || args.Index>=rows.Items.Count)return;
            var g=args.Graphics;var b=args.Bounds;
            using(var pen=new SolidBrush((args.State&DrawItemState.Selected)!=0?Color.FromArgb(61,69,47):Art.Ink))g.FillRectangle(pen,b);
            if(args.Index>=visible.Count){TextRenderer.DrawText(g,rows.Items[args.Index].ToString(),Font,b,Art.Gold);return;}
            var item=visible[args.Index];
            Action<string,int,int,Color> draw=(text,x,w,color)=>TextRenderer.DrawText(g,text,Font,
                new Rectangle(S(x),b.Top,S(w),b.Height),color,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            draw(args.Index==rows.SelectedIndex?"●":"○",5,22,Art.Gold);draw(item.Name,29,125,Art.Ivory);
            draw(item.Title==""?"":item.Login,156,190,Palette.Dim);draw(item.Category,350,75,Art.Gold);draw("✎",439,32,Art.Gold);
        }
        void Browse(bool show){
            if(!vault.Unlocked)return;
            browsing=show;menu.Hide();tip.Hide();destination=null;browser.Visible=show;
            Display();Invalidate();
            if(show){browser.BringToFront();Activate();search.Focus();}
        }
        void ResetFilter(){
            loading=true;search.Clear();folders.SelectedIndex=0;loading=false;Filter(null);
        }
        void Reload(string id){
            string previousCategory=folders.SelectedIndex<=0?null:folders.Text;
            items=vault.List();names=items.Select(x=>x.Category).Where(x=>x!="").Distinct().OrderBy(x=>x).ToArray();
            loading=true;folders.Items.Clear();folders.Items.Add("全部分类");folders.Items.Add("未分类");folders.Items.AddRange(names);
            folders.SelectedIndex=previousCategory==null?0:Math.Max(0,folders.Items.IndexOf(previousCategory));loading=false;
            Filter(id);
            if(id!=null && (choice==null||choice.Id!=id)){ResetFilter();Filter(id);}
        }
        void Filter(string id){
            if(!vault.Unlocked)return;
            string q=search.Text.Trim();
            visible=items.Where(x=>(folders.SelectedIndex<=0||x.Category==CurrentCategory) &&
                (x.Title.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0 || x.Login.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
            choice=visible.FirstOrDefault(x=>x.Id==id)??visible.FirstOrDefault();
            rows.BeginUpdate();rows.Items.Clear();
            foreach(var item in visible)rows.Items.Add(item.Name);
            if(visible.Count==0)rows.Items.Add(items.Count==0?"还没有账号，点击新增":"没有匹配的账号，点击清除筛选");
            rows.EndUpdate();Display();
        }
        void Step(int offset){
            if(choice==null || visible.Count<2||browsing)return;
            choice=visible[(visible.IndexOf(choice)+offset+visible.Count)%visible.Count];Display();
        }
        void Display(){
            menu.Hide();tip.Hide();destination=null;
            bool selected=choice!=null&&!browsing;
            foreach(var c in details)c.Visible=selected;
            rows.SelectedIndex=choice==null?-1:visible.IndexOf(choice);
            go.Enabled=selected&&CanLogin&&CanSecret;one.Enabled=selected&&CanLogin;two.Enabled=selected&&CanSecret;
            clock.Enabled=otpCopy.Visible=selected&&choice.Otp!=null;
            heading.Visible=emptyAction.Visible=!browsing&&choice==null;
            if(!selected){
                heading.Text=items.Count==0?"添加第一个账号":"没有匹配的账号";
                emptyAction.Text=items.Count==0?"新增记录":"清除筛选";return;
            }
            category.Text=choice.Category==""?"未分类":choice.Category;
            title.Text=choice.Name;login.Text=choice.Login;login.Visible=CanLogin;pass.Visible=CanSecret;
            pencil.Left=Math.Min(S(237),title.Left+TextRenderer.MeasureText(title.Text,title.Font).Width+S(5));
            title.Width=pencil.Left-title.Left;category.Width=Math.Min(S(159),TextRenderer.MeasureText(category.Text,category.Font).Width+S(32));
            pencil.BringToFront();
            page.Text=(visible.IndexOf(choice)+1)+" / "+visible.Count;prev.Enabled=next.Enabled=visible.Count>1;
            RefreshCode();
        }
        void Info(string message,bool error=false){
            if(!vault.Unlocked)return;
            tip.Text=message;tip.Show();tip.BringToFront();notice.Stop();notice.Interval=error?4400:1650;notice.Start();
        }
        void RefreshCode(){
            if(choice==null||choice.Otp==null)return;
            var otp=choice.Otp;long t=Totp.Now;
            otpCopy.Text=otp.Code(t).Insert(otp.Digits/2," ");otpCopy.Progress=(float)otp.Remaining(t)/otp.Period;
            otpCopy.Invalidate();
        }
        void ToClipboard(string text,bool sensitive){
            Clip.Copy(Handle,text,sensitive);clear.Stop();
            if(sensitive){clear.Interval=15000;clear.Start();}
        }
        void CopyCode(){
            if(choice==null||choice.Otp==null||!vault.Unlocked||browsing)return;
            try{ToClipboard(choice.Otp.Code(Totp.Now),true);Info("验证码已复制，15 秒后清除。");}
            catch{Info("剪贴板不可用，请重试。",true);}
        }
        void Copy(bool password){
            if(!vault.Unlocked||browsing||choice==null|| (password?!CanSecret:!CanLogin))return;
            try{ToClipboard(password?choice.Password:choice.Login,password);Info(password?"密码已复制，15 秒后清除。":"账号已复制。");}
            catch{Info("剪贴板不可用，请重试。",true);}
        }
        void TakeTarget(object sender,MouseEventArgs e){
            destination=null;
            if(!vault.Unlocked||browsing||e.Button!=MouseButtons.Left)return;
            try{destination=new TypeOnce();}catch(RuleException ex){Info(ex.Message,true);}
        }
        void EnterChoice(int mode){
            var target=destination;destination=null;
            if(!vault.Unlocked||browsing||choice==null||(mode!=2&&!CanLogin)||(mode!=1&&!CanSecret))return;
            if(target==null){Info("先点目标输入框，再点这里的输入。",true);return;}
            try{target.Enter(mode==2?null:choice.Login,mode==1?null:choice.Password);Info("已发送，请核对输入结果。");}
            catch(RuleException ex){Info(ex.Message,true);}
            catch{Info("未能发送，请核对输入位置。",true);}
        }
        void Edit(Entry item){
            menu.Hide();
            using(var dialog=new EditDialog(vault,item,names,CurrentCategory))
                if(dialog.ShowDialog(this)==DialogResult.OK){Browse(false);Reload(dialog.Saved);Info("已保存");}
        }
        void Organize(){
            using(var dialog=new OrganizeDialog(vault,names,CurrentCategory))
                if(dialog.ShowDialog(this)==DialogResult.OK){Browse(false);Reload(dialog.Saved);Info("已保存");}
        }
        bool Ask(string message){
            return MessageBox.Show(this,message,"小密",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
        }
        void Delete(){
            if(choice==null||!Ask("永久删除当前记录和它绑定的验证器？此操作无法撤销。"))return;
            try{vault.Delete(choice.Id);Reload(null);Info("已删除记录。");}
            catch{Info("无法删除，账号库可能已变化，请重新打开小密。",true);}
        }
    }
    static class Program {
        [STAThread] static void Main(){
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;Qr.Install();
            bool first;
            using(var mutex=new System.Threading.Mutex(true,@"Local\SmallKey."+Settings.FileName.ToUpperInvariant().GetHashCode().ToString("X"),out first)){
                if(!first){MessageBox.Show("小密已运行，请从任务栏打开。","小密");return;}
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException+=delegate{MessageBox.Show("操作未完成，请检查输入或文件权限。","小密");};
                try{Application.Run(new FloatWindow());}catch{MessageBox.Show("无法启动，请检查 Windows 环境。","小密");}
            }
        }
    }
}
