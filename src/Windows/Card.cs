using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;

namespace SmallKey {
    internal static class Art {
        internal static readonly Color Gold=Palette.Teal, Ivory=Palette.Ink, Ink=Color.FromArgb(6,34,28);
        internal static Image ImageAt(string name,int w,int h) {
            using(var s=typeof(Art).Assembly.GetManifestResourceStream(name))
            using(var img=Image.FromStream(s))return new Bitmap(img,w,h);
        }
        internal static GraphicsPath Shape(float x,float y,float w,float h,float r){
            var path=new GraphicsPath();float d=r*2;
            path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
            path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);path.CloseFigure();return path;
        }
        internal static void Chip(Graphics g,int x,int y){
            var start=g.Save();g.TranslateTransform(x,y);
            using(var gradient=new LinearGradientBrush(new Rectangle(0,0,46,34),Gold,Color.FromArgb(205,149,76),45f)){
                gradient.InterpolationColors=new ColorBlend{Positions=new[]{0f,.42f,.78f,1f},
                    Colors=new[]{Gold,Ivory,Color.FromArgb(208,153,85),Gold}};
                using(var path=Shape(0,0,46,34,7))g.FillPath(gradient,path);
            }
            using(var pen=new Pen(Color.FromArgb(165,153,100,50),0.9f)){
                using(var path=Shape(12,6,22,22,6))g.DrawPath(pen,path);
                foreach(int edge in new[]{0,46}){
                    int inner=edge==0?12:34;
                    g.DrawLine(pen,edge,11,inner,11);g.DrawLine(pen,edge,23,inner,23);
                    g.DrawLine(pen,edge==0?2:44,2,inner,11);g.DrawLine(pen,edge==0?2:44,32,inner,23);
                }
            }
            using(var pen=new Pen(Gold,1.5f))
                for(int i=0;i<3;i++)g.DrawArc(pen,46-i,11-3*i,12+5*i,12+6*i,-47,94);
            g.Restore(start);
        }
    }
    // The whole card is drawn locally. The controls only handle the actions the user clicks.
    internal sealed class CardHit:Label {
        internal enum Look { Text,Icon,Gold,Dark,Copy,Code,Category,Index }
        internal Look Style;
        internal string Symbol;
        internal bool Hover;
        internal float Progress;
        internal Action Clicked;
        internal CardHit(string caption,Look style,Action perform,string symbol=""){
            Style=style;Symbol=symbol;Text=caption;UseMnemonic=false;AutoSize=false;
            ForeColor=Art.Ivory;BackColor=Color.Transparent;Cursor=Cursors.Hand;Clicked=perform;
            Font=Palette.Font(10,true);DoubleBuffered=true;
            MouseEnter+=delegate{Hover=true;Invalidate();};MouseLeave+=delegate{Hover=false;Invalidate();};
        }
        protected override void OnClick(EventArgs e){base.OnClick(e);if(Enabled && Clicked!=null)Clicked();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            float ratio=g.DpiX/96f;
            Color ink=Style==Look.Gold?Art.Ink:ForeColor;
            if(!Enabled)ink=Color.FromArgb(131,136,122);
            if(Style==Look.Dark||Style==Look.Gold||Style==Look.Code||Hover){
                using(var shape=Art.Shape(1,1,Width-2,Height-2,Math.Min(11*ratio,Height/2f-2))){
                    if(Style==Look.Gold && Enabled){
                        using(var foil=new LinearGradientBrush(ClientRectangle,Art.Gold,Art.Ivory,22f)){
                            foil.InterpolationColors=new ColorBlend{Positions=new[]{0f,.5f,1f},Colors=new[]{Art.Gold,Art.Ivory,Art.Gold}};
                            g.FillPath(foil,shape);
                        }
                    }else{
                        var c=Style==Look.Code||Style==Look.Dark?Color.FromArgb(Hover?248:215,13,45,38):Color.FromArgb(26,255,255,255);
                        using(var brush=new SolidBrush(c))g.FillPath(brush,shape);
                    }
                    if(Style==Look.Dark||Style==Look.Code||Style==Look.Gold)using(var pen=new Pen(Color.FromArgb(Hover?210:84,Art.Gold),ratio))g.DrawPath(pen,shape);
                }
            }
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding;
            var caption=ClientRectangle;
            bool left=Style==Look.Copy||Style==Look.Text||Style==Look.Category;
            if(!left)flags|=TextFormatFlags.HorizontalCenter;
            if(Style==Look.Copy||Style==Look.Code||Style==Look.Category){
                caption.Width-=(int)(27*ratio);
                if(Style==Look.Code){
                    caption.X+=(int)(32*ratio);caption.Width-=(int)(32*ratio);
                    using(var p=new Pen(Art.Gold,2*ratio){StartCap=LineCap.Round,EndCap=LineCap.Round})
                        g.DrawArc(p,12*ratio,Height/2-8*ratio,16*ratio,16*ratio,-90,360*Progress);
                }
                Glyph(g,Style==Look.Category?"\uE70D":"\uE8C8",new Rectangle(Width-(int)(26*ratio),0,(int)(22*ratio),Height),Art.Gold,10);
            }else if(Symbol!=""){
                int len=TextRenderer.MeasureText(g,Text,Font,new Size(5000,500),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width;
                int width=(int)(28*ratio);
                int pos=Style==Look.Icon?0:Math.Max(0,(Width-width-len)/2);
                Glyph(g,Symbol,new Rectangle(pos,0,Style==Look.Icon?Width:width-(int)(6*ratio),Height),ink,Style==Look.Icon?12:11);
                if(Style==Look.Icon)return;
                caption.X+=width;caption.Width-=width;
            }
            TextRenderer.DrawText(g,Text,Font,caption,ink,flags);
        }
        static void Glyph(Graphics g,string s,Rectangle rect,Color ink,float size){
            using(var f=new Font("Segoe MDL2 Assets",size))TextRenderer.DrawText(g,s,f,rect,ink,
                TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
        }
    }
}
