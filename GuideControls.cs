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

// What is done, what is happening now and what is still to come. The mark of a running
// task keeps turning, so that a long step never looks frozen.
sealed class TaskList : Control {
    public enum Mark { Open, Running, Done }
    readonly string[] names;
    readonly Mark[] marks;
    readonly Timer turn=new Timer{Interval=60};
    int angle;
    public event Action Tick;
    public TaskList(params string[] tasks){
        names=tasks;marks=new Mark[tasks.Length];
        DoubleBuffered=true;AccessibleRole=AccessibleRole.List;
        turn.Tick+=(s,e)=>{angle=(angle+18)%360;if(Tick!=null)Tick();Invalidate();};
        VisibleChanged+=(s,e)=>turn.Enabled=Visible;
    }
    public int Count {get{return names.Length;}}
    public void Set(int i,string name,Mark mark){
        if(names[i]==name && marks[i]==mark)return;
        names[i]=name;marks[i]=mark;
        var text=new System.Text.StringBuilder();
        for(int k=0;k<names.Length;k++)
            text.Append(names[k]).Append(marks[k]==Mark.Done?": fertig. ":marks[k]==Mark.Running?": läuft gerade. ":": kommt noch. ");
        AccessibleName=text.ToString();Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        var teal=Color.FromArgb(0,104,97);
        float row=Height/(float)names.Length,d=row*.56f;
        for(int i=0;i<names.Length;i++){
            float y=i*row+(row-d)/2,x=2;
            if(marks[i]==Mark.Done){
                using(var fill=new SolidBrush(teal))g.FillEllipse(fill,x,y,d,d);
                using(var pen=new Pen(Color.White,d/9){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
                    g.DrawLines(pen,new[]{new PointF(x+d*.27f,y+d*.52f),new PointF(x+d*.44f,y+d*.69f),new PointF(x+d*.74f,y+d*.34f)});
            }else{
                using(var pen=new Pen(Color.FromArgb(205,220,219),d/8))g.DrawEllipse(pen,x+d/16,y+d/16,d-d/8,d-d/8);
                if(marks[i]==Mark.Running)
                    using(var pen=new Pen(teal,d/8){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawArc(pen,x+d/16,y+d/16,d-d/8,d-d/8,angle,100);
            }
            int left=(int)(x+d+row*.32f);
            using(var font=new Font("Segoe UI",12,marks[i]==Mark.Running?FontStyle.Bold:FontStyle.Regular))
                TextRenderer.DrawText(g,names[i],font,new Rectangle(left,(int)(i*row),Width-left,(int)row),
                    marks[i]==Mark.Open?Color.FromArgb(83,103,116):Color.FromArgb(18,43,64),
                    TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }
    }
    protected override void Dispose(bool disposing){if(disposing)turn.Dispose();base.Dispose(disposing);}
}

// Starting from a shortcut has no launcher window. Show progress there too, at once:
// without it, nothing tells the user that the click has worked.
sealed class LaunchNotice : AdaptiveForm {
    readonly LaunchSteps steps=new LaunchSteps();
    readonly Label message=new Label{TextAlign=ContentAlignment.MiddleCenter,UseMnemonic=false};
    readonly Button stop=new Button();
    // Always moving, so that a long step never looks frozen.
    readonly ProgressBar busy=new ProgressBar{Style=ProgressBarStyle.Marquee};
    public event Action Cancelled;
    public LaunchNotice(string name){
        Text=name;BackColor=Color.White;ForeColor=Color.FromArgb(18,43,64);
        Font=new Font("Segoe UI",11);
        MinimizeBox=MaximizeBox=false;FormBorderStyle=FormBorderStyle.FixedSingle;
        Icon=Icon.ExtractAssociatedIcon(typeof(LaunchNotice).Assembly.Location);
        var heading=LabelFor(name,new Font("Segoe UI",17,FontStyle.Bold),ForeColor);
        heading.TextAlign=ContentAlignment.MiddleCenter;
        message.ForeColor=Color.FromArgb(74,96,116);
        page.Controls.Add(steps);page.Controls.Add(busy);page.Controls.Add(message);
        AddButton(stop,"Start abbrechen");
        stop.Click+=(s,e)=>Close();
        Adapt(460,316,560,width=>{
            int x=20,w=width-2*x,y=16;
            int h=Lines(heading,w,36);Box(heading,x,y,w,h);y+=h+14;
            Box(steps,x,y,w,48);y+=60;
            Box(busy,x,y,w,12);y+=20;
            // Room for the longest message, so that the window does not jump.
            h=Lines(message,w,72);Box(message,x,y,w,h);y+=h+10;
            Box(stop,x,y,w,50);
            return y+66;
        });
        FormClosing+=(s,e)=>{
            if(e.CloseReason==CloseReason.WindowsShutDown)return;
            e.Cancel=true;Hide();
            if(Cancelled!=null)Cancelled();
        };
    }
    public void Report(int step,string text){
        steps.SetStep(step);
        if(message.Text!=text){message.Text=text;Arrange();}
    }
    // The app window, an error or the end of the start replaces this notice.
    public void Done(){Hide();}
}
