using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

static class Bootstrap {
    public const string Product="Robo-Lite";
    // Existing shortcuts and saved AVDs contain absolute paths and profile IDs.
    // Keep that installation together instead of moving a live Android image.
    internal static string StorageId(string local){
        return Directory.Exists(Path.Combine(local,"DoorAppLite")) &&
            !Directory.Exists(Path.Combine(local,"RoboLite")) ? "DoorAppLite" : "RoboLite";
    }
    static readonly string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static readonly string Id=StorageId(Local);
    public static readonly string Folder=Path.Combine(Local,Id);
    // Existing desktop shortcuts point at this private copy, not at the downloaded installer.
    public static string InstallLauncher(bool onlyExisting){
        if(Removal.IsInstalled)return Removal.Installed;
        string player=Path.Combine(Folder,Id+".exe");
        string source=typeof(Bootstrap).Assembly.Location;
        if(String.Equals(source,player,StringComparison.OrdinalIgnoreCase) ||
           (onlyExisting && !File.Exists(player)))return player;
        Directory.CreateDirectory(Folder);
        string temp=player+"."+Guid.NewGuid();
        try{
            File.Copy(source,temp);
            if(File.Exists(player))File.Replace(temp,player,null);
            else File.Move(temp,player);
        }finally{if(File.Exists(temp))File.Delete(temp);}
        return player;
    }
    public static readonly string Root=Path.Combine(Folder,"Android");
    public static readonly string Avds=Path.Combine(Root,"avd");
    public static readonly string Name=Id+"_API34";
    public static readonly string Google=Id+"_Google34";
    public static bool Managed(string name){return name==Name || name==Google;}
    static string Image(string name){return @"system-images\android-34\"+(name==Google?"google_apis":"default");}
    // While Android boots from an image that is still arriving, "system.img" is a
    // placeholder and the data is in ".part". ".done" marks that data as complete.
    static string SystemImage(string name){return Path.Combine(Root,Image(name),"x86_64","system.img");}
    static bool Unfinished(string name){return File.Exists(SystemImage(name)+".part") && !File.Exists(SystemImage(name)+".done");}
    static volatile LiveImage live;
    static volatile bool arriving;
    public static bool Arriving {get{return arriving;}}
    // Put the finished image in place. Only call this while the emulator is not running.
    public static bool Settle(string name){
        string image=SystemImage(name);
        if(!File.Exists(image+".done"))return true;
        if(live!=null){live.Dispose();live=null;}
        for(int i=0;;i++){
            try{
                if(File.Exists(image+".part")){File.Delete(image);File.Move(image+".part",image);}
                File.Delete(image+".done");
                return true;
            }catch(IOException){if(i==20)return false;}
            catch(UnauthorizedAccessException){if(i==20)return false;}
            Thread.Sleep(250);
        }
    }
    // An interrupted first setup leaves an image with gaps and a profile without apps.
    public static void Discard(string name){
        if(!Unfinished(name))return;
        if(live!=null){live.Dispose();live=null;}
        string profile=Path.Combine(Avds,name+".avd");
        Remove(profile);
        // The folder itself is missing when setup was cancelled early.
        string ini=Path.Combine(Avds,name+".ini");
        if(File.Exists(ini))File.Delete(ini);
        Remove(Path.GetDirectoryName(SystemImage(name)));
    }
    // A stopped emulator can hold its files for another moment.
    static void Remove(string folder){
        for(int i=0;Directory.Exists(folder);i++){
            try{Directory.Delete(folder,true);}
            catch(IOException){if(i==20)throw;}
            catch(UnauthorizedAccessException){if(i==20)throw;}
            if(Directory.Exists(folder))Thread.Sleep(250);
        }
    }
    // After a failed early start. The profile is new, so it holds no apps or data yet.
    public static void Restart(string name){
        if(!Settle(name))throw Errors.ProfileBusy.Fail();
        string profile=Path.Combine(Avds,name+".avd");
        Remove(profile);
        WriteProfile(name);
    }
    public static bool Ready(string name){return (arriving || !Unfinished(name)) && File.Exists(Path.Combine(Avds,name+".ini"))
        && File.Exists(Path.Combine(Avds,name+".avd","config.ini"))
        && (File.Exists(SystemImage(name)) || File.Exists(SystemImage(name)+".done"))
        && File.Exists(Path.Combine(Root,"emulator","emulator.exe"))
        && File.Exists(Path.Combine(Root,"platform-tools","adb.exe"));}
    [DllImport("WinHvPlatform.dll")]
    static extern int WHvGetCapability(int code,out int value,int size,out int written);
    public static bool Accelerated(){
        int value,written;
        try{return WHvGetCapability(0,out value,4,out written)==0 && value!=0;}
        catch(DllNotFoundException){return false;}
        catch(EntryPointNotFoundException){return false;}
    }
    public static void EnableHypervisor(){
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"dism.exe"),
            "/Online /Enable-Feature /FeatureName:HypervisorPlatform /All /NoRestart"){UseShellExecute=true,Verb="runas"};
        using(var p=Process.Start(info)){
            p.WaitForExit();
            if(p.ExitCode!=0 && p.ExitCode!=3010) throw Errors.Virtualization.Fail();
        }
    }
    static void Get(string url,string file,long expected,string label,Action<string,int> progress,CancellationToken cancel){
        var address=new Uri(url.StartsWith("https://",StringComparison.Ordinal)?url:"https://dl.google.com/android/repository/"+url);
        string tag=null;
        using(var output=File.Open(file,FileMode.CreateNew,FileAccess.Write))
            Transfer.Get(address,output,expected,cancel,ref tag,false,progress,label,expected);
    }
    // The Google image exceeds 4 GiB. Framework ZipFile rejects its ZIP64 header.
    static void Extract(string zip,string unpack,bool large){
        if(!large){ZipFile.ExtractToDirectory(zip,unpack);return;}
        Directory.CreateDirectory(unpack);
        var tar=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"tar.exe"),
            "-xf \""+zip+"\" -C \""+unpack+"\""){UseShellExecute=false,CreateNoWindow=true};
        using(var p=Process.Start(tar)){
            p.WaitForExit();
            var img=new FileInfo(Path.Combine(unpack,"x86_64","system.img"));
            if(p.ExitCode!=0 || !img.Exists || img.Length!=4306501632L)
                throw Errors.Unpack.Fail();
        }
    }
    static void Package(string url,long size,string hash,string folder,string marker,string label,Action<string,int> progress,CancellationToken cancel){
        Place(folder,marker,(work,unpack)=>{
            string zip=Path.Combine(work,"download.zip");
            progress(label+" wird geladen …",-1);
            Get(url,zip,size,label,progress,cancel);
            progress(label+" wird geprüft …",-1);
            using(var sha=SHA256.Create())
            using(var input=File.OpenRead(zip)){
                if(!String.Equals(BitConverter.ToString(sha.ComputeHash(input)).Replace("-",""),hash,StringComparison.OrdinalIgnoreCase))
                    throw Errors.Integrity.Fail();
            }
            cancel.ThrowIfCancellationRequested();
            progress(label+" wird entpackt …",-1);
            try{Extract(zip,unpack,folder==Image(Google)+@"\x86_64");}
            catch(InvalidDataException){throw Errors.Unpack.Fail();}
        },cancel);
    }
    static bool Present(string folder,string marker){return File.Exists(Path.Combine(Root,folder,marker));}
    // A folder appears under its final name only once it is complete.
    static void Place(string folder,string marker,Action<string,string> fill,CancellationToken cancel){
        if(Present(folder,marker))return; // Nothing left to cancel.
        cancel.ThrowIfCancellationRequested();
        string destination=Path.Combine(Root,folder);
        string work=Path.Combine(Root,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try{
            string unpack=Path.Combine(work,"files");
            fill(work,unpack);
            cancel.ThrowIfCancellationRequested();
            string source=Path.Combine(unpack,Path.GetFileName(folder));
            if(!File.Exists(Path.Combine(source,marker)))throw Errors.Unpack.Fail();
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            if(Directory.Exists(destination))Directory.Move(destination,destination+".alt-"+Guid.NewGuid().ToString("N"));
            Directory.Move(source,destination);
        }finally{Directory.Delete(work,true);}
    }
    // Run independent downloads together. The first real failure stops the rest.
    internal static void Together(CancellationToken cancel,params Action<CancellationToken>[] jobs){
        using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
            Exception failure=null;
            var tasks=new Task[jobs.Length];
            for(int i=0;i<jobs.Length;i++){
                var job=jobs[i];
                tasks[i]=Task.Factory.StartNew(()=>{
                    try{job(stop.Token);}
                    catch(Exception ex){
                        if(!stop.IsCancellationRequested)Interlocked.CompareExchange(ref failure,ex,null);
                        stop.Cancel();
                    }
                },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
            }
            Task.WaitAll(tasks);
            cancel.ThrowIfCancellationRequested();
            if(failure!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
    const string WindowFolder="scrcpy-win64-v5.1";
    const long WindowSize=11573911;
    public static string WindowExe {get{return Path.Combine(Root,WindowFolder,"scrcpy.exe");}}
    public static void PrepareWindow(Action<string,int> progress,CancellationToken cancel){
        Directory.CreateDirectory(Root);
        Package("https://github.com/Genymobile/scrcpy/releases/download/v5.1/scrcpy-win64-v5.1.zip",
            WindowSize,"c605b06a5875f54dcceecc499dcee0eca0e3102ecfacf738660c12dbcbdc78d4",
            WindowFolder,"scrcpy.exe","App-Fenster (scrcpy)",progress,cancel);
    }
    // Only one window may set Android up. Another one would take the unfinished image for a leftover.
    public static FileStream Reserve(){
        Directory.CreateDirectory(Root);
        try{return File.Open(Path.Combine(Root,"Einrichtung.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
        catch(IOException){throw Errors.ProfileBusy.Fail();}
    }
    // Downloads everything. Calls bootable() as soon as Android can already be started.
    public static void Prepare(string name,Action<string,int> progress,CancellationToken cancel,Action bootable=null){
        Directory.CreateDirectory(Root);
        if(Managed(name)){
            Discard(name);
            if(!Settle(name))throw Errors.ProfileBusy.Fail();
        }
        var drive=new DriveInfo(Path.GetPathRoot(Root));
        // For a new profile the emulator itself insists on 7.4 GB (7372.8 MiB) next to the unpacked
        // files. Say so now, not after the whole download.
        bool fresh=!File.Exists(Path.Combine(Avds,name+".avd","userdata-qemu.img"));
        long minimum=!Managed(name)?35000000L:fresh?(name==Google?13000000000L:10000000000L):name==Google?8000000000L:5000000000L;
        if(drive.AvailableFreeSpace<minimum)
            throw Errors.DiskSpace.Fail();
        const string tools="platform-tools_r37.0.3-win.zip",toolsHash="89d108360a3bf2924d3bea837239edaccc22fd6ff5befd3787c4348a9fe4f09d";
        const long toolsSize=8188601;
        if(!Managed(name)){
            Package(tools,toolsSize,toolsHash,"platform-tools","adb.exe","Plattform-Tools",progress,cancel);
            return;
        }
        var meter=new DownloadMeter(progress,"Android wird heruntergeladen");
        Action<string,int> silent=delegate{};
        string image=Image(name)+@"\x86_64";
        var archive=name==Google?Packages.Android14Google:Packages.Android14;
        bool needTools=!Present("platform-tools","adb.exe"),needWindow=!File.Exists(WindowExe);
        if(needTools)meter.Expect(toolsSize);
        if(needWindow)meter.Expect(WindowSize);
        if(!Present("emulator","emulator.exe"))meter.Expect(Packages.Emulator.Bytes);
        if(!Present(image,"system.img"))meter.Expect(archive.Bytes);
        // Existing profiles keep the proven path. Their apps must never depend on a partial image.
        bool stream=bootable!=null && name==Name && !Present(image,"system.img") && !Directory.Exists(Path.Combine(Avds,name+".avd"));
        const string system="x86_64/system.img";
        try{
            if(stream){
                var entry=archive.Find(system);
                var picture=new LiveImage(SystemImage(name)+".part",entry.Packed,entry.Size,Packages.Android14Live);
                try{
                    // Android's reads wait on pool threads. A small tablet starts with too few of them.
                    int workers,ports;
                    ThreadPool.GetMinThreads(out workers,out ports);
                    ThreadPool.SetMinThreads(Math.Max(workers,48),ports);
                    int port=picture.Serve();
                    Together(cancel,
                        token=>{
                            Package(tools,toolsSize,toolsHash,"platform-tools","adb.exe","Plattform-Tools",silent,token);
                            if(needTools)meter.Add(toolsSize);
                            AndroidSession.WarmUp();
                            PrepareWindow(silent,token);
                            if(needWindow)meter.Add(WindowSize);
                        },
                        token=>Place("emulator","emulator.exe",(work,unpack)=>Packages.Emulator.Unpack(unpack,3,meter,token),token),
                        token=>Place(image,"system.img",(work,unpack)=>{
                            archive.Unpack(unpack,2,meter,token,system);
                            string file=Path.Combine(unpack,"x86_64","system.img");
                            LiveImage.Create(file+".part",entry.Size);
                            LiveImage.Placeholder(file,entry.Size,port);
                        },token));
                    WriteProfile(name);
                    live=picture;
                    arriving=true;
                    Stream(picture,archive,entry,meter,cancel,bootable);
                    // Setup may only report success once the image is safely stored.
                    progress("Android wird gespeichert …",-1);
                    Finish(SystemImage(name));
                    return;
                }catch(Exception){arriving=false;picture.Dispose();live=null;throw;}
            }
            Together(cancel,
                token=>{
                    Package(tools,toolsSize,toolsHash,"platform-tools","adb.exe","Plattform-Tools",silent,token);
                    if(needTools)meter.Add(toolsSize);
                    PrepareWindow(silent,token);
                    if(needWindow)meter.Add(WindowSize);
                },
                token=>Place("emulator","emulator.exe",(work,unpack)=>Packages.Emulator.Unpack(unpack,2,meter,token),token),
                token=>Place(image,"system.img",(work,unpack)=>archive.Unpack(unpack,4,meter,token),token));
        }catch(RangeUnsupported){
            Discard(name); // An empty placeholder must not pass for a downloaded image.
            // Networks that strip byte ranges still get the complete, verified archives.
            Package(tools,toolsSize,toolsHash,"platform-tools","adb.exe","Plattform-Tools",progress,cancel);
            Package("emulator-windows_x64-16970787.zip",456613348,"d069eab462ea1da4a18e21b0887c4f95ea240ffba26a1760db056a6f1b0c0338","emulator","emulator.exe","Emulator",progress,cancel);
            if(name==Google)
                Package("sys-img/google_apis/x86_64-34_r14.zip",1563721130,"783a40134baf4f3012d4464fbe1571b1612a0dbd2e7a44d14bd8328923443833",image,"system.img","Android 14 mit Google APIs",progress,cancel);
            else Package("sys-img/android/x86_64-34_r04.zip",720747116,"b57f6386af25b0fe5488e77196b43c03778c6760e6f4311611d090391b9cb2b3",image,"system.img","Android 14",progress,cancel);
        }
        WriteProfile(name);
    }
    // The marker must not reach the disk before the data it vouches for.
    static void Finish(string image){
        for(int i=0;;i++){
            try{
                using(var file=new FileStream(image+".part",FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite))file.Flush(true);
                LiveImage.Stamp(image+".part");
                File.WriteAllText(image+".done","");
                break;
            }catch(IOException){if(i==20)throw;} // For example a virus scanner reading the new file.
            catch(UnauthorizedAccessException){if(i==20)throw;}
            Thread.Sleep(250);
        }
        arriving=false;
    }
    // Android needs about 35 seconds to boot. Starting it much earlier than that before the
    // download ends gains nothing, and long waits for data would make Android restart itself.
    const double Lead=45;
    static void Stream(LiveImage picture,Archive archive,Archive.Entry entry,DownloadMeter meter,CancellationToken cancel,Action bootable){
        using(var finished=new ManualResetEvent(false)){
            var watch=Task.Factory.StartNew(()=>{
                do{
                    if(cancel.IsCancellationRequested)return;
                    if(meter.Remaining()<=Lead){
                        bootable();
                        return;
                    }
                }while(!finished.WaitOne(500));
            },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
            try{picture.Fill(2,(from,to,token)=>archive.Open(entry.Start+from,entry.Start+to,2,meter,token),cancel);}
            catch(RangeUnsupported){throw Errors.Connection.Fail();}
            catch(InvalidDataException){throw Errors.Unpack.Fail();}
            finally{finished.Set();watch.Wait();}
        }
    }
    static void WriteProfile(string name){
        string dir=Path.Combine(Avds,name+".avd");
        Directory.CreateDirectory(dir);
        var utf8=new UTF8Encoding(false);
        File.WriteAllText(Path.Combine(dir,"config.ini"),"AvdId="+name+@"
avd.ini.displayname=Robo-Lite
abi.type=x86_64
hw.cpu.arch=x86_64
hw.cpu.ncore=2
hw.ramSize=1536
hw.keyboard=yes
hw.gpu.enabled=yes
hw.gpu.mode=auto
hw.lcd.width=720
hw.lcd.height=1280
hw.lcd.density=320
hw.mainKeys=no
disk.dataPartition.size=3G
image.sysdir.1="+Image(name)+@"\x86_64\
tag.id="+(name==Google?"google_apis":"default")+@"
tag.display="+(name==Google?"Google APIs":"Default")+@"
",utf8);
        File.WriteAllText(Path.Combine(Avds,name+".ini"),"avd.ini.encoding=UTF-8\npath="+dir+"\ntarget=android-34\n",utf8);
    }
}
