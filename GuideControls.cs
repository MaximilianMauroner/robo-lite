using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// A single keyboard- and touch-accessible action, including its whole label.
sealed class EsatButton : Button {
    bool over,down;
    public EsatButton(){DoubleBuffered=true;}
    protected override void OnMouseEnter(EventArgs e){over=true;base.OnMouseEnter(e);Invalidate();}
    protected override void OnMouseLeave(EventArgs e){over=down=false;base.OnMouseLeave(e);Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){down=true;base.OnMouseDown(e);Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){down=false;base.OnMouseUp(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        if(SystemInformation.HighContrast){base.OnPaint(e);return;}
        var g=e.Graphics;
        g.Clear(Parent.BackColor);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        float scale=Height/104f;
        g.ScaleTransform(scale,scale);
        float w=Width/scale;
        using(var path=new GraphicsPath()){
            path.AddArc(0,0,24,24,180,90);path.AddArc(w-24,0,24,24,270,90);
            path.AddArc(w-24,80,24,24,0,90);path.AddArc(0,80,24,24,90,90);path.CloseFigure();
            using(var fill=new SolidBrush(down?Color.FromArgb(0,74,70):over?Color.FromArgb(0,118,108):BackColor))
                g.FillPath(fill,path);
        }
        bool compact=w<350;
        float left=compact?16:82;
        using(var pen=new Pen(Color.White,2.4f)){
            pen.LineJoin=LineJoin.Round;pen.StartCap=pen.EndCap=LineCap.Round;
            if(!compact){
                g.DrawLines(pen,new[]{new Point(24,73),new Point(24,31),new Point(60,31),new Point(60,73)});
                g.DrawLine(pen,42,32,42,72);
                g.DrawLine(pen,36,49,36,55);g.DrawLine(pen,48,49,48,55);
                g.DrawLine(pen,20,73,64,73);
            }
            g.DrawLine(pen,w-47,52,w-24,52);
            g.DrawLines(pen,new[]{new PointF(w-33,43),new PointF(w-24,52),new PointF(w-33,61)});
        }
        g.ResetTransform();
        int x=(int)(left*scale),width=Width-x-(int)(57*scale);
        var flags=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
        using(var heading=new Font("Segoe UI",compact?12:15,FontStyle.Bold))
        using(var label=new Font("Segoe UI Semibold",11)){
            TextRenderer.DrawText(g,Manusa.Title,heading,new Rectangle(x,(int)(20*scale),width,(int)(36*scale)),ForeColor,flags);
            TextRenderer.DrawText(g,Text.EndsWith("öffnen")?"Öffnen":"Einrichten",label,new Rectangle(x,(int)(53*scale),width,(int)(31*scale)),Color.FromArgb(204,247,237),flags);
        }
        if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(8,8,Width-16,Height-16),ForeColor,BackColor);
    }
}

sealed class LaunchSteps : Control {
    int current;
    public LaunchSteps(){DoubleBuffered=true;AccessibleRole=AccessibleRole.ProgressBar;}
    public void SetStep(int step){
        if(current==step)return;
        current=step;AccessibleName="Schritt "+step+" von 3";Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        var names=new[]{"Vorbereiten","Android","Öffnen"};
        var teal=Color.FromArgb(0,104,97);
        for(int i=0;i<3;i++){
            int left=i*Width/3,right=(i+1)*Width/3;
            var fill=i<current?teal:Color.FromArgb(219,232,231);
            using(var brush=new SolidBrush(fill))
                e.Graphics.FillRectangle(brush,left+3,0,right-left-6,Math.Max(4,Height/8));
            var text=(i+1)+"  "+names[i];
            using(var font=new Font("Segoe UI",Width<360?9:10,i+1==current?FontStyle.Bold:FontStyle.Regular))
                TextRenderer.DrawText(e.Graphics,text,font,new Rectangle(left,Height/6,right-left,Height*5/6),
                    i<current?teal:Color.FromArgb(83,103,116),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
        }
    }
}
