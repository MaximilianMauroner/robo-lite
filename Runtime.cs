using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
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
    void TrackEmulator(){
        var limits=new JobLimits{Flags=0x2000}; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        job=CreateJobObject(IntPtr.Zero,null);
        if(job.IsInvalid || !SetInformationJobObject(job,9,ref limits,Marshal.SizeOf(limits)) ||
            !AssignProcessToJobObject(job,started.Handle)){
            // Some managed Windows environments disallow nested jobs. Still use graceful shutdown.
            job.Dispose();
            job=null;
        }
    }
    string serial;
    public string Serial {get{return serial;}}
    public bool OwnsEmulator {get{return managed && started!=null;}}
    public string Activities(){return Adb("-s "+serial+" shell dumpsys activity activities",3500);}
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
                if(!managed || !cancel.CanBeCanceled || timer.Elapsed.TotalSeconds>40 ||
                   (timer.ElapsedMilliseconds>500 && !File.Exists(Closing)))
                    throw Errors.ProfileBusy.Fail();
                if(progress!=null && File.Exists(Closing)){
                    progress("Android speichert noch. Die App öffnet sich danach automatisch.",-1);
                    progress=null;
                }
                cancel.WaitHandle.WaitOne(150);
            }
        }
    }
    string Adb(string args,int timeout=15000){
        var start=new ProcessStartInfo(AdbPath,args){
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true,RedirectStandardError=true};
        using(var p=Process.Start(start)){
            var output=p.StandardOutput.ReadToEndAsync();
            var error=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(timeout)){try{p.Kill();}catch(InvalidOperationException){}throw Errors.AndroidTimeout.Fail();}
            string result=output.Result.Trim();
            if(p.ExitCode!=0) throw Errors.Android(error.Result+" "+result).Fail();
            return result;
        }
    }
    string FindEmulator(){
        foreach(Match m in Regex.Matches(Adb("devices"),@"(?m)^(emulator-[0-9]+)\s+device\b")){
            string device=m.Groups[1].Value;
            if(Adb("-s "+device+" emu avd name").Split('\n')[0].Trim()==target)return device;
        }
        return null;
    }
    public void Connect(CancellationToken cancel){
        if(serial!=null)return;
        if(target.StartsWith("127.0.0.1:",StringComparison.Ordinal)){
            string info=Adb("connect "+target);
            if(!info.Contains("connected to"))throw Errors.LocalAndroid.Fail();
            serial=target;
        }else serial=FindEmulator();

        // Only restore snapshots saved by a clean shutdown of our own runtime.
        bool quick=false;
        if(managed && serial==null){
            previousSnapshot=File.GetLastWriteTimeUtc(Snapshot);
            quick=File.Exists(ReadyMarker) && File.Exists(Snapshot) && !File.Exists(DirtyRam)
                && File.ReadAllText(ReadyMarker)==previousSnapshot.Ticks.ToString();
            File.Delete(ReadyMarker);
        }
        try{Boot(cancel,quick);}
        catch(IOException){
            if(!quick || started==null)throw;
            cancel.ThrowIfCancellationRequested();
            // A stale Quick Boot image can leave ADB offline. Retry once from disk.
            Stop(false);
            serial=null;
            cancel.ThrowIfCancellationRequested();
            Boot(cancel,false);
        }
        connected=true;
    }
    bool connected;
    DateTime previousSnapshot;
    string Snapshot {get{return Path.Combine(Bootstrap.Avds,target+".avd","snapshots","default_boot","snapshot.pb");}}
    string DirtyRam {get{return Path.Combine(Path.GetDirectoryName(Snapshot),"ram.img.dirty");}}
    string ReadyMarker {get{return Path.Combine(Bootstrap.Avds,target+".avd",Bootstrap.Id+".ready");}}
    string Closing {get{return Path.Combine(Bootstrap.Avds,target+".avd",Bootstrap.Id+".closing");}}
    void Boot(CancellationToken cancel,bool quick){
        cancel.ThrowIfCancellationRequested();
        if(serial==null){
            var player=Path.Combine(root,"emulator","emulator.exe");
            var start=new ProcessStartInfo(player,"-avd "+target+" -cores 2 -memory 1536 -no-boot-anim -no-window"){
                UseShellExecute=false,CreateNoWindow=true};
            if(managed){
                if(!quick)start.Arguments+=" -no-snapshot-load";
                start.EnvironmentVariables["ANDROID_HOME"]=root;
                start.EnvironmentVariables["ANDROID_SDK_ROOT"]=root;
                start.EnvironmentVariables["ANDROID_AVD_HOME"]=Bootstrap.Avds;
            }
            started=Process.Start(start);
            TrackEmulator();
        }
        var timer=Stopwatch.StartNew();
        while(true){
            cancel.ThrowIfCancellationRequested();
            if(started!=null && started.HasExited && started.ExitCode!=0)
                throw Errors.Boot.Fail();
            if(serial==null)serial=FindEmulator();
            if(serial!=null && Adb("-s "+serial+" shell getprop sys.boot_completed")=="1")break;
            if(timer.Elapsed.TotalSeconds>=(quick?15:180))
                throw Errors.BootTimeout.Fail();
            cancel.WaitHandle.WaitOne(quick?200:650);
        }
        cancel.ThrowIfCancellationRequested();
    }
    public void Install(string apk,string package){
        Connect(CancellationToken.None);
        // Bind installation to the package that was reviewed, including for eSAT.
        string result=Adb("-s "+serial+" install -r --pkg "+package+" \""+apk+"\"",180000);
        if(!result.Contains("Success"))throw Errors.Android(result).Fail();
        InstalledSize.Refresh();
    }
    public long Version(string package){
        if(!Regex.IsMatch(package,@"\A[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+\z"))
            throw Errors.PackageId.Fail();
        var match=Regex.Match(Adb("-s "+serial+" shell dumpsys package "+package),@"(?m)^\s*versionCode=(\d+)\b");
        long code;
        if(!match.Success || !long.TryParse(match.Groups[1].Value,out code))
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
            InstalledSize.Refresh();
        }
    }
    void Stop(bool save){
        // Never stop an externally supplied or already-running Android instance.
        if(started!=null){
            try{
                if(serial==null)serial=FindEmulator();
                if(serial!=null && FindEmulator()==serial)Adb("-s "+serial+" emu kill",6000);
                if(serial!=null){
                    // The Windows emulator wrapper also returns 1 after "emu kill".
                    // Require a freshly written snapshot with a clean RAM image.
                    if(started.WaitForExit(save?30000:5000) && save && managed && !File.Exists(DirtyRam)){
                        var snapshot=new FileInfo(Snapshot);
                        if(snapshot.Exists && snapshot.Length>0 && snapshot.LastWriteTimeUtc>previousSnapshot)
                            File.WriteAllText(ReadyMarker,snapshot.LastWriteTimeUtc.Ticks.ToString());
                    }
                }
                else if(job==null && !started.HasExited)started.Kill();
            }catch(Exception ex){Debug.WriteLine(ex.Message);}
            finally{if(job!=null)job.Dispose();job=null;started.Dispose();started=null;}
        }
    }
    public void Dispose(){
        FileStream closing=null;
        try{
            if(managed && started!=null){
                try{closing=new FileStream(Closing,FileMode.Create,FileAccess.Write,FileShare.Read,1,FileOptions.DeleteOnClose);}
                catch(IOException){}
                catch(UnauthorizedAccessException){}
            }
            Stop(connected);
        }finally{
            lease.Dispose();
            if(closing!=null)closing.Dispose();
        }
    }
}
