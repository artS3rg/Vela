using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Linq;

namespace Vela {
partial class Shell {
    static Color C(string hex)=>ColorTranslator.FromHtml("#"+hex);
    static Color Bg=C("101010"),PanelBg=C("212121"),Bar=C("1C1C1C"),Field=C("101010"),Ink=C("F5F5F5"),Mute=C("B5B5B5"),Accent=C("E0E0E0"),Hover=C("353535"),SearchBg=C("1C1C1C"),Line=C("393939"),Sel=C("414141");
    Dictionary<int,Font> fonts=new Dictionary<int,Font>();
    Font Face(int size,bool bold) {
        int key=bold?-size:size;
        if(!fonts.ContainsKey(key))fonts[key]=new Font(bold?"Segoe UI Semibold":"Segoe UI",size,FontStyle.Regular,GraphicsUnit.Pixel);
        return fonts[key];
    }
    void Label(Graphics g,string value,int x,int y,int w,int h,int size,Color color,bool bold=false,int align=0) {
        if(w<=1 || String.IsNullOrEmpty(value))return;
        using(var brush=new SolidBrush(color))
        using(var fmt=(StringFormat)StringFormat.GenericTypographic.Clone()){
            fmt.Alignment=(StringAlignment)align;fmt.LineAlignment=StringAlignment.Center;
            fmt.Trimming=StringTrimming.EllipsisCharacter;fmt.FormatFlags=StringFormatFlags.NoWrap;
            g.DrawString(value,Face(size,bold),brush,new RectangleF(x,y,w,h),fmt);
        }
    }
    static void Fill(Graphics g,Color color,int x,int y,int w,int h) {using(var b=new SolidBrush(color))g.FillRectangle(b,x,y,w,h);}
    static void Ball(Graphics g,Color color,float x,float y,float r) {using(var b=new SolidBrush(color))g.FillEllipse(b,x-r,y-r,2*r,2*r);}
    static void Poly(Graphics g,Color color,params float[] xy) {
        PointF[] pts=new PointF[xy.Length/2];
        for(int i=0;i<pts.Length;i++)pts[i]=new PointF(xy[2*i],xy[2*i+1]);
        using(var b=new SolidBrush(color))g.FillPolygon(b,pts);
    }
    static void Round(Graphics g,Rectangle rect,int r,Color color,Color border=default) {
        int x=rect.X,y=rect.Y,w=rect.Width,h=rect.Height,d=Math.Min(r*2,Math.Min(w,h));
        if(d<=0)return;
        using(var p=new GraphicsPath()) {
            p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();
            using(var b=new SolidBrush(color))g.FillPath(b,p);
            if(border!=default)using(var pen=new Pen(border))g.DrawPath(pen,p);
        }
    }
    static void Sail(Graphics g,int x,int y,float size) {
        var old=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(size/64,size/64);
        Poly(g,Accent,2,47,37,0,29,47);
        Poly(g,C("FFFFFF"),36,47,42,15,62,47);
        Poly(g,C("A4A4A4"),0,53,64,53,51,63,14,63);
        g.Restore(old);
    }
    void Glyph(Graphics g,string icon,int x,int y,Color color,float scaleIcon=1) {
        var st=g.Save(); g.TranslateTransform(x,y);g.ScaleTransform(scaleIcon,scaleIcon);
        using(var pen=new Pen(color,1.65f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
        using(var b=new SolidBrush(color)) {
            void seg(params int[] xy) {
                var pts=new Point[xy.Length/2];for(int i=0;i<pts.Length;i++)pts[i]=new Point(xy[2*i],xy[2*i+1]);g.DrawLines(pen,pts);
            }
            switch(icon) {
                case "pip":Round(g,new Rectangle(-9,-7,18,14),2,Color.Transparent,color);g.FillRectangle(b,0,0,7,5);break;
                case "back":seg(0,-6,-6,0,0,6);seg(-6,0,7,0);break;
                case "next":seg(0,-6,6,0,0,6);seg(-7,0,6,0);break;
                case "reload":g.DrawArc(pen,-7,-7,14,14,-30,297);seg(1,-2,6,-3,6,-8);break;
                case "close":seg(-5,-5,5,5);seg(-5,5,5,-5);break;
                case "add":seg(-6,0,6,0);seg(0,-6,0,6);break;
                case "globe":g.DrawEllipse(pen,-8,-8,16,16);g.DrawEllipse(pen,-3.5f,-8,7,16);seg(-7,0,7,0);break;
                case "search":g.DrawEllipse(pen,-8,-8,12,12);seg(3,3,8,8);break;
                case "book":seg(-6,-8,6,-8,6,8,0,4,-6,8,-6,-8);break;
                case "proxy":
                    g.DrawEllipse(pen,-9,3,5,5);g.DrawEllipse(pen,4,3,5,5);g.DrawEllipse(pen,-2.5f,-8,5,5);
                    seg(-5,3,-1,-3);seg(1,-3,5,3);break;
                case "direct":
                    g.DrawEllipse(pen,-9,-2.5f,5,5);g.DrawEllipse(pen,4,-2.5f,5,5);seg(-4,0,4,0);break;
                case "history":g.DrawArc(pen,-8,-8,16,16,-155,302);seg(-8,-8,-8,-3,-3,-3);seg(0,-4,0,0,4,2);break;
                case "ram":Round(g,new Rectangle(-8,-6,16,12),2,Color.Transparent,color);for(int i=-5;i<7;i+=5){seg(i,-6,i,-8);seg(i,6,i,8);}seg(-4,-2,-4,2);seg(0,-2,0,2);seg(4,-2,4,2);break;
                case "shield":seg(0,-9,7,-6,7,0,5,5,0,9,-5,5,-7,0,-7,-6,0,-9);seg(-3,0,-1,2,3,-2);break;
                case "star":case "starred":
                    PointF[] pts=new PointF[10];
                    for(int i=0;i<10;i++){double a=i*Math.PI/5;float r=i%2==0?9:4.5f;pts[i]=new PointF((float)Math.Sin(a)*r,-(float)Math.Cos(a)*r);}
                    if(icon=="starred") g.FillPolygon(b,pts); else g.DrawPolygon(pen,pts);break;
                case "settings":seg(-8,-5,-5,-5);seg(0,-5,8,-5);g.DrawEllipse(pen,-5,-7.5f,5,5);
                    seg(-8,5,0,5);seg(5,5,8,5);g.DrawEllipse(pen,0,2.5f,5,5);break;
                case "sleep":g.DrawArc(pen,-7,-7,14,14,15,239);g.DrawArc(pen,-2,-11,14,14,82,149);break;
                case "pin":seg(-4,-7,4,-7,3,-5,3,-1,6,3,-6,3,-3,-1,-3,-5,-4,-7);seg(0,3,0,8);break;
                case "audio":seg(-8,-3,-5,-3,-1,-7,-1,7,-5,3,-8,3,-8,-3);g.DrawArc(pen,-4,-5,9,10,-55,110);g.DrawArc(pen,-6,-8,14,16,-50,100);break;
                case "more":for(int i=-6;i<=6;i+=6)g.FillEllipse(b,i-1.6f,-1.6f,3.2f,3.2f);break;
                case "check":seg(-6,0,-2,4,6,-5);break;
            }
        }
        g.Restore(st);
    }
    Bitmap sky;
    void Landscape(Graphics target) {
        int w=W,h=Math.Max(1,H-TopBar);
        if(sky!=null && (sky.Width!=w||sky.Height!=h)) {sky.Dispose();sky=null;}
        if(sky==null){
            sky=new Bitmap(w,h);
            using(var g=Graphics.FromImage(sky)) {
                int horizon=(int)(h*.77),mx=(int)(w*.78),my=(int)(h*(w<1080?.25:.34));
                var rng=new Random(2711);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var brush=new LinearGradientBrush(new Rectangle(0,0,w,horizon+1),C("0B0B0B"),C("888888"),90f)){
                    brush.InterpolationColors=new ColorBlend(4){Colors=new[]{C("0C0C0C"),C("191919"),C("404040"),C("929292")},Positions=new[]{0f,.49f,.81f,1f}};
                    g.FillRectangle(brush,0,0,w,horizon+1);
                }
                for(int i=0;i<w*h/3500;i++) Ball(g,Color.FromArgb(rng.Next(40,185),Ink),rng.Next(w),rng.Next(horizon),rng.Next(3,10)/10f);
                int r=Math.Min(w/27,h/15);
                using(var halo=new GraphicsPath()) {
                    halo.AddEllipse(mx-5*r,my-5*r,r*10,r*10);
                    using(var light=new PathGradientBrush(halo)) {
                        light.CenterColor=Color.FromArgb(58,Ink);
                        light.SurroundColors=new[]{Color.FromArgb(0,Ink)};
                        light.SetSigmaBellShape(1f);
                        g.FillPath(light,halo);
                    }
                }
                Ball(g,C("F3F3F3"),mx,my,r);
                for(int layer=0;layer<4;layer++){
                    var pts=new List<PointF>{new PointF(-2,horizon+2)};
                    double noise=0;
                    for(int x=-2;x<w+6;x+=3) {
                        double u=(double)x/w;
                        double y=.643+.037*layer+.032*Math.Sin(16*u+layer*2.7)+.018*Math.Cos(32*u-layer)-Math.Pow(Math.Abs(u-.5)*2,2)*(.25-.015*layer);
                        noise=noise*.91+(rng.NextDouble()-.5)*.011;
                        pts.Add(new PointF(x,(float)Math.Min(horizon,h*(y+noise))));
                    }
                    pts.Add(new PointF(w+6,horizon+2));
                    using(var b=new SolidBrush(new[]{C("494949"),C("373737"),C("282828"),C("1B1B1B")}[layer]))g.FillPolygon(b,pts.ToArray());
                }
                using(var ocean=new LinearGradientBrush(new Rectangle(0,horizon,w,h-horizon+2),C("454545"),C("0E0E0E"),90f))g.FillRectangle(ocean,0,horizon,w,h-horizon);
                for(int i=0;i<w/2;i++) {
                    int y=rng.Next(horizon,h),x=rng.Next(w);
                    Fill(g,Color.FromArgb(rng.Next(5,35),Accent),x,y,rng.Next(2,42),1);
                }
                for(int i=0;i<90;i++) {
                    int y=rng.Next(horizon,h),d=(y-horizon)/2+18;
                    Fill(g,Color.FromArgb(rng.Next(10,65),Accent),rng.Next(mx-d,mx+d),y,rng.Next(1,28),1);
                }
                for(int side=0;side<2;side++) {
                    float reach=side==0?.33f:.2f;
                    for(int i=0;i<w*reach;i++) {
                        int x=side==0?i:w-1-i;
                        float t=1-i/(w*reach);
                        int y=(int)(h*(.86-.21*t+.017*Math.Sin(12*t)));
                        Fill(g,C("090909"),x,y,1,(int)(h*(.86+.065*t))-y+1);
                        if(i%3==0) {
                            int a=(int)(h*(.014+.14*t)*(.32+.68*rng.NextDouble()));
                            for(int k=0;k<4;k++)Poly(g,C("090909"),x-a*(.06f+k*.024f),y-a*(.51f-.18f*k),x+a*(.06f+k*.024f),y-a*(.51f-.18f*k),x,y-a*(1-.16f*k));
                        }
                    }
                }
                int boat=(int)(.57*w),by=horizon+h/17;
                float s=Math.Max(14,h*.038f);
                Poly(g,C("0A0A0A"),boat-s*.62f,by,boat+s*.62f,by,boat+s*.44f,by+s*.13f,boat-s*.41f,by+s*.13f);
                Poly(g,C("DADADA"),boat-s*.52f,by-2,boat,by-s,boat,by-2);
                Poly(g,C("A4A4A4"),boat+2,by-s*.72f,boat+s*.48f,by-2,boat+2,by-2);
            }
        }
        target.DrawImage(sky,0,TopBar,w,h);
    }
}
}
