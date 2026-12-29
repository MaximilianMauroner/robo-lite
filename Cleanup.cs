using System;
using System.IO;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Collections.Generic;

static class Removal {
    internal static string Installed {get{return Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Robo-Lite","RoboLite.exe");}}
    static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    public static bool IsInstalled {get{return Same(typeof(Removal).Assembly.Location,Installed);}}
    static bool Linked(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;}
    static void Empty(string folder){
        if(Directory.Exists(folder) && !Linked(folder) && Directory.GetFileSystemEntries(folder).Length==0)
            Directory.Delete(folder);
    }
    // Never descend through directory junctions, even inside a managed profile.
    static void DeleteTree(string folder){
        if(!Directory.Exists(folder) || Linked(folder))return;
        foreach(var file in Directory.GetFiles(folder)){
            if(Linked(file))continue;
            File.SetAttributes(file,FileAttributes.Normal);File.Delete(file);
        }
        foreach(var dir in Directory.GetDirectories(folder))DeleteTree(dir);
        Empty(folder);
    }
    internal static void Data(string folder,string id){
        if(!Directory.Exists(folder) || Linked(folder))return;
        string root=Path.Combine(folder,"Android");
        if(Directory.Exists(root) && !Linked(root)){
            foreach(string path in Directory.GetDirectories(root)){
                string name=Path.GetFileName(path);
                if(Regex.IsMatch(name,@"\A(platform-tools|emulator|scrcpy-win64-v[0-9.]+|Fenstersymbol)(\.alt-[a-f0-9]{32})?\z|\A[a-f0-9]{32}\z"))
                    DeleteTree(path);
            }
            string avd=Path.Combine(root,"avd");
            if(Directory.Exists(avd) && !Linked(avd)){
                foreach(string suffix in new[]{"_API34","_Google34"}){
                    string path=Path.Combine(avd,id+suffix);
                    DeleteTree(path+".avd");
                    foreach(string ext in new[]{".ini",".ready",".closing"})File.Delete(path+ext);
                }
                Empty(avd);
            }
            string images=Path.Combine(root,"system-images");
            if(Directory.Exists(images) && !Linked(images)){
                string level=Path.Combine(images,"android-34");
                if(Directory.Exists(level) && !Linked(level)){
                    foreach(string tag in new[]{"default","google_apis"}){
                        string path=Path.Combine(level,tag);
                        if(!Directory.Exists(path) || Linked(path))continue;
                        foreach(var arch in Directory.GetDirectories(path))
                            if(Regex.IsMatch(Path.GetFileName(arch),@"\Ax86_64(\.alt-[a-f0-9]{32})?\z"))DeleteTree(arch);
                        Empty(path);
                    }
                    Empty(level);
                }
                Empty(images);
            }
            File.Delete(Path.Combine(root,"Fensterfehler.log"));
            File.Delete(Path.Combine(root,"App-Fehler.txt"));
            File.Delete(Path.Combine(root,"Einrichtung.lock"));
            foreach(string file in Directory.GetFiles(root,"Sitzung-*.lock"))File.Delete(file);
            Empty(root);
        }
        string updates=Path.Combine(folder,"Updates");
        if(Directory.Exists(updates) && !Linked(updates)){
            foreach(string file in Directory.GetFiles(updates,"*.json"))
                if(Regex.IsMatch(Path.GetFileName(file),@"\A([0-9A-F]{2}-){31}[0-9A-F]{2}\.json\z"))File.Delete(file);
            Empty(updates);
        }
        foreach(var name in new[]{"AndroidStart","AndroidResume","AndroidStop","EsatInstall","AppInstall","AppStart"})
            File.Delete(Path.Combine(folder,name+".seconds"));
        Empty(folder);
    }
    internal static void Links(string folder,string player){
        if(String.IsNullOrEmpty(folder) || !Directory.Exists(folder))return;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        foreach(var path in Directory.GetFiles(folder,"*.lnk")){
            if(Linked(path))continue;
            dynamic link;
            try{link=shell.CreateShortcut(path);}
            catch(System.Runtime.InteropServices.COMException){continue;}
            if(Same((string)link.TargetPath,player) && ((string)link.Arguments).StartsWith("--open ",StringComparison.Ordinal))
                File.Delete(path);
        }
    }
    public static int Run(bool erase){
        if(!IsInstalled)return 1;
        try{
            string folder=Bootstrap.Folder,root=Bootstrap.Root;
            if(Directory.Exists(folder) && Linked(folder))return 1;
            if(Directory.Exists(root)){
                if(Linked(root))return 1;
                foreach(string file in Directory.GetFiles(root,"*.lock")) // open apps and a running setup
                    using(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.None)){}
            }
            foreach(var p in Process.GetProcessesByName("RoboLite")){
                using(p){
                    if(p.Id!=Process.GetCurrentProcess().Id && p.MainModule!=null && Same(p.MainModule.FileName,Installed))return 1;
                }
            }
            string old=Path.Combine(folder,Bootstrap.Id+".exe");
            bool legacy=File.Exists(old) && !Linked(old) && FileVersionInfo.GetVersionInfo(old).ProductName==Bootstrap.Product;
            if(erase){
                // Only the private adb executable can keep our platform-tools locked.
                foreach(var p in Process.GetProcessesByName("adb")){
                    using(p){
                        if(p.MainModule==null || !Same(p.MainModule.FileName,Path.Combine(root,"platform-tools","adb.exe")))continue;
                        if(Linked(Path.Combine(root,"platform-tools")))return 1;
                        using(var stop=Process.Start(new ProcessStartInfo(p.MainModule.FileName,"kill-server"){UseShellExecute=false,CreateNoWindow=true}))
                            if(!stop.WaitForExit(5000) || !p.WaitForExit(5000))return 1;
                    }
                }
                Data(folder,Bootstrap.Id);
            }
            foreach(var location in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.Programs}){
                string path=Environment.GetFolderPath(location);
                Links(path,Installed);
                if(legacy)Links(path,old);
            }
            if(legacy)File.Delete(old);
            Empty(folder);
            return 0;
        }catch(Exception){return 1;}
    }
}

