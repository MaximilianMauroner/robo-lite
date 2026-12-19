using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;

// Coordinates are logical pixels. Windows scales the process when a secondary
// monitor uses a different DPI. Keep a single scrolling page for touch keyboards.
class AdaptiveForm : Form {
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    internal readonly Panel page=new Panel();
    readonly Panel viewport=new Panel{AutoScroll=true,Dock=DockStyle.Fill};
    readonly float scale;
    bool arranging;
    Func<int,int> layout;
    int limit;
    protected int Px(int units){return (int)Math.Round(units*scale);}
    internal void Box(Control c,int x,int y,int w,int h){
        c.SetBounds(Px(x),Px(y),Px(w),Px(h));
    }
    internal int Lines(Control c,int width,int minimum){
        var size=TextRenderer.MeasureText(c.Text,c.Font,new Size(Px(width),Int32.MaxValue),
            TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl);
        return Math.Max(minimum,(int)Math.Ceiling(size.Height/scale)+4);
    }
    internal AdaptiveForm(){
        AutoScaleMode=AutoScaleMode.None;
        using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;
        StartPosition=FormStartPosition.CenterScreen;
        Controls.Add(viewport);
        viewport.Controls.Add(page);
        viewport.SizeChanged+=(s,e)=>Arrange();
        Shown+=(s,e)=>Arrange();
    }
    public void Adapt(int width,int height,int maxWidth,Func<int,int> arrange){
        limit=maxWidth;layout=arrange;
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        MinimumSize=new Size(Math.Min(Px(310),area.Width),Math.Min(Px(260),area.Height));
        ClientSize=new Size(Math.Min(Px(width),area.Width-Px(32)),Math.Min(Px(height),area.Height-Px(64)));
        Arrange();
    }
    protected override void WndProc(ref Message m){
        base.WndProc(ref m);
        if(m.Msg==0x007E && IsHandleCreated && Visible){ // WM_DISPLAYCHANGE, including tablet rotation
            BeginInvoke((Action)(()=>{
                if(IsDisposed || WindowState!=FormWindowState.Normal)return;
                var area=Screen.FromControl(this).WorkingArea;
                if(!area.Contains(Bounds)){
                    Size=new Size(Math.Min(Width,area.Width),Math.Min(Height,area.Height));
                    Location=new Point(Math.Max(area.Left,Math.Min(Left,area.Right-Width)),
                                       Math.Max(area.Top,Math.Min(Top,area.Bottom-Height)));
                }
                Arrange();
            }));
        }
    }
    protected void Arrange(){
        if(arranging || layout==null || viewport.Width==0)return;
        arranging=true;
        page.SuspendLayout();
        try{
            int available=viewport.Width;
            int width=Math.Min(limit,(int)(available/scale));
            int height=layout(width);
            if(Px(height)>viewport.Height){
                available-=SystemInformation.VerticalScrollBarWidth;
                width=Math.Min(limit,(int)(available/scale));
                height=layout(width);
            }
            int top=Math.Max(0,(viewport.Height-Px(height))/2);
            page.SetBounds(Math.Max(0,(available-Px(width))/2),top+viewport.AutoScrollPosition.Y,Px(width),Px(height));
            viewport.AutoScrollMinSize=new Size(0,Px(height));
        }finally{page.ResumeLayout();arranging=false;}
    }
    protected Panel Input(TextBox edit,string text,string label){
        var border=new Panel{BackColor=Color.FromArgb(177,197,202)};
        var fill=new Panel{BackColor=Color.White,Dock=DockStyle.Fill};
        border.Padding=new Padding(Px(1));
        border.Controls.Add(fill);fill.Controls.Add(edit);
        edit.BorderStyle=BorderStyle.None;edit.ForeColor=ForeColor;edit.AccessibleName=label;edit.Text=text;
        fill.Resize+=(s,e)=>edit.SetBounds(Px(12),(fill.Height-edit.PreferredHeight)/2,Math.Max(1,fill.Width-Px(24)),edit.PreferredHeight);
        edit.Enter+=(s,e)=>border.BackColor=Color.FromArgb(0,104,97);
        edit.Leave+=(s,e)=>border.BackColor=Color.FromArgb(177,197,202);
        fill.Click+=(s,e)=>edit.Focus();
        page.Controls.Add(border);
        return border;
    }
    protected void AddButton(Button b,string text,bool primary=false){
        b.Text=text;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
        b.Cursor=Cursors.Hand;b.AutoEllipsis=true;
        var teal=Color.FromArgb(0,104,97);
        b.BackColor=primary?teal:Color.FromArgb(230,244,241);
        b.ForeColor=primary?Color.White:teal;
        b.Font=new Font("Segoe UI Semibold",10.5f);
        if(primary)b.EnabledChanged+=(s,e)=>b.BackColor=b.Enabled?teal:Color.FromArgb(222,231,236);
        page.Controls.Add(b);
    }
    protected Label LabelFor(string text,Font font,Color color){
        var l=new Label{Text=text,Font=font,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
        page.Controls.Add(l);return l;
    }
}
