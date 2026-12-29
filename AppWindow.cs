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

sealed class AppWindow {
    readonly string target,package,title;
    AndroidSession session;
    readonly CancellationTokenSource cancel=new CancellationTokenSource();
    readonly Form owner;
    readonly WorkProgress work;
    IntPtr mirror;
    bool endedInAndroid;
    public int Step {get;private set;}
    public bool Closing {get;private set;}

    public AppWindow(string device,string id,string name,AndroidSession installed=null,
                     Form owner=null,Action<string,string,int> progress=null){
        target=device;package=id;title=name;session=installed;
        this.owner=owner;
        work=new WorkProgress(progress??delegate{});
    }
    public void Cancel(){
        cancel.Cancel();work.Stop();
        // Someone who opens the app again meanwhile waits, as after closing.
        if(session!=null)session.Leave();
    }

    // Shortcuts need a message loop for async callbacks, not another window.
    public static void RunShortcut(string target,string package,string name){
        if(FocusExisting(name))return;
        using(var context=new ApplicationContext())
        using(var notice=new LaunchNotice(name)){
            AppWindow app=null;
            app=new AppWindow(target,package,name,null,notice,(heading,message,percent)=>{
                if(app!=null && !app.Closing)notice.Report(app.Step,message);
            });
            notice.Cancelled+=app.Cancel;
            notice.Report(1,"Alles wird vorbereitet …");
            notice.Show();notice.Update();
            EventHandler start=null;
            start=async(s,e)=>{
                Application.Idle-=start;
                try{await app.Open();}
                finally{context.ExitThread();}
            };
            Application.Idle+=start;
            Application.Run(context);
        }
    }
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam);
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
        if(handle!=IntPtr.Zero)return process.MainWindowTitle==expected?handle:IntPtr.Zero;
        if(Environment.UserInteractive)return IntPtr.Zero;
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
                    var main=process.MainModule; // null while a process is just starting
                    if(main==null || !String.Equals(main.FileName,Bootstrap.WindowExe,StringComparison.OrdinalIgnoreCase))continue;
                    var handle=AppHandle(process,name);
                    if(handle==IntPtr.Zero)continue;
                    if(IsIconic(handle))ShowWindowAsync(handle,9);
                    SetForegroundWindow(handle);
                    return true;
                }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            }
        }
        return false;
    }
    void HideOwner(){
        var notice=owner as LaunchNotice;
        if(notice!=null)notice.Done();
        else if(owner!=null)owner.Hide();
    }
    public async Task Open(){
        try{
            if(!Regex.IsMatch(package,@"\A[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+\z") ||
               !AppTitle.Valid(title))
                throw Errors.Shortcut.Fail();
            Taskbar.RefreshLinks(target,package,title);
            Step=1;
            work.Begin(Step,3,"Alles wird vorbereitet …");
            var progress=work.Reporter(cancel.Token);
            await Task.Run(()=>{
                if(session==null)session=new AndroidSession(target,cancel.Token,progress);
                Bootstrap.PrepareWindow(progress,cancel.Token);
            });
            cancel.Token.ThrowIfCancellationRequested();
            bool warm=session.Serial!=null;
            Step=2;
            bool resume=session.Resumable;
            bool restart=!warm && !resume && Bootstrap.Managed(target);
            work.Begin(Step,3,resume?"Android wird fortgesetzt …":"Android startet …",
                warm?null:resume?"AndroidResume":"AndroidStart",restart?"Diesmal dauert es länger als sonst.":null);
            progress=work.Reporter(cancel.Token);
            await Task.Run(()=>{
                session.Connect(cancel.Token,progress);
                // Without this check a missing app would show an empty Android screen.
                if(!warm)session.Require(package);
            });
            cancel.Token.ThrowIfCancellationRequested();
            work.Complete();
            Step=3;
            work.Begin(Step,3,title+" wird geöffnet …","AppStart");
            await RunWithUpdates();
        }catch(Exception ex){
            if(owner is LaunchNotice)HideOwner();
            if(!cancel.IsCancellationRequested)MessageBox.Show(Errors.Describe(ex).Text,title,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        Closing=true;
        if(session!=null){
            bool saving=session.OwnsEmulator;
            if(saving){
                work.Stop();
                work.Begin(1,1,"Die App wird gespeichert, damit sie nächstes Mal schnell startet.","AndroidStop","Mit × kannst du das Fenster ausblenden.","Wird geschlossen");
                if(endedInAndroid && owner is Setup && !cancel.IsCancellationRequested)owner.Show();
            }
            await Task.Run(()=>session.Dispose());
            if(saving)work.Complete();
        }
        work.Dispose();cancel.Dispose();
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
        if(portrait){
            // Bound the virtual Android display itself, not just the encoded
            // stream. Scale DPI with it to keep Surface touch targets usable.
            if(height>1280){
                density=Math.Max(160,(int)Math.Round(density*1280d/height));
                width=(int)(width*1280d/height)/8*8;
                height=1280;
            }
            width=Math.Max(240,Math.Min(width,height*3/4/8*8));
        }
        return " --new-display="+width+"x"+height+"/"+density+(portrait?"":" --flex-display");
    }
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    static void End(Process process){
        try{process.Kill();}
        catch(InvalidOperationException){} // The user was faster.
        catch(System.ComponentModel.Win32Exception){}
        process.WaitForExit(5000);
    }
    static void AwaitClose(Process process,IntPtr handle){
        while(!process.WaitForExit(100) && IsWindow(handle) && IsWindowVisible(handle)){}
    }
    // Start the app once when scrcpy reports that it did not. Otherwise its window stays empty.
    async Task StartSkipped(Task<int> opened,Task<bool> skipped,Action failed){
        if(!await skipped.ConfigureAwait(false))return;
        int display=await opened.ConfigureAwait(false);
        if(display<=0)return;
        await Task.Run(()=>{
            try{session.Launch(package,display);}
            catch(Exception ex){Debug.WriteLine(ex.Message);failed();}
        }).ConfigureAwait(false);
    }
    async Task ShowApp(bool silent,bool software,bool again=false){
        if(cancel.IsCancellationRequested)return;
        string iconDir=Path.Combine(Bootstrap.Root,"Fenstersymbol");
        Directory.CreateDirectory(iconDir);
        using(var icon=Icon.ExtractAssociatedIcon(typeof(AppWindow).Assembly.Location))
        using(var bitmap=icon.ToBitmap())bitmap.Save(Path.Combine(iconDir,"scrcpy.png"),System.Drawing.Imaging.ImageFormat.Png);
        string display;
        var screen=owner==null?Screen.FromPoint(Cursor.Position):Screen.FromControl(owner);
        using(var g=Graphics.FromHwnd(owner==null?IntPtr.Zero:owner.Handle))display=Display(screen.WorkingArea,g.DpiX,package);
        var ui=SynchronizationContext.Current;
        string args="--serial="+session.Serial+display+
            (silent?" --no-audio":"")+(software?" --hwdec=disabled --render-driver=software":"")+
            " --render-fit=letterbox --max-size=1600 --max-fps="+(package==Manusa.Package?"24":"30")+" --no-vd-system-decorations"+
            " --display-ime-policy=local --no-clipboard-autosync --keep-active"+
            " --window-title=\""+title+"\" --start-app="+package;
        var start=new ProcessStartInfo(Bootstrap.WindowExe,args){
            WorkingDirectory=Path.GetDirectoryName(Bootstrap.WindowExe),UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardError=true,RedirectStandardOutput=true,StandardErrorEncoding=Encoding.UTF8,StandardOutputEncoding=Encoding.UTF8};
        start.EnvironmentVariables["ADB"]=session.AdbPath;
        start.EnvironmentVariables["SCRCPY_ICON_DIR"]=iconDir;
        using(var window=Process.Start(start))
        using(var tree=AndroidSession.Track(window)){
            var opened=new TaskCompletionSource<int>();
            var skipped=new TaskCompletionSource<bool>();
            var timer=Stopwatch.StartNew();
            double lasted=0;
            bool failed=false,dropped=false,closed=false,stuck=false;
            Func<StreamReader,Task<string>> read=stream=>Task.Factory.StartNew(()=>{
                var all=new StringBuilder();
                string line;
                while((line=stream.ReadLine())!=null){
                    all.AppendLine(line);
                    int id=AppLifetime.NewDisplay(line);
                    if(id>0)opened.TrySetResult(id);
                    if(AppLifetime.Skipped(line))skipped.TrySetResult(true);
                    // End it at once instead. Then a click on X is always the user's wish.
                    if(AppLifetime.Dropped(line) && !Volatile.Read(ref closed)){Volatile.Write(ref dropped,true);End(window);}
                }
                return all.ToString();
            },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
            var error=read(window.StandardError);
            var output=read(window.StandardOutput);
            var rescue=StartSkipped(opened.Task,skipped.Task,()=>{
                Thread.Sleep(1000); // A closed window or a lost connection explains the failure better.
                // An empty window helps nobody. Close it, which reports error 49 below.
                if(window.HasExited || Volatile.Read(ref dropped) || Volatile.Read(ref closed))return;
                Volatile.Write(ref failed,true);
                End(window);
            });
            bool visible=false;
            while(!window.HasExited){
                if(!visible){
                    window.Refresh();
                    var handle=AppHandle(window,title);
                    if(handle!=IntPtr.Zero && !cancel.IsCancellationRequested){
                        Taskbar.Window(handle,target,package,title);
                        mirror=handle;
                        work.Complete();visible=true;
                        HideOwner();
                        ShowWindowAsync(handle,3); // SW_MAXIMIZE, retaining the taskbar and Snap
                        SetForegroundWindow(handle);
                    }else if(cancel.IsCancellationRequested || timer.Elapsed.TotalSeconds>(again?55:20)){
                        End(window);
                        break;
                    }
                }
                if(visible){
                    var current=mirror;
                    using(var lifetime=new AppLifetime(session,package,()=>{
                        ui.Post(_=>{
                            if(mirror==current && !window.HasExited)
                                endedInAndroid=PostMessage(current,0x10,IntPtr.Zero,IntPtr.Zero); // WM_CLOSE
                        },null);
                    })){
                        try{
                            await Task.Run(()=>AwaitClose(window,current));
                            Volatile.Write(ref closed,true);
                            lasted=timer.Elapsed.TotalSeconds;
                            // Without a connection scrcpy itself can stay behind.
                            stuck=await Task.Run(()=>!window.WaitForExit(5000));
                            if(stuck)End(window);
                        }
                        finally{mirror=IntPtr.Zero;}
                    }
                    break;
                }
                await Task.Delay(120);
            }
            // Do not start an app while Android is being updated or saved.
            opened.TrySetResult(-1);skipped.TrySetResult(false);
            await rescue;
            // Its ADB helpers can hang and would keep the output below open forever.
            if(tree!=null)tree.Dispose();
            if(cancel.IsCancellationRequested || endedInAndroid)return;
            // Closed in the instant before it was noticed here. scrcpy ends with 0 only for that.
            if(!visible && window.HasExited && window.ExitCode==0)return;
            bool empty=Volatile.Read(ref failed);
            // scrcpy itself reports a lost connection with 2.
            bool lost=visible && !stuck && (Volatile.Read(ref dropped) || window.ExitCode==2);
            if(!visible || lost || empty || !stuck && window.ExitCode!=0){
                await Task.WhenAny(Task.WhenAll(output,error),Task.Delay(3000));
                string log=(output.IsCompleted?output.Result:"")+"\n"+(error.IsCompleted?error.Result:"");
                bool retryAudio=!silent && log.Contains("Could not open audio device");
                bool retryVideo=!software && (log.Contains("D3D11") || log.Contains("renderer"));
                if(!visible && (retryAudio || retryVideo)){
                    await ShowApp(silent || retryAudio,software || retryVideo,again);
                    return;
                }
                // Usually the connection to Android has just dropped. Reconnect and try once more.
                // A later drop of a window that has worked for a while counts as a new one.
                if(lost && (!again || lasted>30) || !visible && !empty && !again){
                    if(lost){
                        work.Begin(Step,3,"Die Verbindung zu Android wird wiederhergestellt …");
                        if(owner!=null)owner.Show();
                    }
                    if(await Task.Run(()=>session.Reachable(cancel.Token))){
                        await ShowApp(silent,software,true);
                        return;
                    }
                    if(cancel.IsCancellationRequested)return;
                }
                try{File.WriteAllText(Path.Combine(Bootstrap.Root,"Fensterfehler.log"),log);}
                catch(IOException){}catch(UnauthorizedAccessException){}
                throw Errors.Window.Fail();
            }
        }
    }
}
