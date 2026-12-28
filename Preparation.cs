using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

// Download and start Android while the user is still busy with the app file.
// Progress stays silent until the window switches to this stage.
sealed class Preparation {
    readonly CancellationTokenSource stop;
    readonly object gate=new object();
    Action<string,int> view;
    string message;
    int percent;
    public readonly bool Fresh;
    public readonly Task Downloaded;
    public readonly Task<AndroidSession> Started;
    // Android may start before the last block has arrived (LiveImage).
    readonly TaskCompletionSource<bool> bootable=new TaskCompletionSource<bool>();
    public bool Overlapping {get{return bootable.Task.IsCompleted;}}
    // Finished share of the download. Never runs backwards.
    int loaded;
    public int Loaded {get{return loaded;}}
    readonly string name;
    volatile FileStream reserved;
    // Setup is complete. Others may set up apps again.
    public void Release(){if(reserved!=null)reserved.Dispose();reserved=null;}
    public Preparation(string target,bool download,CancellationToken cancel){
        stop=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var token=stop.Token;
        Fresh=download;name=target;
        Downloaded=Task.Run(()=>{
            try{
                if(download)reserved=Bootstrap.Reserve();
                if(download)Bootstrap.Prepare(target,(text,value)=>{loaded=Math.Max(loaded,value);Report(text,value);},token,()=>bootable.TrySetResult(true));
                Bootstrap.PrepareWindow(Report,token);
                lock(gate)message=null;
            }catch(Exception){
                // Android cannot continue without the rest of its image.
                stop.Cancel();
                throw;
            }
        });
        Started=Start(target,token);
    }
    async Task<AndroidSession> Start(string target,CancellationToken token){
        if(await Task.WhenAny(bootable.Task,Downloaded).ConfigureAwait(false)==Downloaded)await Downloaded.ConfigureAwait(false);
        bool early=!Downloaded.IsCompleted;
        // Boot on another thread. Running it here would hold back everyone else
        // waiting for the download, including the window's next step.
        try{return await Task.Run(()=>Boot(target,token)).ConfigureAwait(false);}
        catch(Exception){if(!early || token.IsCancellationRequested)throw;}
        // A long dropout can stop Android while its image is still arriving.
        // Start again from the complete image, with a fresh profile.
        await Downloaded.ConfigureAwait(false);
        Report("Der Start hat nicht geklappt. Robo-Lite versucht es noch einmal …",-1);
        return await Task.Run(()=>{Bootstrap.Restart(target);return Boot(target,token);}).ConfigureAwait(false);
    }
    AndroidSession Boot(string target,CancellationToken token){
        AndroidSession session=null;
        try{
            session=new AndroidSession(target,token,BootReport);
            session.Connect(token,BootReport);
            return session;
        }catch(Exception){
            if(session!=null)session.Dispose();
            throw;
        }
    }
    // The download owns the progress display until it is complete.
    void BootReport(string text,int value){
        if(Downloaded.IsCompleted)Report(text,value);
    }

    void Report(string text,int value){
        lock(gate){
            message=text;percent=value;
            if(view!=null)view(text,value);
        }
    }
    public void Show(Action<string,int> target){
        lock(gate){
            view=target;
            if(view!=null && message!=null)view(message,percent);
        }
    }
    // Leaves no emulator behind when the user declines or the app file fails.
    public async Task Discard(){
        Show(null);
        stop.Cancel();
        try{
            var session=await Started;
            await Task.Run(()=>session.Dispose());
        }catch(Exception){ /* The original problem is already on screen. */ }
        try{await Downloaded;}catch(Exception){ /* As above. */ }
        // Without the reservation the unfinished image belongs to another window.
        try{if(reserved!=null)await Task.Run(()=>Bootstrap.Discard(name));}
        catch(IOException){ /* The next setup removes the incomplete image. */ }
        catch(UnauthorizedAccessException){ /* As above. */ }
        Release();
        stop.Dispose();
    }
}

// A tablet that falls asleep pauses the download and the first start.
sealed class KeepAwake : IDisposable {
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    // Continuous, system and display. Applies to the calling (window) thread.
    public KeepAwake(){SetThreadExecutionState(0x80000003);}
    public void Dispose(){SetThreadExecutionState(0x80000000);}
}
