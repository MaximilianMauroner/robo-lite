using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class AppWindow : Form {
    readonly string target,package,title;
    AndroidSession session;
    readonly CancellationTokenSource cancel=new CancellationTokenSource();
    readonly Label state=new Label();
    bool finished;
    readonly WorkProgress work;

    public AppWindow(string device,string id,string name,AndroidSession installed=null){
        target=device; package=id; title=name; session=installed;
        Icon=Icon.ExtractAssociatedIcon(typeof(AppWindow).Assembly.Location);
        Text=name;
        AutoScaleDimensions=new SizeF(96,96);
        AutoScaleMode=AutoScaleMode.Dpi;
        Font=new Font("Segoe UI",10.5f);
        StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false;
        ClientSize=new Size(398,152);
        BackColor=Color.White;
        ForeColor=Color.FromArgb(18,43,64);
        Controls.Add(new PictureBox{Image=Icon.ToBitmap(),Location=new Point(24,28),Size=new Size(36,36),SizeMode=PictureBoxSizeMode.CenterImage});
        Controls.Add(new Label{Text=name,AutoEllipsis=true,Font=new Font("Segoe UI",13,FontStyle.Bold),Location=new Point(76,17),Size=new Size(298,30)});
        state.SetBounds(77,51,305,72);
        state.Text="App wird geöffnet …";
        Controls.Add(state);
        var meter=new ProgressBar{Style=ProgressBarStyle.Marquee,MarqueeAnimationSpeed=28,Location=new Point(24,126),Size=new Size(350,8)};
        Controls.Add(meter);
        work=new WorkProgress((heading,message,percent)=>{
            state.Text=heading+"\n"+message;
            meter.Style=percent<0?ProgressBarStyle.Marquee:ProgressBarStyle.Continuous;
            if(percent>=0)meter.Value=percent;
        });
        FormClosed+=(s,e)=>work.Dispose();
        Shown+=async(s,e)=>await Open();
        FormClosing+=(s,e)=>{if(!finished){e.Cancel=true;work.Stop();state.Text="Wird beendet …";cancel.Cancel();}};
    }
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);
    delegate bool WindowCallback(IntPtr handle,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(int thread,WindowCallback callback,IntPtr data);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr handle,int index);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr handle,StringBuilder text,int length);
    internal static IntPtr AppHandle(Process process,string expected){
        var handle=process.MainWindowHandle;
        // An isolated Windows test desktop has no visible parent. Check the
        // mirror's own WS_VISIBLE flag without accepting a hidden SDL helper.
        if(handle!=IntPtr.Zero || Environment.UserInteractive)return handle;
        foreach(ProcessThread thread in process.Threads){
            EnumThreadWindows(thread.Id,(h,data)=>{
                if((GetWindowLong(h,-16)&0x10000000)==0)return true;
                var text=new StringBuilder(128);
                GetWindowText(h,text,text.Capacity);
                if(text.ToString()!=expected)return true;
                handle=h;
                return false;
            },IntPtr.Zero);
            if(handle!=IntPtr.Zero)break;
        }
        return handle;
    }
    public static bool FocusExisting(string name){
        foreach(var process in Process.GetProcessesByName("scrcpy")){
            using(process){
                try{
                    if(process.MainWindowTitle!=name || !String.Equals(process.MainModule.FileName,Bootstrap.WindowExe,StringComparison.OrdinalIgnoreCase))continue;
                    var handle=process.MainWindowHandle;
                    if(handle==IntPtr.Zero)continue;
                    if(IsIconic(handle))ShowWindowAsync(handle,9);
                    SetForegroundWindow(handle);
                    return true;
                }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            }
        }
        return false;
    }
    async Task Open(){
        try{
            if(!Regex.IsMatch(package,@"\A[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+\z") ||
               !AppTitle.Valid(title))
                throw Errors.Shortcut.Fail();
            work.Begin(1,3,"App-Fenster vorbereiten …");
            var progress=work.Reporter(cancel.Token);
            await Task.Run(()=>{
                if(session==null)session=new AndroidSession(target,cancel.Token);
                Bootstrap.PrepareWindow(progress,cancel.Token);
            });
            cancel.Token.ThrowIfCancellationRequested();
            bool warm=session.Serial!=null;
            work.Begin(2,3,"Android starten …",warm?null:"AndroidStart");
            await Task.Run(()=>session.Connect(cancel.Token));
            cancel.Token.ThrowIfCancellationRequested();
            work.Complete();
            work.Begin(3,3,"App öffnen …","AppStart");
            await RunWithUpdates();
        }catch(Exception ex){
            if(!cancel.IsCancellationRequested)MessageBox.Show(Errors.Describe(ex).Text,title,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        Hide();
        if(session!=null)await Task.Run(()=>session.Dispose());
        cancel.Dispose();finished=true;Close();
    }
    Task RunWithUpdates(){
        return UpdateCheck.Run(target,package,session,cancel.Token,
            ()=>ShowApp(waveOutGetNumDevs()==0,false),
            version=>MessageBox.Show(title+" auf Version "+version+" aktualisieren?",
                "Update verfügbar",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes);
    }
    [DllImport("winmm.dll")] static extern uint waveOutGetNumDevs();
    // Flex display follows the native window. Start in the current orientation
    // and use Windows scaling for touch target sizes, independent of rotation.
    internal static string Display(Rectangle work,float windowsDpi,string id=null){
        int density=Math.Max(160,(int)Math.Round(windowsDpi*160/96));
        int width=Math.Max(240,(int)(work.Width*.84)/8*8);
        int height=Math.Max(240,(int)(work.Height*.84)/8*8);
        // eSAT forces portrait. Flex resize otherwise triggers repeated rotations
        // when the Windows work area is landscape. Scale the fixed canvas instead.
        bool portrait=id==Manusa.Package;
        if(portrait)width=Math.Max(240,Math.Min(width,height*3/4/8*8));
        return " --new-display="+width+"x"+height+"/"+density+(portrait?"":" --flex-display");
    }
    async Task ShowApp(bool silent,bool software){
        string iconDir=Path.Combine(Bootstrap.Root,"Fenstersymbol");
        Directory.CreateDirectory(iconDir);
        using(var bitmap=Icon.ToBitmap())bitmap.Save(Path.Combine(iconDir,"scrcpy.png"),System.Drawing.Imaging.ImageFormat.Png);
        string display;
        using(var g=CreateGraphics())display=Display(Screen.FromControl(this).WorkingArea,g.DpiX,package);
        string args="--serial="+session.Serial+display+
            (silent?" --no-audio":"")+(software?" --hwdec=disabled --render-driver=software":"")+
            " --render-fit=letterbox --max-size=1600 --max-fps=30 --no-vd-system-decorations"+
            " --display-ime-policy=local --no-clipboard-autosync --keep-active"+
            " --window-title=\""+title+"\" --start-app="+package;
        var start=new ProcessStartInfo(Bootstrap.WindowExe,args){
            WorkingDirectory=Path.GetDirectoryName(Bootstrap.WindowExe),UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardError=true,RedirectStandardOutput=true,StandardErrorEncoding=Encoding.UTF8,StandardOutputEncoding=Encoding.UTF8};
        start.EnvironmentVariables["ADB"]=session.AdbPath;
        start.EnvironmentVariables["SCRCPY_ICON_DIR"]=iconDir;
        using(var window=Process.Start(start)){
            var error=window.StandardError.ReadToEndAsync();
            var output=window.StandardOutput.ReadToEndAsync();
            bool visible=false;
            var timer=Stopwatch.StartNew();
            while(!window.HasExited){
                if(!visible){
                    window.Refresh();
                    var handle=AppHandle(window,title);
                    if(handle!=IntPtr.Zero){
                        work.Complete();Hide();visible=true;
                        ShowWindowAsync(handle,3); // SW_MAXIMIZE, retaining the taskbar and Snap
                        SetForegroundWindow(handle);
                    }else if(cancel.IsCancellationRequested || timer.Elapsed.TotalSeconds>55){
                        window.Kill();
                        window.WaitForExit();
                        break;
                    }
                }
                if(visible){await Task.Run(()=>window.WaitForExit());break;}
                await Task.Delay(120);
            }
            if(cancel.IsCancellationRequested)return;
            if(!visible || window.ExitCode!=0){
                string log=(await output)+"\n"+(await error);
                bool retryAudio=!silent && log.Contains("Could not open audio device");
                bool retryVideo=!software && (log.Contains("D3D11") || log.Contains("renderer"));
                if(!visible && (retryAudio || retryVideo)){
                    await ShowApp(silent || retryAudio,software || retryVideo);
                    return;
                }
                try{File.WriteAllText(Path.Combine(Bootstrap.Root,"Fensterfehler.log"),log);}
                catch(IOException){}catch(UnauthorizedAccessException){}
                throw Errors.Window.Fail();
            }
        }
    }
}
