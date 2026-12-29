using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

// Compiled together with the sources of one version by run.py. Drives the real windows of that version
// through reflection, so the same file fits every release. The last line of the log is the result.
//   Eval.exe <data folder> <log> setup [cancel after s]
//   Eval.exe <data folder> <log> open [slow-display | pause | uninstall | quit | drop:<ms> | drop-close:<ms> | cancel:<ms>]
//   Eval.exe <data folder> <log> stop
static class Eval {
    const BindingFlags Any=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    static readonly Stopwatch clock=Stopwatch.StartNew();
    static readonly SortedDictionary<string,object> result=new SortedDictionary<string,object>();
    static string adb;
    static StreamWriter output;
    static double Now {get{return Math.Round(clock.Elapsed.TotalSeconds,1);}}
    static void Log(string text){lock(output)output.WriteLine("{0,6:0.0}s {1}",Now,text.Replace("\n"," | ").Replace("\r",""));}
    static void Set(string key,object value){lock(result)result[key]=value;Log(key+" = "+value);}

    [STAThread] static int Main(string[] args){
        // Before anything touches Bootstrap, which reads its folder once.
        Environment.SetEnvironmentVariable("ROBOLITE_EVAL",args[0]);
        // Not the console: ADB would inherit it and keep it open.
        output=new StreamWriter(args[1],false,new UTF8Encoding(false)){AutoFlush=true};
        try{
            if(args[2]=="stop")StopAll(args[0]);else Start(args[2],args.Length>3?args[3]:"");
        }catch(Exception ex){Log(ex.ToString());lock(output)output.WriteLine("BROKEN");}
        return 0;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Start(string mode,string fault){
        Thread.CurrentThread.CurrentUICulture=new System.Globalization.CultureInfo("de-AT");
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        adb=Path.Combine(Bootstrap.Root,"platform-tools","adb.exe");
        if(mode=="setup")RunSetup(fault);else RunOpen(fault);
        var json=new System.Web.Script.Serialization.JavaScriptSerializer();
        lock(result)lock(output)output.WriteLine("RESULT "+json.Serialize(result));
        Environment.Exit(0);
    }

    // ---- First setup, clicked through like a user would ----
    static void RunSetup(string cancel){
        double cancelAt=cancel==""?-1:Double.Parse(cancel,System.Globalization.CultureInfo.InvariantCulture);
        var ctor=typeof(Setup).GetConstructors(Any)[0];
        var form=(Setup)ctor.Invoke(new object[ctor.GetParameters().Length]);
        Func<string,object> field=name=>typeof(Setup).GetField(name,Any).GetValue(form);
        form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-4000,-4000);form.ShowInTaskbar=false;
        var next=(Button)field("next");
        bool confirmed=false,cancelled=false;
        double lastChange=0,quiet=0;string shown="";
        var timer=new System.Windows.Forms.Timer{Interval=100};
        timer.Tick+=(s,e)=>{
            foreach(var dialog in new List<Form>(Forms())){
                if(dialog==form || dialog.IsDisposed)continue;
                foreach(var box in Find<CheckBox>(dialog))if(!box.Checked){
                    box.Checked=true;Log("licence accepted");dialog.DialogResult=DialogResult.OK;return;
                }
            }
            string step=field("step").ToString(),text=((Label)field("caption")).Text+" / "+((Label)field("prompt")).Text;
            // The longest time in which the user saw nothing move.
            var meter=(ProgressBar)field("meter");string state=step+text+meter.Value;
            if(state!=shown){shown=state;lastChange=clock.Elapsed.TotalSeconds;}
            if(step=="Wait")quiet=Math.Max(quiet,clock.Elapsed.TotalSeconds-lastChange);
            if(step=="Confirm" && !confirmed && next.Enabled){confirmed=true;Log("confirm");next.PerformClick();}
            if(step=="Wait" && cancelAt>=0 && !cancelled && Now>cancelAt){cancelled=true;Set("cancelled",true);next.PerformClick();}
            if((bool)field("working"))return; // It still cleans up and refuses to close.
            if(step=="Ready" || cancelled && step=="Review"){
                timer.Stop();
                Set("ready",step=="Ready");Set("seconds",Now);Set("quiet",Math.Round(quiet,1));
                Set("message",((Label)field("notice")).Text);
                form.Close();
            }else if(step=="Review" && confirmed || Now>400){
                timer.Stop();Set("ready",false);Set("seconds",Now);Set("message",text+" / "+((Label)field("notice")).Text);form.Close();
            }
        };
        form.Shown+=(s,e)=>{((Button)field("manusa")).PerformClick();timer.Start();next.PerformClick();};
        Application.Run(form);
        Set("closed",Now);
    }

