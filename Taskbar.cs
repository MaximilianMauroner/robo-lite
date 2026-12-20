using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

// Windows uses the AppUserModelID to associate a shortcut with its running
// window. The mirror has its own process, so a process-wide ID is insufficient.
static class Taskbar {
    [StructLayout(LayoutKind.Sequential,Pack=4)]
    struct Key { public Guid format; public uint id; }
    [StructLayout(LayoutKind.Explicit,Size=24)]
    struct Variant {
        [FieldOffset(0)] public ushort type;
        [FieldOffset(8)] public IntPtr pointer;
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore {
        void GetCount(out uint count);
        void GetAt(uint index,out Key key);
        void GetValue(ref Key key,out Variant value);
        void SetValue(ref Key key,ref Variant value);
        void Commit();
    }
    [DllImport("shell32.dll",PreserveSig=false)]
    static extern void SHGetPropertyStoreForWindow(IntPtr hwnd,ref Guid iid,out IPropertyStore store);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
    static extern void SHGetPropertyStoreFromParsingName(string path,IntPtr context,uint flags,ref Guid iid,out IPropertyStore store);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);
    static readonly Guid format=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
    internal static string Id(string target,string package){
        using(var sha=SHA256.Create()){
            byte[] hash=sha.ComputeHash(Encoding.UTF8.GetBytes(target+"\n"+package));
            return "RoboLite.App."+BitConverter.ToString(hash,0,16).Replace("-","");
        }
    }
    static void Set(IPropertyStore store,uint id,string text){
        var key=new Key{format=format,id=id};
        var value=new Variant{type=31,pointer=Marshal.StringToCoTaskMemUni(text)}; // VT_LPWSTR
        try{store.SetValue(ref key,ref value);}
        finally{Marshal.FreeCoTaskMem(value.pointer);}
    }
    static void Apply(IntPtr hwnd,string link,string target,string package,string title){
        IPropertyStore store=null;
        try{
            Guid iid=typeof(IPropertyStore).GUID;
            if(link==null){
                SHGetPropertyStoreForWindow(hwnd,ref iid,out store);
                string exe=typeof(Taskbar).Assembly.Location;
                // Set relaunch properties before publishing the identity to Explorer.
                Set(store,2,"\""+exe+"\" --open "+target+" "+package+" \""+title+"\"");
                Set(store,3,exe+",0");
                Set(store,4,title);
            }else{
                SHGetPropertyStoreFromParsingName(link,IntPtr.Zero,2,ref iid,out store);
                var key=new Key{format=format,id=5};
                Variant existing;
                store.GetValue(ref key,out existing);
                try{
                    if(existing.type==31 && Marshal.PtrToStringUni(existing.pointer)==Id(target,package))return;
                }finally{PropVariantClear(ref existing);}
            }
            Set(store,5,Id(target,package));
            store.Commit();
        }catch(COMException ex){Debug.WriteLine(ex.Message);}
        catch(UnauthorizedAccessException ex){Debug.WriteLine(ex.Message);}
        catch(IOException ex){Debug.WriteLine(ex.Message);}
        finally{if(store!=null)Marshal.ReleaseComObject(store);}
    }
    public static void Window(IntPtr hwnd,string target,string package,string title){
        Apply(hwnd,null,target,package,title);
    }
    // Existing users can upgrade without reinstalling their APK. Only touch
    // shortcuts which still launch this executable with this exact profile.
    public static void RefreshLinks(string target,string package,string title){
        if(!Removal.IsInstalled)return;
        foreach(var location in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.Programs}){
            try{
                string folder=Environment.GetFolderPath(location);
                if(String.IsNullOrEmpty(folder))continue;
                string path=Path.Combine(folder,title+".lnk");
                if(!File.Exists(path))continue;
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic link=shell.CreateShortcut(path);
                if(String.Equals((string)link.TargetPath,Removal.Installed,StringComparison.OrdinalIgnoreCase) &&
                   (string)link.Arguments=="--open "+target+" "+package+" \""+title+"\"")
                    Shortcut(path,target,package);
            }catch(COMException){}catch(UnauthorizedAccessException){}catch(IOException){}
        }
    }
    public static void Shortcut(string path,string target,string package){
        Apply(IntPtr.Zero,path,target,package,null);
    }
}
