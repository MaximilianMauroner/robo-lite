using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Diagnostics;
using System.Threading;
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
    public static bool Ready(string name){return File.Exists(Path.Combine(Avds,name+".ini"))
        && File.Exists(Path.Combine(Avds,name+".avd","config.ini"))
        && File.Exists(Path.Combine(Root,Image(name),"x86_64","system.img"))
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
    static void Get(string url,string file,long expected,string label,IProgress<string> progress,CancellationToken cancel){
        var request=(HttpWebRequest)WebRequest.Create(url.StartsWith("https://",StringComparison.Ordinal) ? url : "https://dl.google.com/android/repository/"+url);
        request.UserAgent="Robo-Lite/3.0";
        request.Timeout=45000;
        using(cancel.Register(request.Abort))
        using(var response=request.GetResponse())
        using(var input=response.GetResponseStream())
        using(var output=File.Open(file,FileMode.CreateNew,FileAccess.Write)){
            var buf=new byte[131072]; int count,last=-1;
            while((count=input.Read(buf,0,buf.Length))!=0){
                output.Write(buf,0,count);
                if(output.Length>expected)throw Errors.Incomplete.Fail();
                int percent=(int)(output.Length*100/expected);
                if(percent!=last){progress.Report(label+" · "+percent+" %");last=percent;}
            }
            if(output.Length!=expected)throw Errors.Incomplete.Fail();
        }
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
    static void Package(string url,long size,string hash,string folder,string marker,string label,IProgress<string> progress,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        string destination=Path.Combine(Root,folder);
        if(File.Exists(Path.Combine(destination,marker)))return;
        string work=Path.Combine(Root,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try{
            string zip=Path.Combine(work,"download.zip");
            progress.Report(label+" wird geladen …");
            Get(url,zip,size,label,progress,cancel);
            progress.Report(label+" wird geprüft …");
            using(var sha=SHA256.Create())
            using(var input=File.OpenRead(zip)){
                if(!String.Equals(BitConverter.ToString(sha.ComputeHash(input)).Replace("-",""),hash,StringComparison.OrdinalIgnoreCase))
                    throw Errors.Integrity.Fail();
            }
            cancel.ThrowIfCancellationRequested();
            progress.Report(label+" wird entpackt …");
            string unpack=Path.Combine(work,"files");
            try{Extract(zip,unpack,folder==Image(Google)+@"\x86_64");}
            catch(InvalidDataException){throw Errors.Unpack.Fail();}
            cancel.ThrowIfCancellationRequested();
            string source=Path.Combine(unpack,Path.GetFileName(folder));
            if(!File.Exists(Path.Combine(source,marker)))throw Errors.Unpack.Fail();
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            if(Directory.Exists(destination))Directory.Move(destination,destination+".alt-"+Guid.NewGuid().ToString("N"));
            Directory.Move(source,destination);
        }finally{Directory.Delete(work,true);}
    }
    const string WindowFolder="scrcpy-win64-v5.1";
    public static string WindowExe {get{return Path.Combine(Root,WindowFolder,"scrcpy.exe");}}
    public static void PrepareWindow(IProgress<string> progress,CancellationToken cancel){
        Directory.CreateDirectory(Root);
        Package("https://github.com/Genymobile/scrcpy/releases/download/v5.1/scrcpy-win64-v5.1.zip",
            11573911,"c605b06a5875f54dcceecc499dcee0eca0e3102ecfacf738660c12dbcbdc78d4",
            WindowFolder,"scrcpy.exe","App-Fenster (scrcpy)",progress,cancel);
    }
    public static void Prepare(string name,IProgress<string> progress,CancellationToken cancel){
        Directory.CreateDirectory(Root);
        var drive=new DriveInfo(Path.GetPathRoot(Root));
        long minimum=Managed(name)?(name==Google?8000000000L:5000000000L):35000000L;
        if(drive.AvailableFreeSpace<minimum)
            throw Errors.DiskSpace.Fail();
        Package("platform-tools_r37.0.3-win.zip",8188601,"89d108360a3bf2924d3bea837239edaccc22fd6ff5befd3787c4348a9fe4f09d","platform-tools","adb.exe","Plattform-Tools",progress,cancel);
        if(!Managed(name))return;
        Package("emulator-windows_x64-16970787.zip",456613348,"d069eab462ea1da4a18e21b0887c4f95ea240ffba26a1760db056a6f1b0c0338","emulator","emulator.exe","Emulator",progress,cancel);
        if(name==Google)
            Package("sys-img/google_apis/x86_64-34_r14.zip",1563721130,"783a40134baf4f3012d4464fbe1571b1612a0dbd2e7a44d14bd8328923443833",Image(name)+@"\x86_64","system.img","Android 14 mit Google APIs",progress,cancel);
        else Package("sys-img/android/x86_64-34_r04.zip",720747116,"b57f6386af25b0fe5488e77196b43c03778c6760e6f4311611d090391b9cb2b3",Image(name)+@"\x86_64","system.img","Android 14",progress,cancel);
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
