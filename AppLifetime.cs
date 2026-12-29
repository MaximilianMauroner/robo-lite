using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// Closing an Android task does not close its virtual display. Watch lifecycle
// events from our private emulator, without retaining application logs.
sealed class AppLifetime : IDisposable {
    readonly AndroidSession session;
    readonly string package;
    readonly Action empty;
    readonly Process events;
    int disposed;
    internal static int RemovedDisplay(string line,string package){
        var m=Regex.Match(line,@"\bwm_task_removed\s*(?:\(\s*\d+\))?:\s*\[\d+,\d+,(\d+),");
        int id;
        if(!m.Success || !int.TryParse(m.Groups[1].Value,out id) || id<=0)return -1;
        return line.Contains(" "+package+"/") || line.Contains(":"+package+"}")?id:-1;
    }
    internal static bool Empty(string dump,int id){
        if(id<=0 || !dump.Contains("ACTIVITY MANAGER ACTIVITIES"))return false;
        bool found=false;
        using(var reader=new StringReader(dump)){
            string line;
            while((line=reader.ReadLine())!=null){
                if(line.StartsWith("Display #",StringComparison.Ordinal)){
                    if(found)return true;
                    found=line=="Display #"+id+" (activities from top to bottom):";
                }else if(found){
                    // A permission dialog, a paused activity, or another task
                    // on this display is still content. Unknown formats stay open.
                    if(line.Contains("Task{") && line.TrimStart().StartsWith("*"))return false;
                    if(line.Contains("ActivityRecord{") && (line.Contains("Hist ") || line.Contains("ResumedActivity=")))return false;
                    if(line.StartsWith("  topDisplayFocusedRootTask=",StringComparison.Ordinal))return true;
                }
            }
        }
        return false;
    }
    public AppLifetime(AndroidSession session,string package,Action empty){
        this.session=session;this.package=package;this.empty=empty;
        if(!session.OwnsEmulator)return;
        events=new Process{StartInfo=new ProcessStartInfo(session.AdbPath,
            "-s "+session.Serial+" logcat -b events -v brief -T 1 wm_task_removed:I am_anr:I am_crash:I *:S"){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true}};
        events.OutputDataReceived+=(s,e)=>{
            if(e.Data==null || Volatile.Read(ref disposed)!=0)return;
            int id=RemovedDisplay(e.Data,package);
            if(id>0)Check(id);
            if(e.Data.Contains(","+package+",") && (e.Data.Contains("am_anr(") || e.Data.Contains("am_crash("))){
                try{
                    File.WriteAllText(Path.Combine(Bootstrap.Root,"App-Fehler.txt"),
                        DateTimeOffset.Now.ToString("o")+" "+package+" "+(e.Data.Contains("am_anr(")?"ANR":"Absturz"));
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        };
        try{
            events.Start();events.BeginOutputReadLine();events.BeginErrorReadLine();
        }catch(System.ComponentModel.Win32Exception){events.Dispose();events=null;}
    }
    // scrcpy reports the Android display that belongs to its window.
    internal static int NewDisplay(string line){
        var m=Regex.Match(line??"",@"New display: .*\(id=(\d+)\)");
        int id;
        return m.Success && int.TryParse(m.Groups[1].Value,out id)?id:-1;
    }
    // scrcpy waits one second for its display and then does not start the app at all. That is too short
    // when Android is still being read from disk, such as after a PC restart.
    internal static bool Skipped(string line){return line!=null && line.Contains("No known display id to start app");}
    // Without a connection scrcpy shows this for two seconds and then ends by itself.
    internal static bool Dropped(string line){return line!=null && line.Contains("Device disconnected");}
    // Closing the window during that time is still the user's wish.
    internal static bool ClosedByUser(double droppedAt,double goneAt){return droppedAt<=0 || goneAt-droppedAt<1.5;}
    async void Check(int id){
        try{
            // Allow the replacement activity to appear before acting on a task removal.
            await Task.Delay(650).ConfigureAwait(false);
            if(Volatile.Read(ref disposed)!=0 || !Empty(session.Activities(),id))return;
            await Task.Delay(350).ConfigureAwait(false);
            if(Volatile.Read(ref disposed)==0 && Empty(session.Activities(),id) && Volatile.Read(ref disposed)==0)empty();
        }catch(IOException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    }
    public void Dispose(){
        Interlocked.Exchange(ref disposed,1);
        if(events==null)return;
        try{if(!events.HasExited)events.Kill();}
        catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        finally{events.Dispose();}
    }
}
