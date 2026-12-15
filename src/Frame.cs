using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Collections.Generic;
namespace QiKey {
    internal static class Palette {
        internal static readonly Color Ink=Color.FromArgb(25,51,51),Teal=Color.FromArgb(9,110,92),
            Mint=Color.FromArgb(222,244,236),Dim=Color.FromArgb(87,107,105),Paper=Color.FromArgb(247,249,248),
            Line=Color.FromArgb(217,228,224);
        internal static Font Font(float n,bool bold=false){return new Font("Microsoft YaHei UI",n,bold?FontStyle.Bold:FontStyle.Regular);}
        internal static void Round(Control c,int radius){
            int d=radius*2;
            using(var path=new GraphicsPath()){
                path.AddArc(0,0,d,d,180,90); path.AddArc(c.Width-d,0,d,d,270,90);
                path.AddArc(c.Width-d,c.Height-d,d,d,0,90);path.AddArc(0,c.Height-d,d,d,90,90);path.CloseFigure();
                var old=c.Region;c.Region=new Region(path);if(old!=null)old.Dispose();
            }
        }
    }
    internal class Badge:Label {
        protected override void OnPaintBackground(PaintEventArgs e) {
            if(Parent==null || BackColor==Color.Transparent){base.OnPaintBackground(e);return;}
            var g=e.Graphics;g.Clear(Parent.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int d=(int)(Math.Min(Width,Height)*.45f);
            if(d<2){base.OnPaintBackground(e);return;}
            using(var path=new GraphicsPath()){
                path.AddArc(0,0,d,d,180,90);path.AddArc(Width-d-1,0,d,d,270,90);
                path.AddArc(Width-d-1,Height-d-1,d,d,0,90);path.AddArc(0,Height-d-1,d,d,90,90);path.CloseFigure();
                using(var fill=new SolidBrush(BackColor))g.FillPath(fill,path);
            }
        }
    }
    internal sealed class Tap:Badge {
        internal Color Idle;
        internal Tap(string caption,bool primary,Action action) {
            Text=caption;TextAlign=ContentAlignment.MiddleCenter;Cursor=Cursors.Hand;
            Idle=BackColor=primary?Palette.Teal:Palette.Mint;
            ForeColor=primary?Color.White:Palette.Teal;Font=Palette.Font(9.5f,true);UseMnemonic=false;
            MouseEnter+=delegate {BackColor=Idle==Color.White?Palette.Paper:ControlPaint.Dark(Idle,0.05f);};
            MouseLeave+=delegate {BackColor=Idle;};
            Click+=delegate {action();};
        }
    }
    internal class Frame:Form {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr w,int attr,ref int val,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr w,int msg,IntPtr p,string value);
        protected readonly float scale;
        Point start,origin;bool dragging;
        protected int S(int x){return (int)Math.Round(x*scale);}
        internal Frame(){
            AutoScaleMode=AutoScaleMode.None;Font=Palette.Font(10); BackColor=Palette.Paper; ForeColor=Palette.Ink;
            TopMost=true; ShowInTaskbar=false;StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.None;DoubleBuffered=true;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;
            Drag(this);
            Shown+=delegate {
                try{int corner=2;DwmSetWindowAttribute(Handle,33,ref corner,4);}catch{}
                var area=Screen.FromControl(this).WorkingArea;
                Left=Math.Max(area.Left,Math.Min(Left,area.Right-Width));Top=Math.Max(area.Top,Math.Min(Top,area.Bottom-Height));
            };
        }
        protected void Drag(Control c){
            c.MouseDown+=delegate(object sender,MouseEventArgs e){
                if(e.Button==MouseButtons.Left){dragging=true;start=Cursor.Position;origin=Location;c.Capture=true;}
            };
            c.MouseMove+=delegate {if(dragging && c.Capture)Location=new Point(origin.X+Cursor.Position.X-start.X,origin.Y+Cursor.Position.Y-start.Y);};
            c.MouseUp+=delegate{dragging=false;c.Capture=false;};
            c.MouseCaptureChanged+=delegate {if(!c.Capture)dragging=false;};
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            using(var p=new Pen(Color.FromArgb(191,209,202),S(1))) e.Graphics.DrawRectangle(p,0,0,Width-1,Height-1);
        }
        protected void Place(Control c,int x,int y,int w,int h) {c.SetBounds(S(x),S(y),S(w),S(h));Controls.Add(c);}
        protected Label Say(string text,int x,int y,int w,int h,bool bold=false){
            var l=new Label{Text=text,ForeColor=bold?Palette.Ink:Palette.Dim,Font=Palette.Font(bold?10:9,bold),
                TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
            Place(l,x,y,w,h);return l;
        }
        protected Tap Cmd(string caption,int x,int y,int w,int h,Action run,bool primary=false){
            var c=new Tap(caption,primary,run);Place(c,x,y,w,h);Palette.Round(c,S(8));return c;
        }
        protected void Header(string name,int width,int height,bool floating=false){
            Text=name;ClientSize=new Size(S(width),S(height));ShowInTaskbar=floating;
            if(floating){
                var mark=new Badge{BackColor=Palette.Teal};
                Place(mark,16,16,26,26);Palette.Round(mark,S(8));
                mark.Paint+=delegate(object sender,PaintEventArgs e) {
                    var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(scale,scale);
                    using(var pen=new Pen(Color.White,2.25f){StartCap=LineCap.Round,EndCap=LineCap.Round}) {
                        g.DrawEllipse(pen,11,5,9,9);g.DrawLine(pen,12,13,6,19);g.DrawLine(pen,7,18,9,20);
                    }
                };Drag(mark);
            }
            var title=Say(floating?"栖钥":name,floating?50:19,10,floating?76:width-83,38,true);
            title.Font=Palette.Font(12,true);Drag(title);
            foreach(bool close in floating?new[]{false,true}:new[]{true}){
                var box=new Panel{Cursor=Cursors.Hand,BackColor=BackColor};
                Place(box,width-(close?39:69),13,28,31);Palette.Round(box,S(7));
                box.Paint+=delegate(object sender,PaintEventArgs e) {
                    var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(scale,scale);
                    using(var pen=new Pen(Palette.Dim,1.45f)){
                        if(close){g.DrawLine(pen,9,10,19,20);g.DrawLine(pen,9,20,19,10);}
                        else g.DrawLine(pen,8,16,20,16);
                    }
                };
                box.MouseEnter+=delegate{box.BackColor=close?Color.MistyRose:Palette.Line;};
                box.MouseLeave+=delegate{box.BackColor=BackColor;};
                box.Click+=delegate {if(close)Close();else WindowState=FormWindowState.Minimized;};
            }
        }
        protected void InputBox(TextBox t,int x,int y,int w,int h,string hint) {
            var border=new Panel{BackColor=Color.White};Place(border,x,y,w,h);Palette.Round(border,S(8));
            border.Paint+=delegate(object sender,PaintEventArgs e){
                using(var p=new Pen(t.Focused?Palette.Teal:Palette.Line,Math.Max(1,S(2)))) e.Graphics.DrawRectangle(p,0,0,border.Width-1,border.Height-1);
            };
            t.BorderStyle=BorderStyle.None;t.BackColor=Color.White;t.ForeColor=Palette.Ink;t.Font=Palette.Font(10);
            t.SetBounds(S(10),t.Multiline?S(8):Math.Max(0,(S(h)-t.PreferredHeight)/2),S(w-20),S(h-16));
            border.Controls.Add(t);border.Click+=delegate{Activate();t.Focus();};
            t.GotFocus+=delegate{border.Invalidate();};t.LostFocus+=delegate{border.Invalidate();};
            if(hint!=null)t.HandleCreated+=delegate{SendMessage(t.Handle,0x1501,(IntPtr)1,hint);};
        }
        protected ComboBox Categories(IEnumerable<string> categories,string initial,int x,int y,int w,bool filter=false) {
            var c=new ComboBox{FlatStyle=FlatStyle.Flat,Font=Palette.Font(10),MaxLength=40,
                DropDownStyle=filter?ComboBoxStyle.DropDownList:ComboBoxStyle.DropDown,ForeColor=Palette.Ink,BackColor=Color.White};
            if(filter)c.Items.Add("全部分类");c.Items.Add("未分类");
            foreach(string name in categories)c.Items.Add(name);
            if(filter)c.SelectedIndex=0;else c.Text=String.IsNullOrEmpty(initial)?"未分类":initial;
            var b=new Panel{BackColor=Color.White};Place(b,x,y,w,36);Palette.Round(b,S(7));
            c.SetBounds(S(6),Math.Max(1,(S(36)-c.PreferredHeight)/2),S(w-12),S(26));b.Controls.Add(c);
            return c;
        }
    }
}

