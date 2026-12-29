using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

static class Android {
    public static string Root {
        get {
            foreach(string dir in new[]{Environment.GetEnvironmentVariable("ANDROID_HOME"),
                Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Android","Sdk"),Bootstrap.Root})
                if(!String.IsNullOrEmpty(dir) && Path.IsPathRooted(dir) && File.Exists(Path.Combine(dir,"platform-tools","adb.exe"))) return dir;
            return null;
        }
    }
    public static IEnumerable<string> Profiles(){
        string sdk=Root;
        if(sdk==null || sdk==Bootstrap.Root || !File.Exists(Path.Combine(sdk,"emulator","emulator.exe")))yield break;
        string folder=Environment.GetEnvironmentVariable("ANDROID_AVD_HOME");
        if(String.IsNullOrEmpty(folder)) folder=Path.Combine(Environment.GetEnvironmentVariable("ANDROID_USER_HOME") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".android"),"avd");
        if(!Directory.Exists(folder))yield break;
        foreach(string path in Directory.GetFiles(folder,"*.ini")){
            string name=Path.GetFileNameWithoutExtension(path);
            if(Regex.IsMatch(name,@"\A[A-Za-z0-9_][A-Za-z0-9_.-]*\z"))yield return name;
        }
    }
}

// One session spans APK installation, the app window, and its shutdown.
sealed class AndroidSession : IDisposable {
    readonly string target,root;
    readonly bool managed;
    readonly FileStream lease;
    Process started;
    SafeFileHandle job;
    // Keep the emulator and its QEMU child together, including during early cancellation.
    [StructLayout(LayoutKind.Sequential)]
    struct JobLimits {
        public long ProcessTime,JobTime;
        public uint Flags;
        public UIntPtr MinWorkingSet,MaxWorkingSet;
        public uint ProcessLimit;
        public UIntPtr Affinity;
        public uint Priority,Scheduling;
        public ulong Reads,Writes,Other,BytesRead,BytesWritten,BytesOther;
        public UIntPtr ProcessMemory,JobMemory,PeakProcessMemory,PeakJobMemory;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern SafeFileHandle CreateJobObject(IntPtr attributes,string name);
    [DllImport("kernel32.dll")]
    static extern bool SetInformationJobObject(SafeFileHandle h,int kind,ref JobLimits limits,int length);
    [DllImport("kernel32.dll")]
    static extern bool AssignProcessToJobObject(SafeFileHandle h,IntPtr process);
    // Closing the handle ends the process together with everything it has started.
    internal static SafeFileHandle Track(Process process){
        var limits=new JobLimits{Flags=0x2000}; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        var job=CreateJobObject(IntPtr.Zero,null);
        if(!job.IsInvalid && SetInformationJobObject(job,9,ref limits,Marshal.SizeOf(limits)) &&
            AssignProcessToJobObject(job,process.Handle))return job;
        // Some managed Windows environments disallow nested jobs. Still use graceful shutdown.
        job.Dispose();
        return null;
    }
    string serial;
    public string Serial {get{return serial;}}
    public bool OwnsEmulator {get{return managed && started!=null;}}
    public string Activities(){return Adb("-s "+serial+" shell dumpsys activity activities",3500);}
    public void Launch(string package,int display){
        // "am start -p" cannot find launcher screens and still reports success. Name the screen.
        const string intent=" -a android.intent.action.MAIN -c android.intent.category.LAUNCHER ";
        string answer=Adb("-s "+serial+" shell \"am start --display "+display+intent+"-n $(cmd package resolve-activity --brief"+intent+package+" | tail -n 1) 2>&1\"",30000);
        if(answer.Contains("Error"))throw Errors.Window.Fail();
    }
    public string AdbPath {get{return Path.Combine(root,"platform-tools","adb.exe");}}
    public AndroidSession(string name,CancellationToken cancel=default(CancellationToken),Action<string,int> progress=null){
        target=name;
        managed=Bootstrap.Managed(name);
        root=managed?Bootstrap.Root:Android.Root;
        if(root==null || !File.Exists(AdbPath))throw Errors.Tools.Fail();
        if(name.StartsWith("127.0.0.1:",StringComparison.Ordinal)){
            ushort port;
            if(!UInt16.TryParse(name.Substring(10),out port) || port==0 || name!="127.0.0.1:"+port)
                throw Errors.Port.Fail();
        }else if(managed ? !Bootstrap.Ready(name) : !new List<string>(Android.Profiles()).Contains(name)){
            throw Errors.Profile.Fail();
        }
        Directory.CreateDirectory(Bootstrap.Root);
        string path=Path.Combine(Bootstrap.Root,"Sitzung-"+name.Replace(':','_')+".lock");
        var timer=Stopwatch.StartNew();
        while(true){
            cancel.ThrowIfCancellationRequested();
            try{
                lease=File.Open(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
                break;
            }catch(IOException){
                if(!managed || !cancel.CanBeCanceled || timer.Elapsed.TotalSeconds>SaveSeconds+90 ||
                   (timer.ElapsedMilliseconds>500 && !File.Exists(Closing)))
                    throw Errors.ProfileBusy.Fail();
                if(progress!=null && File.Exists(Closing)){
                    progress("Die App wird noch vom letzten Mal gespeichert. Danach öffnet sie sich von selbst.",-1);
                    progress=null;
                }
                cancel.WaitHandle.WaitOne(150);
            }
        }
        if(managed && !Bootstrap.Settle(name)){lease.Dispose();throw Errors.ProfileBusy.Fail();}
    }
    string Adb(string args,int timeout=15000){
        var start=new ProcessStartInfo(AdbPath,args){
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true,RedirectStandardError=true};
        using(var p=Process.Start(start)){
            var output=p.StandardOutput.ReadToEndAsync();
            var error=p.StandardError.ReadToEndAsync();
            // A service that this command had to start can keep its output open.
            if(!p.WaitForExit(timeout) || !Task.WaitAll(new Task[]{output,error},3000)){
                try{p.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                throw Errors.AndroidTimeout.Fail();
            }
            string result=output.Result.Trim();
            if(p.ExitCode!=0) throw Errors.Android(error.Result+" "+result).Fail();
            return result;
        }
    }
    // Android's connection drops for a moment shortly after a resume, and a command sent
    // just then never returns. Ask again soon, but give a slow PC more time each time.
    string Patient(string args){
        foreach(int limit in new[]{5000,10000}){
            try{return Adb(args,limit);}
            catch(AppFailure ex){Debug.WriteLine(ex.Message);}
        }
        if(OwnsEmulator)Reachable();
        return Adb(args,45000);
    }
    // ADB can lose a running Android for good. Its service finds it again after a restart.
    void Renew(){
        try{Adb("kill-server",5000);}
        catch(AppFailure ex){Debug.WriteLine(ex.Message);}
        WarmUp(10000);
    }
    // Is Android still connected? If not, reconnect. Android itself keeps running.
    public bool Reachable(CancellationToken cancel=default(CancellationToken)){
        var timer=Stopwatch.StartNew();
        for(int i=0;i<3 || timer.Elapsed.TotalSeconds<25;i++){
            if(cancel.IsCancellationRequested || started!=null && started.HasExited)return false;
            try{if(Adb("-s "+serial+" shell echo ok",5000)=="ok")return true;}
            catch(AppFailure ex){Debug.WriteLine(ex.Message);}
            if(!OwnsEmulator)return false;
            if(i==1 && !cancel.IsCancellationRequested)Renew();
            cancel.WaitHandle.WaitOne(500);
        }
        return false;
    }
    bool Mine(string device){
        try{return Adb("-s "+device+" emu avd name",6000).Split('\n')[0].Trim()==target;}
        catch(AppFailure ex){Debug.WriteLine(ex.Message);return false;}
    }
    static bool Running(){
        string own=Path.Combine(Bootstrap.Root,"emulator")+Path.DirectorySeparatorChar;
        foreach(var p in Process.GetProcesses())using(p){
            if(!p.ProcessName.StartsWith("qemu-system",StringComparison.OrdinalIgnoreCase))continue;
            try{
                var main=p.MainModule; // null while a process is just starting. Unknown, ask ADB.
                if(main==null || main.FileName.StartsWith(own,StringComparison.OrdinalIgnoreCase))return true;
            }
            catch(InvalidOperationException){} // It has just ended.
            catch(System.ComponentModel.Win32Exception){return true;} // Unknown. Ask ADB.
        }
        return false;
    }
    // Start ADB's background service ahead of time. Failing here has no consequence.
    public static void WarmUp(int wait=0){
        try{using(var p=Process.Start(new ProcessStartInfo(Path.Combine(Bootstrap.Root,"platform-tools","adb.exe"),"start-server"){
            UseShellExecute=false,CreateNoWindow=true}))if(wait>0)p.WaitForExit(wait);}
        catch(System.ComponentModel.Win32Exception ex){Debug.WriteLine(ex.Message);}
    }
    string FindEmulator(){
        foreach(Match m in Regex.Matches(Adb("devices"),@"(?m)^(emulator-[0-9]+)\s+device\b")){
            string device=m.Groups[1].Value;
            if(Mine(device))return device;
        }
        return null;
    }
    public void Connect(CancellationToken cancel,Action<string,int> progress=null){
        if(connected)return;
        if(target.StartsWith("127.0.0.1:",StringComparison.Ordinal)){
            string info=Adb("connect "+target);
            if(!info.Contains("connected to"))throw Errors.LocalAndroid.Fail();
            serial=target;
        }else if(!managed || Running())serial=FindEmulator();
        // Otherwise there is nothing to find. Asking first would start ADB's background
        // service, which takes two seconds. Android can start during that time.

        // Only restore snapshots saved by a clean shutdown of our own runtime.
        bool quick=false;
        if(managed && serial==null){
            previousSnapshot=File.GetLastWriteTimeUtc(Snapshot);
            cores=SavedCores();
            quick=cores>0;
            legacy=quick && !File.ReadAllText(ReadyMarker).Contains("/");
            File.Delete(ReadyMarker);
        }
        // A saved session is used up once Android resumes it, and it may hold the only copy of an app
        // or a login. Never interrupt that. It takes seconds, then closing saves it again.
        // Someone who opens the app again meanwhile waits for it, as after closing.
        try{
            using(quick?cancel.Register(MarkClosing):default(CancellationTokenRegistration))
                Boot(quick?CancellationToken.None:cancel,quick,progress);
            if(legacy)Flush(); // From now on the disk has everything, too.
        }
        catch(IOException){
            if(!quick || started==null)throw;
            // A stale Quick Boot image can leave ADB offline. Retry once from disk.
            // Save what can be saved: the session cannot be resumed a second time.
            if(serial!=null)Flush(false);
            cancel.ThrowIfCancellationRequested();
            Stop(false);
            serial=null;
            cancel.ThrowIfCancellationRequested();
            Boot(cancel,false,progress);
        }
        connected=true;
        cancel.ThrowIfCancellationRequested();
    }
    bool connected;
    DateTime previousSnapshot;
    string Snapshot {get{return Path.Combine(Bootstrap.Avds,target+".avd","snapshots","default_boot","snapshot.pb");}}
    string DirtyRam {get{return Path.Combine(Path.GetDirectoryName(Snapshot),"ram.img.dirty");}}
    string ReadyMarker {get{return Path.Combine(Bootstrap.Avds,target+".avd",Bootstrap.Id+".ready");}}
    string Closing {get{return Path.Combine(Bootstrap.Avds,target+".avd",Bootstrap.Id+".closing");}}
    // Only a session saved by a clean shutdown can be restored in seconds.
    public bool Resumable {get{return SavedCores()>0;}}
    // Android's CPU count is part of a saved session, so resume with the same one. 0 means no usable session.
    int SavedCores(){
        try{
            if(!managed || !File.Exists(ReadyMarker) || !File.Exists(Snapshot) || File.Exists(DirtyRam))return 0;
            return CoresIn(File.ReadAllText(ReadyMarker),File.GetLastWriteTimeUtc(Snapshot).Ticks);
        }catch(IOException){return 0;}
    }
    // Up to 0.0.4 the marker held no CPU count and Android always had two. Those sessions must be
    // resumed: that version did not write apps and data to Android's disk before closing.
    internal static int CoresIn(string marker,long snapshot){
        string ticks=snapshot.ToString();
        if(marker==ticks)return 2;
        int count;
        return marker.StartsWith(ticks+"/",StringComparison.Ordinal) && Int32.TryParse(marker.Substring(ticks.Length+1),out count)
            && count>=2 && count<=4 ? count : 0;
    }
    int cores;
    bool legacy;
    internal static int CoresFor(int logical){return Math.Max(2,Math.Min(4,logical/2));}
    static int Cores {get{return CoresFor(Environment.ProcessorCount);}}
    void Boot(CancellationToken cancel,bool quick,Action<string,int> progress){
        cancel.ThrowIfCancellationRequested();
        if(serial==null){
            if(!quick)cores=Cores;
            var player=Path.Combine(root,"emulator","emulator.exe");
            // The emulator raises 1536 MB to its own minimum of 2560 MB for Android 14.
            // Forcing less with "-qemu -m" makes saved sessions impossible to restore.
            var start=new ProcessStartInfo(player,"-avd "+target+" -cores "+cores+" -memory 1536 -no-boot-anim -no-window"){
                UseShellExecute=false,CreateNoWindow=true};
            if(managed){
                if(!quick)start.Arguments+=" -no-snapshot-load";
                start.EnvironmentVariables["ANDROID_HOME"]=root;
                start.EnvironmentVariables["ANDROID_SDK_ROOT"]=root;
                start.EnvironmentVariables["ANDROID_AVD_HOME"]=Bootstrap.Avds;
                // By default the emulator kills itself after 20 seconds, even while still saving.
                start.EnvironmentVariables["ANDROID_EMULATOR_WAIT_TIME_BEFORE_KILL"]=SaveSeconds.ToString();
            }
            started=Process.Start(start);
            job=Track(started);
        }
        var timer=Stopwatch.StartNew();
        int patience=quick?5000:15000;
        bool renewed=!quick,lost=true;
        while(true){
            cancel.ThrowIfCancellationRequested();
            if(started!=null && started.HasExited && started.ExitCode!=0)
                throw Errors.Boot.Fail();
            try{if(serial==null)serial=FindEmulator();}
            catch(AppFailure){if(started==null)throw;}
            if(serial!=null){
                // One round trip reports the milestones of a cold start.
                string stage="";
                try{stage=Adb("-s "+serial+" shell \"getprop sys.boot_completed; service check package\"",patience);lost=false;}
                catch(AppFailure){
                    lost=true;
                    patience=Math.Min(15000,patience+5000);
                    // A busy tablet can miss a single answer.
                    if(started==null)throw;
                }
                if(stage.StartsWith("1",StringComparison.Ordinal))break;
                if(progress!=null && !quick)progress(stage.Contains("package: found")?
                    "Android ist fast bereit …":"Android startet …",-1);
            }
            // An Android that answers is only slow. Restarting ADB would not help it.
            if(!renewed && lost && timer.Elapsed.TotalSeconds>12){renewed=true;Renew();}
            // Android waits for blocks that are still being downloaded. That is not a hang.
            if(Bootstrap.Arriving)timer.Restart();
            if(timer.Elapsed.TotalSeconds>=(!quick?420:legacy?180:45))
                throw Errors.BootTimeout.Fail();
            cancel.WaitHandle.WaitOne(quick?200:650);
        }
        cancel.ThrowIfCancellationRequested();
    }
    // Precaution: write Android's pending changes to disk, so that a later power loss
    // has less to destroy. A saved session alone keeps them in the memory image.
    void Flush(bool patient=true){
        string sync="-s "+serial+" shell sync";
        try{if(patient)Patient(sync);else Adb(sync,20000);}
        catch(IOException ex){Debug.WriteLine(ex.Message);}
    }
    public void Install(string apk,string package){
        Connect(CancellationToken.None);
        // Bind installation to the package that was reviewed, including for eSAT.
        string result=Adb("-s "+serial+" install -r --pkg "+package+" \""+apk+"\"",180000);
        if(!result.Contains("Success"))throw Errors.Android(result).Fail();
        Flush();
        InstalledSize.Refresh();
    }
    public void Require(string package){
        if(!Patient("-s "+serial+" shell \"pm path "+package+" || true\"").StartsWith("package:",StringComparison.Ordinal))
            throw Errors.NotInstalled.Fail();
    }
    public long Version(string package){
        if(!Regex.IsMatch(package,@"\A[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+\z"))
            throw Errors.PackageId.Fail();
        // Android can still list the version of an app whose files are gone. Only "pm path" tells.
        string answer=Adb("-s "+serial+" shell \"pm path "+package+"; dumpsys package "+package+"\"");
        var match=Regex.Match(answer,@"(?m)^\s*versionCode=(\d+)\b");
        long code;
        if(!answer.StartsWith("package:",StringComparison.Ordinal) || !match.Success || !long.TryParse(match.Groups[1].Value,out code))
            throw Errors.NotInstalled.Fail();
        return code;
    }
    public void Update(string package,string path){
        using(var locked=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            var apk=Apk.Read(path);
            if(apk.Package!=package || apk.Code<=Version(package))
                throw Errors.NotNewer.Fail();
            // Android enforces the installed signing identity (including valid key rotation)
            // and the expected package atomically. Never uninstall or request a downgrade.
            string result=Adb("-s "+serial+" install -r --pkg "+package+" \""+path+"\"",180000);
            if(result.Contains("INSTALL_"))throw Errors.Android(result).Fail();
            if(!result.Contains("Success") || Version(package)!=apk.Code)
                throw Errors.UpdateFailed.Fail();
            Flush();
            InstalledSize.Refresh();
        }
    }
    const int SaveSeconds=120;
    // The emulator removes ram.img.dirty once the whole session is on disk.
    bool Saved {get{
        var snapshot=new FileInfo(Snapshot);
        return !File.Exists(DirtyRam) && snapshot.Exists && snapshot.Length>0 && snapshot.LastWriteTimeUtc>previousSnapshot;
    }}
    // "emu kill" saves and then exits. Do not use "emu avd snapshot save" here: on Windows it
    // crashes the emulator and leaves half a session behind (emulator 16970787).
    void AwaitSave(){
        var timer=Stopwatch.StartNew();
        while(!started.WaitForExit(100) && !Saved && timer.Elapsed.TotalSeconds<SaveSeconds){}
        // The emulator sometimes hangs for 20 seconds after saving. It has nothing left to write.
        started.WaitForExit(3000);
        if(Saved)File.WriteAllText(ReadyMarker,File.GetLastWriteTimeUtc(Snapshot).Ticks+"/"+cores);
    }
    void Stop(bool save){
        // Never stop an externally supplied or already-running Android instance.
        if(started!=null){
            try{
                if(serial==null)serial=FindEmulator();
                bool running=serial!=null && !started.HasExited;
                if(running){
                    if(save)Flush(false);
                    // Its port could belong to another emulator by now.
                    if(!started.HasExited)
                    // Goes to the emulator itself, which answers even if the connection to Android is lost.
                    try{Adb("-s "+serial+" emu kill",15000);}
                    catch(IOException ex){
                        // A busy tablet may answer late but still save.
                        Debug.WriteLine(ex.Message);
                        if(!save)throw;
                    }
                }
                // It may even have saved and ended by itself.
                if(save && managed && serial!=null)AwaitSave();
                else if(running)started.WaitForExit(save?30000:5000);
                else if(job==null && !started.HasExited)started.Kill();
            }catch(Exception ex){Debug.WriteLine(ex.Message);}
            finally{if(job!=null)job.Dispose();job=null;started.Dispose();started=null;}
        }
    }
    FileStream closing;
    void MarkClosing(){
        if(closing!=null)return;
        try{closing=new FileStream(Closing,FileMode.Create,FileAccess.Write,FileShare.Read,1,FileOptions.DeleteOnClose);}
        catch(IOException){}
        catch(UnauthorizedAccessException){}
    }
    public void Leave(){if(managed && started!=null)MarkClosing();}
    public void Dispose(){
        try{
            Leave();
            Stop(connected);
            if(managed)Bootstrap.Settle(target);
        }finally{
            lease.Dispose();
            if(closing!=null)closing.Dispose();
        }
    }
}