    // ---- Opening the app through its shortcut ----
    static void RunOpen(string fault){
        var ended=new ManualResetEvent(false);
        new Thread(()=>{while(true){Thread.Sleep(200);Dialog();}}){IsBackground=true}.Start();
        int at=fault.Contains(":")?Int32.Parse(fault.Split(':')[1]):0;
        if(fault.StartsWith("cancel")){
            var timer=new System.Windows.Forms.Timer{Interval=at};
            timer.Tick+=(s,e)=>{timer.Stop();foreach(var form in new List<Form>(Forms())){Log("cancel "+form.GetType().Name);form.Close();}};
            timer.Start();
        }
        Set("window",-1);Set("app",-1);
        // Only a fresh emulator proves that the session was saved.
        foreach(var p in Process.GetProcessesByName("qemu-system-x86_64").Concat(Process.GetProcessesByName("qemu-system-x86_64-headless")))
            using(p)if(Inside(p,Bootstrap.Root))Set("left running",true);
        var user=new Thread(()=>{try{User(fault,at,ended);}catch(Exception ex){
            // Without a user the run would only look like a hang of the app.
            Log(ex.ToString());lock(output)output.WriteLine("BROKEN");
        }}){IsBackground=true};
        user.Start();
        AppWindow.RunShortcut(Bootstrap.Name,Manusa.Package,Manusa.Title);
        ended.Set();
        Set("closed",Now);
    }
    static void User(string fault,int at,ManualResetEvent ended){
        // A drop at 0-999 ms counts from the start of scrcpy, a later one from the visible app.
        bool early=fault.StartsWith("drop") && at<1000,late=fault.StartsWith("drop") && !early;
        while(Window()==IntPtr.Zero){
            if(early && Mirrors().Count>0)break;
            if(ended.WaitOne(20))return;
        }
        if(late)while(!OnScreen())if(ended.WaitOne(200))return;
        if(early || late){
            if(late)Note();
            Thread.Sleep(at);
            var before=Mirrors();
            Set("armed",Run("reconnect").Contains("reconnecting"));
            if(fault.StartsWith("drop-close")){
                // Whatever the user can see now: the frozen window or the notice about reconnecting.
                Thread.Sleep(150);Close(ended);return;
            }
            while(Mirrors().Exists(before.Contains)){
                if(ended.WaitOne(50))return;
                if(Now>60){Set("armed",false);break;}
            }
            Set("window lost",Now);
        }
        while(Window()==IntPtr.Zero)if(ended.WaitOne(50))return;
        Set("window",Now);
        // On a slow start the app may take its time. After 45 s a user has given up on an empty window.
        double from=Now;
        while(Now<from+45 && !(OnScreen() && Window()!=IntPtr.Zero))if(ended.WaitOne(200))return;
        if(OnScreen())Set("app",Now);
        Set("boot",Shell("cat /proc/sys/kernel/random/boot_id"));
        if(!late)Note();
        Set("fired",Shell("getprop debug.fault")=="done");
        if(fault=="slow-display")Background(SlowDisplay);
        if(fault=="pause")Background(Pause);
        if(fault=="uninstall"){Shell("pm uninstall -k "+Manusa.Package);Shell("sync");}
        ended.WaitOne(3000);
        if(fault=="quit"){
            Shell("am force-stop "+Manusa.Package);
            Set("closes itself",ended.WaitOne(20000));
        }
        Close(ended);
    }
    // Proves later which state was saved. An old session would bring back the old value.
    static void Note(){
        string note=Guid.NewGuid().ToString("N");
        Set("found",Shell("getprop debug.eval"));
        Shell("setprop debug.eval "+note);
        string left=Shell("getprop debug.eval");
        if(left!=note)Set("harness","The note could not be written.");
        Set("left",left);
    }
    static IntPtr Notice(){
        for(var h=IntPtr.Zero;(h=FindWindowEx(IntPtr.Zero,h,null,Manusa.Title))!=IntPtr.Zero;){
            int id;GetWindowThreadProcessId(h,out id);
            if(id==Process.GetCurrentProcess().Id && IsWindowVisible(h))return h;
        }
        return IntPtr.Zero;
    }
    // One click on X must be enough.
    static void Close(ManualResetEvent ended){
        IntPtr window;
        while((window=Window())==IntPtr.Zero && (window=Notice())==IntPtr.Zero)if(ended.WaitOne(20))return;
        Set("closing",Now);
        bool notice=window==Notice();Set("closed the notice",notice);
        var before=Mirrors();
        // SC_CLOSE is a click on X. Task Manager sends WM_CLOSE, which the notice must understand, too.
        PostMessage(window,notice?0x10:0x112,notice?IntPtr.Zero:(IntPtr)0xF060,IntPtr.Zero);
        while(!ended.WaitOne(100))if(Mirrors().Exists(id=>!before.Contains(id))){
            Set("reopened",true);
            while(Window()==IntPtr.Zero)if(ended.WaitOne(100))return;
            PostMessage(Window(),0x112,(IntPtr)0xF060,IntPtr.Zero);
            ended.WaitOne();
        }
    }

