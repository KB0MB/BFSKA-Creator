using System;
using System.Drawing;
using System.Windows.Forms;

namespace BfskaCreator.UI
{
    public sealed class ProgressMeter : Control
    {
        readonly Timer timer=new Timer{Interval=40};
        int value,maximum=100,phase;
        ProgressBarStyle style;
        public int Maximum{get{return maximum;}set{maximum=Math.Max(1,value);Invalidate();}}
        public int Value{get{return value;}set{this.value=value;Invalidate();}}
        public ProgressBarStyle Style{get{return style;}set{style=value;timer.Enabled=style==ProgressBarStyle.Marquee;Invalidate();}}
        public ProgressMeter(){DoubleBuffered=true;timer.Tick+=(s,e)=>{phase=(phase+5)%Math.Max(1,Width);Invalidate();};}
        protected override void OnPaint(PaintEventArgs e){
            e.Graphics.Clear(Theme.Background);
            var track=new Rectangle(0,Math.Max(0,(Height-5)/2),Width,5);
            using(var brush=new SolidBrush(Theme.Field))e.Graphics.FillRectangle(brush,track);
            using(var brush=new SolidBrush(Theme.Accent)){
                if(style==ProgressBarStyle.Marquee)e.Graphics.FillRectangle(brush,phase,track.Y,Math.Min(Width-phase,Math.Max(10,Width/4)),track.Height);
                else e.Graphics.FillRectangle(brush,0,track.Y,(int)(Width*Math.Min(1,(double)value/maximum)),track.Height);
            }
        }
        protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
    }
}