// Windows Settings reads EstimatedSize as a DWORD in KiB. Android packages
// live inside the AVD disks, so count those files once, including snapshots.
static class InstalledSize {
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\RoboLite";

    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]
    static extern uint GetCompressedFileSize(string path,out uint high);

    static long Bytes(DirectoryInfo dir){
        long sum=0;
        try{
            if(!dir.Exists || (dir.Attributes&FileAttributes.ReparsePoint)!=0)return 0;
            foreach(var entry in dir.EnumerateFileSystemInfos()){
                var flags=entry.Attributes;
                if((flags&FileAttributes.ReparsePoint)!=0)continue;
                var child=entry as DirectoryInfo;
                if(child!=null){sum+=Bytes(child);continue;}
                // Sparse virtual disks can reserve many GB without using them.
                if((flags&(FileAttributes.SparseFile|FileAttributes.Compressed))!=0){
                    uint high;
                    uint low=GetCompressedFileSize(entry.FullName,out high);
                    if(low==uint.MaxValue && System.Runtime.InteropServices.Marshal.GetLastWin32Error()!=0)
                        throw new IOException("Dateigröße nicht verfügbar.");
                    sum+=((long)high<<32)|low;
                }else sum+=((FileInfo)entry).Length;
            }
        }catch(DirectoryNotFoundException){}
        return sum;
    }

    internal static int KiB(string program,string data){
        long bytes=Bytes(new DirectoryInfo(program))+Bytes(new DirectoryInfo(data));
        return unchecked((int)Math.Min(uint.MaxValue,(bytes+1023)/1024));
    }

    internal static void Refresh(){
        if(!Removal.IsInstalled)return;
        try{
            string program=Path.GetDirectoryName(Removal.Installed);
            using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key,true)){
                if(key==null || !String.Equals(key.GetValue("InstallLocation") as string,program,StringComparison.OrdinalIgnoreCase))return;
                key.SetValue("EstimatedSize",KiB(program,Bootstrap.Folder),Microsoft.Win32.RegistryValueKind.DWord);
            }
        }catch(Exception){ /* Keep the last estimate if a file is busy or Windows denies access. */ }
    }
}