    // ---- Faults inside Android. They wait there and act at the next start. ----
    // Android takes 3 s longer to create the display. Happens when it is read from disk after a PC restart.
    const string SlowDisplay=
        "S=com.genymobile.scrcpy.Server\nwhile pgrep -f $S >/dev/null; do sleep 0.2; done\n"+
        "P=$(pgrep -f 'media.swcodec|mediaserver|media.c2|media.codec')\nwhile ! pgrep -f $S >/dev/null; do sleep 0.02; done\n"+
        "kill -STOP $P; sleep 3; kill -CONT $P; setprop debug.fault done\n";
    // Android does not answer for 20 s after the session was resumed.
    const string Pause=
        "L=$(date +%s)\nwhile true; do sleep 0.05; N=$(date +%s); [ $((N-L)) -gt 2 ] && break; L=$N; done\n"+
        "P=$(pgrep -x adbd); kill -STOP $P; sleep 20; kill -CONT $P; setprop debug.fault done\n";
    static void Background(string script){
        Shell("setprop debug.fault waiting");
        string text=Convert.ToBase64String(Encoding.ASCII.GetBytes(script));
        Shell("echo "+text+" | base64 -d > /data/local/tmp/eval.sh; su 0 setsid sh /data/local/tmp/eval.sh >/dev/null 2>&1 </dev/null & sleep 1");
        Set("armed",Shell("pgrep -f eval.sh")!="");
    }

    // ---- What is on the screen ----
    static bool OnScreen(){
        int display=0;
        foreach(var line in Shell("dumpsys activity activities").Split('\n')){
            var m=Regex.Match(line,@"^Display #(\d+)");
            if(m.Success)display=Int32.Parse(m.Groups[1].Value);
            if(display>0 && line.Contains("ResumedActivity=") && line.Contains(Manusa.Package+"/"))return true;
        }
        return false;
    }
    static List<int> Mirrors(){
        var found=new List<int>();
        foreach(var p in Process.GetProcessesByName("scrcpy"))using(p)if(Inside(p,Bootstrap.Root))found.Add(p.Id);
        return found;
    }
    static IntPtr Window(){
        var mirrors=Mirrors();
        for(var h=IntPtr.Zero;(h=FindWindowEx(IntPtr.Zero,h,null,Manusa.Title))!=IntPtr.Zero;){
            int id;GetWindowThreadProcessId(h,out id);
            if(mirrors.Contains(id) && IsWindowVisible(h))return h;
        }
        return IntPtr.Zero;
    }
    static void Dialog(){
        for(var h=IntPtr.Zero;(h=FindWindowEx(IntPtr.Zero,h,"#32770",null))!=IntPtr.Zero;){
            int id;GetWindowThreadProcessId(h,out id);
            if(id!=Process.GetCurrentProcess().Id)continue;
            var text=new StringBuilder(1000);
            for(var c=IntPtr.Zero;(c=FindWindowEx(h,c,"Static",null))!=IntPtr.Zero;)if(GetWindowText(c,text,1000)>0)break;
            Set("message",text.ToString().Replace("\r\n"," ").Replace("\n"," "));Set("message after",Now);
            SendMessage(h,0x10,IntPtr.Zero,IntPtr.Zero);
        }
    }
    static List<Form> Forms(){var all=new List<Form>();foreach(Form f in Application.OpenForms)all.Add(f);return all;}
    static IEnumerable<T> Find<T>(Control parent) where T:Control{
        foreach(Control c in parent.Controls){
            if(c is T)yield return (T)c;
            foreach(var x in Find<T>(c))yield return x;
        }
    }

    static string Shell(string command){return Run("shell \""+command+"\"");}
    static string Run(string args){
        try{
            using(var p=Process.Start(new ProcessStartInfo(adb,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true})){
                var answer=p.StandardOutput.ReadToEndAsync();
                if(p.WaitForExit(6000) && answer.Wait(1000))return answer.Result.Trim();
                try{p.Kill();}catch(InvalidOperationException){}
            }
        }catch(System.ComponentModel.Win32Exception){}
        return "";
    }
    static bool Inside(Process p,string folder){
        try{
            var main=p.MainModule; // null while a process is just starting
            return main!=null && main.FileName.StartsWith(folder+"\\",StringComparison.OrdinalIgnoreCase);
        }
        catch(InvalidOperationException){return false;}
        catch(System.ComponentModel.Win32Exception){return false;}
    }
    // Only processes started from this data folder, never those of an installed Robo-Lite.
    static void StopAll(string folder){
        foreach(var name in new[]{"scrcpy","emulator","qemu-system-x86_64","qemu-system-x86_64-headless","adb"})
            foreach(var p in Process.GetProcessesByName(name))using(p)if(Inside(p,folder))
                try{p.Kill();p.WaitForExit(5000);}
                catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    }

    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string type,string title);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder text,int length);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window,out int process);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,int message,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window,int message,IntPtr w,IntPtr l);
}
