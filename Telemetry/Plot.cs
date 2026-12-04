using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Telemetry
{
    static class Graphics
    {
        public static Brush Color(string rgb) { var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(rgb));b.Freeze();return b; }
        public static readonly Brush Ink=Color("#23271F"), Muted=Color("#64685C"), Line=Color("#E1E4D9"),
            Grey=Color("#6C7561"), Lime=Color("#D9F838"), Sky=Color("#F3F3EA"), Ground=Color("#D7DCCF"), Ring=Color("#BEC5B1");
        static readonly Typeface Font=new Typeface(InterfaceFont.Family,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
        public static FormattedText Text(string value,Brush brush)
        {return new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,Font,13,brush,1.0);}
        public static Pen Stroke(Brush brush,double size,bool dash=false)
        {
            var p=new Pen(brush,size);
            if(dash)p.DashStyle=new DashStyle(new[]{3.4,2.7},0);
            p.Freeze();return p;
        }
        public static void LineTo(DrawingContext dc,Pen pen,double x,double y,double targetX,double targetY)
        {dc.DrawLine(pen,new Point(x,y),new Point(targetX,targetY));}
        public static void Path(DrawingContext dc,Brush fill,Pen pen,params Point[] p)
        {
            var shape=new StreamGeometry();
            using(var ctx=shape.Open())
            {
                ctx.BeginFigure(p[0],fill!=null,fill!=null);
                for(int i=1;i<p.Length;i++)ctx.LineTo(p[i],true,false);
            }
            dc.DrawGeometry(fill,pen,shape);
        }
    }

    sealed class Horizon : FrameworkElement
    {
        static readonly Pen Border=Graphics.Stroke(Graphics.Ring,1.3), Mark=Graphics.Stroke(Graphics.Grey,1.25),
            Earth=Graphics.Stroke(Graphics.Muted,2.5), Wings=Graphics.Stroke(Graphics.Ink,3.5);
        static readonly Brush Shadow=Graphics.Color("#170A1007");
        static readonly Brush Bezel=new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#FEFEF8"),
            (Color)ColorConverter.ConvertFromString("#DDE1D1"),90);
        double? roll,pitch;
        bool fresh;

        public void Set(double? r,double? p,bool current)
        {
            if(roll==r && pitch==p && fresh==current)return;
            roll=r;pitch=p;fresh=current;InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double r=Math.Min(132,Math.Min(ActualWidth,ActualHeight)*.43);
            if(r<5)return;
            var c=new Point(ActualWidth/2,ActualHeight/2);
            dc.DrawEllipse(Shadow,null,new Point(c.X,c.Y+4),r+7,r+7);
            dc.DrawEllipse(Bezel,null,c,r+7,r+7);
            if(!fresh)dc.PushOpacity(.52);
            dc.PushClip(new EllipseGeometry(c,r,r));
            dc.DrawEllipse(Graphics.Sky,null,c,r,r);
            dc.PushTransform(new RotateTransform(-(roll??0),c.X,c.Y));
            double y=c.Y+Math.Max(-r*.8,Math.Min(r*.8,(pitch??0)*r/48));
            dc.DrawRectangle(Graphics.Ground,null,new Rect(c.X-2*r,y,4*r,3*r));
            Graphics.LineTo(dc,Earth,c.X-2*r,y,c.X+2*r,y);
            for(int i=-4;i<=4;i++)
            {
                if(i==0)continue;
                double row=y+i*r*.15,l=r*(i%2==0?.19:.11);
                Graphics.LineTo(dc,Mark,c.X-l,row,c.X+l,row);
            }
            dc.Pop();dc.Pop();
            dc.DrawEllipse(null,Border,c,r,r);
            Graphics.Path(dc,Graphics.Lime,Mark,new Point(c.X-6,c.Y-r+6),new Point(c.X+6,c.Y-r+6),new Point(c.X,c.Y-r+18));
            double wing=r*.40,elbow=r*.12;
            Graphics.Path(dc,null,Wings,new Point(c.X-wing,c.Y),new Point(c.X-elbow,c.Y),
                new Point(c.X,c.Y+elbow*.82),new Point(c.X+elbow,c.Y),new Point(c.X+wing,c.Y));
            if(!fresh)dc.Pop();
        }
    }

    sealed class Plot : FrameworkElement
    {
        static readonly Pen GridPen=Graphics.Stroke(Graphics.Line,1), APen=Graphics.Stroke(Graphics.Ink,2),
            BPen=Graphics.Stroke(Graphics.Grey,2,true), CursorPen=Graphics.Stroke(Graphics.Ring,1);
        readonly List<Sample>[] series={new List<Sample>(),new List<Sample>()};
        LinkData[] data;
        long now, span;
        long? cursor;
        bool split, bottom;
        public Metric Metric;
        public Action<long?> Hover;

        public void Draw(LinkData[] input,long end,int seconds,bool separated,bool axis,long? at)
        {data=input;now=end;span=seconds*1000;split=separated;bottom=axis;cursor=at;InvalidateVisual();}

        protected override void OnMouseMove(MouseEventArgs e)
        {
            double x=e.GetPosition(this).X;
            if(Hover!=null && ActualWidth>68)
                Hover(x<54?(long?)null:now-span+(long)((Math.Min(x,ActualWidth-12)-54)*span/(ActualWidth-66)));
        }

        protected override void OnMouseLeave(MouseEventArgs e) {if(Hover!=null)Hover(null);}

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,ActualWidth,ActualHeight));
            const double left=54,top=12;
            double width=ActualWidth-left-12,height=ActualHeight-top-(bottom?32:15);
            if (width < 25 || height < 12) return;
            long start=now-span;
            double lo=double.PositiveInfinity,hi=double.NegativeInfinity;
            for(int link=0;link<2;link++)
            {
                series[link].Clear();
                if (data != null) data[link].Range(Metric,start,now,series[link],(int)width);
                foreach(var p in series[link]){lo=Math.Min(lo,p.Value);hi=Math.Max(hi,p.Value);}
            }
            bool empty=double.IsInfinity(lo);
            if (Metric == Metric.Yaw) {lo = 0; hi = 360;}
            else if (!empty)
            {
                if(hi-lo<.02){lo-=.05;hi+=.05;}
                double scale=Math.Pow(10,Math.Floor(Math.Log10((hi-lo)/2)));
                lo=Math.Floor(lo/scale)*scale;hi=Math.Ceiling(hi/scale)*scale;
            }
            bool radio=Metric==Metric.Rssi||Metric==Metric.RemoteRssi;
            if (split || radio)
            {
                double divider = Math.Min(17, height / 5);
                double laneHeight = (height - divider) / 2;
                var first = radio ? LaneScale(series[0]) : new[] { lo, hi };
                var second = radio ? LaneScale(series[1]) : new[] { lo, hi };
                Lane(dc, start, left, top, width, laneHeight, first[0], first[1], 0);
                Lane(dc, start, left, top + laneHeight + divider, width, laneHeight, second[0], second[1], 1);
            }
            else Lane(dc,start,left,top,width,height,lo,hi,-1);

            if(bottom) for(int i=0;i<4;i++)
            {
                var tick=Graphics.Text(i==3?"0 s":("−"+(span*(3-i)/3000)+" s"),Graphics.Muted);
                double x=left+width*i/3-(i==0?0:i==3?tick.Width:tick.Width/2);
                dc.DrawText(tick,new Point(x,top+height+5));
            }
            if(!cursor.HasValue||cursor.Value<start||cursor.Value>now||empty)return;
            double xx=left+width*(cursor.Value-start)/span;
            Graphics.LineTo(dc,CursorPen,xx,top,xx,top+height);
            var labels=new string[2];
            for(int s=0;s<2;s++)
            {
                Sample? best=null;long distance=1100;
                foreach(var p in series[s])
                {
                    long gap=Math.Abs(p.At-cursor.Value);
                    if(gap<distance){best=p;distance=gap;}
                }
                labels[s]=Engine.Names[s]+"  "+(best.HasValue?Format(best.Value.Value):"—");
            }
            var text=Graphics.Text(labels[0]+"     "+labels[1],Graphics.Ink);
            double labelLeft=Math.Max(left,Math.Min(left+width-text.Width-13,xx+9));
            dc.DrawRoundedRectangle(Brushes.White,GridPen,new Rect(labelLeft,top,text.Width+12,22),6,6);
            dc.DrawText(text,new Point(labelLeft+6,top+2));
        }

        static double[] LaneScale(List<Sample> samples)
        {
            if(samples.Count==0)return new[]{0.0,255.0};
            double low=255,high=0;
            foreach(var sample in samples){low=Math.Min(low,sample.Value);high=Math.Max(high,sample.Value);}
            return new[]{Math.Max(0,Math.Floor(low/5)*5-5),Math.Min(255,Math.Ceiling(high/5)*5+5)};
        }

        static string Format(double value) {return value.ToString("0.###",CultureInfo.InvariantCulture);}

        void Lane(DrawingContext dc,long start,double left,double top,double width,double height,double lo,double hi,int lane)
        {
            for(int i=0;i<=3;i++) Graphics.LineTo(dc,GridPen,left+width*i/3,top,left+width*i/3,top+height);
            bool empty = lane < 0 ? series[0].Count + series[1].Count == 0 : series[lane].Count == 0;
            if (lane >= 0)
            {
                var link = Graphics.Text(Engine.Names[lane], Graphics.Muted);
                dc.DrawText(link, new Point(left + 6, top + 3));
            }
            if (empty)
            {
                Graphics.LineTo(dc, GridPen, left, top, left + width, top);
                Graphics.LineTo(dc, GridPen, left, top + height, left + width, top + height);
                var notice = Graphics.Text("暂无数据", Graphics.Muted);
                dc.DrawText(notice, new Point(left + (width - notice.Width) / 2, top + (height - notice.Height) / 2));
                return;
            }
            int labels = height >= 58 ? 3 : height >= 34 ? 2 : 1;
            for (int i = 0; i < labels; i++)
            {
                double ratio = labels == 1 ? 0.5 : (double)i / (labels - 1);
                double y = top + height * ratio;
                Graphics.LineTo(dc,GridPen,left,y,left+width,y);
                var ticker = Graphics.Text(Format(hi - (hi - lo) * ratio), Graphics.Muted);
                double labelTop = Math.Max(top, Math.Min(top + height - ticker.Height, y - ticker.Height / 2));
                dc.DrawText(ticker, new Point(left - ticker.Width - 7, labelTop));
            }
            dc.PushClip(new RectangleGeometry(new Rect(left,top-2,width,height+4)));
            for(int s=0;s<2;s++)
            {
                if(lane>=0 && s!=lane)continue;
                var previous=default(Sample);
                var path=new StreamGeometry();
                var points=series[s];
                long gapLimit=2200;
                if(Metric<=Metric.Mz||Metric>=Metric.RawAx)
                {
                    long step=2200;
                    for(int k=1;k<points.Count;k++)
                    {
                        long interval=points[k].At-points[k-1].At;
                        if(interval>5)step=Math.Min(step,interval);
                    }
                    gapLimit=Math.Min(4000,Math.Max(420,step*4));
                }
                var pen=s==0?APen:BPen;
                using(var ctx=path.Open())
                {
                    bool first=true;
                    foreach(var p in series[s])
                    {
                        var xy=new Point(left+(p.At-start)*width/span,top+height*(hi-p.Value)/(hi-lo));
                        if(first||p.Segment!=previous.Segment||p.At-previous.At>gapLimit||
                           (Metric==Metric.Yaw && Math.Abs(previous.Value-p.Value)>180))
                        {ctx.BeginFigure(xy,false,false);dc.DrawEllipse(pen.Brush,null,xy,1.5,1.5);}
                        else ctx.LineTo(xy,true,false);
                        first=false; previous=p;
                    }
                }
                dc.DrawGeometry(null,pen,path);
            }
            dc.Pop();
        }
    }
}
