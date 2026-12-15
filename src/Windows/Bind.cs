using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace SmallKey {
    internal sealed class SelectArea:Form {
        Point begin;
        internal Rectangle Selection;
        bool down;
        internal SelectArea() {
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            Bounds=SystemInformation.VirtualScreen;ShowInTaskbar=false;Cursor=Cursors.Cross;
            DoubleBuffered=true;BackColor=Color.Black;Opacity=.26;TopMost=true;KeyPreview=true;
            KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();};
            MouseDown+=delegate(object sender,MouseEventArgs e){
                if(e.Button!=MouseButtons.Left){Close();return;}
                down=true;begin=e.Location;Capture=true;
            };
            MouseMove+=delegate(object sender,MouseEventArgs e){
                if(!down)return;
                Selection=Rectangle.FromLTRB(Math.Min(begin.X,e.X),Math.Min(begin.Y,e.Y),Math.Max(begin.X,e.X),Math.Max(begin.Y,e.Y));Invalidate();
            };
            MouseUp+=delegate{
                if(down && Selection.Width>24 && Selection.Height>24){
                    Selection=RectangleToScreen(Selection);DialogResult=DialogResult.OK;
                }else Close();
            };
            Paint+=delegate(object sender,PaintEventArgs e) {
                using(var pen=new Pen(Color.White,6))e.Graphics.DrawRectangle(pen,Selection);
                if(!down)using(var f=Palette.Font(18,true))e.Graphics.DrawString("拖动框选二维码    ·    Esc 取消",f,Brushes.White,
                    Screen.FromPoint(Cursor.Position).WorkingArea.X-Left+30,Screen.FromPoint(Cursor.Position).WorkingArea.Y-Top+25);
            };
        }
    }
    internal sealed class BindDialog:Frame {
        readonly Label status,preview;
        readonly TextBox text=new TextBox{UseSystemPasswordChar=true,MaxLength=4096};
        readonly Tap accept;
        internal Totp Result;
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        internal BindDialog(Totp current) {
            Header("绑定验证器",476,390);
            Say("框选网页中的绑定二维码，或直接粘贴设置密钥。",20,54,440,24);
            Cmd("框选屏幕二维码",20,88,162,37,()=>Try(ScreenCode));
            Cmd("选择图片",191,88,126,37,()=>Try(FromFile));
            Cmd("粘贴截图",326,88,130,37,()=>Try(FromClipboard));
            InputBox(text,20,140,326,39,"Base32 密钥或 otpauth 链接");
            text.TextChanged+=delegate {Result=null;accept.Enabled=false;preview.Text="";status.Text="请点「解析」核对。";};
            Cmd("解析",355,140,101,39,()=>Try(()=>Totp.Parse(text.Text)));
            status=Say("仅在本机识别，不保存图片。",20,191,436,49);
            preview=Say("",20,239,436,43,true);
            Say("请与绑定页面核对，再回编辑页保存。",20,283,300,28);
            var license=Say("ZXing.Net 许可",346,283,110,28);license.Cursor=Cursors.Hand;
            license.Click+=delegate {
                using(var view=new Form{Text="ZXing.Net · Apache License 2.0",StartPosition=FormStartPosition.CenterParent,
                    Width=S(550),Height=S(415),TopMost=true})
                using(var file=new StreamReader(typeof(Qr).Assembly.GetManifestResourceStream("Apache.txt"))){
                    view.Controls.Add(new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,
                        Text="ZXing.Net 0.16.11 · Michael Jahn / ZXing Authors\r\n"+file.ReadToEnd().Replace("\r","").Replace("\n","\r\n")});
                    view.ShowDialog(this);
                }
            };
            if(current!=null) {
                Cmd("移除绑定",20,327,110,40,()=>{Result=null;DialogResult=DialogResult.OK;}).ForeColor=Color.Firebrick;
                Display(current);
            }
            Cmd("取消",223,327,91,40,Close);
            accept=Cmd("确认绑定",323,327,133,40,()=>{if(Result!=null)DialogResult=DialogResult.OK;},true);
            accept.Enabled=false;
            FormClosed+=delegate {text.Clear();};
        }
        void Display(Totp item){
            status.Text=(String.IsNullOrEmpty(item.Issuer)?"验证器":item.Issuer)+"   "+item.Label+"   ·   "+item.Algorithm+" / "+item.Digits+" 位 / "+item.Period+" 秒";
            preview.Text="当前验证码     "+item.Code(Totp.Now);
        }
        void Try(Func<Totp> read) {
            Result=null;accept.Enabled=false;preview.Text="";status.Text="等待选择…";
            try {
                var item=read();
                if(item==null){status.Text="已取消。";return;}
                Display(item);Result=item;accept.Enabled=true;
            } catch(RuleException ex){status.Text=ex.Message;}
            catch {status.Text="本机无法读取，请换用清晰的二维码或设置密钥。";}
        }
        Totp FromFile(){
            using(var choose=new OpenFileDialog{Filter="二维码图片|*.png;*.jpg;*.jpeg;*.bmp",Title="选择绑定二维码",AddExtension=false}){
                if(choose.ShowDialog(this)!=DialogResult.OK)return null;
                using(var file=File.OpenRead(choose.FileName))
                using(var bmp=new Bitmap(file))return Qr.Read(bmp);
            }
        }
        Totp FromClipboard(){
            using(var img=Clipboard.GetImage()){
                if(img==null)throw new RuleException("剪贴板没有图片。");
                using(var bmp=new Bitmap(img))return Qr.Read(bmp);
            }
        }
        Totp ScreenCode(){
            var chain=Application.OpenForms.Cast<Form>().Where(x=>x.Visible && x is Frame).ToList();
            try {
                foreach(var f in chain)f.Opacity=0;
                Rectangle area;
                using(var select=new SelectArea()){
                    if(select.ShowDialog()!=DialogResult.OK)return null;
                    area=select.Selection;
                }
                DwmFlush();
                if(area.Width>4096||area.Height>4096)throw new RuleException("选区太大，请仅框选二维码。");
                using(var image=new Bitmap(area.Width,area.Height)){
                    using(var g=Graphics.FromImage(image))g.CopyFromScreen(area.Location,Point.Empty,area.Size);
                    return Qr.Read(image);
                }
            }finally{foreach(var f in chain)f.Opacity=1;Activate();}
        }
    }
}
