using System;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

// A stage has a measured byte count or elapsed time. Boot and extraction
// do not provide a reliable percentage.
sealed class WorkProgress : IDisposable {
    readonly Action<string,string,int> render;
    readonly Stopwatch clock=new Stopwatch();
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=1000};
    string heading,message,timing,reference;
    int generation,percent;
    public WorkProgress(Action<string,string,int> render){
        this.render=render;
        timer.Tick+=(s,e)=>Draw();
    }
    internal static string Duration(long seconds){
        return seconds<60?seconds+" Sek.":(seconds/60)+" Min. "+(seconds%60)+" Sek.";
    }
    public void Begin(int number,int total,string task,string key=null,string example=null,string caption=null){
        timing=key==null?null:Path.Combine(Bootstrap.Folder,key+".seconds");
        reference=example;
        if(timing!=null){
            try{
                long previous;
                if(File.Exists(timing) && long.TryParse(File.ReadAllText(timing),out previous) && previous>0 && previous<3600)
                    reference="Beim letzten Mal: "+Duration(previous);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        generation++;
        heading=caption??("Schritt "+number+" von "+total);
        Show(task,-1);
    }
    public void Complete(){
        if(timing!=null){
            try{
                Directory.CreateDirectory(Bootstrap.Folder);
                File.WriteAllText(timing,Math.Ceiling(clock.Elapsed.TotalSeconds).ToString(CultureInfo.InvariantCulture));
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        Stop();
    }
    public void Show(string task,int value){
        if(task!=message || !clock.IsRunning)clock.Restart();
        message=task;percent=value;
        timer.Enabled=value<0;
        Draw();
    }
    void Draw(){
        var time=clock.Elapsed;
        string elapsed=time.TotalSeconds<1?"":" · seit "+Duration((long)time.TotalSeconds);
        if(reference!=null)elapsed+="\n"+reference;
        string suffix=percent<0?elapsed:" · "+percent+" %";
        int line=message.IndexOf('\n');
        render(heading,line<0?message+suffix:message.Insert(line,suffix),percent);
    }
    public Action<string,int> Reporter(CancellationToken token){
        int current=generation;
        var ui=SynchronizationContext.Current;
        return (text,value)=>ui.Post(_=>{
            if(current==generation && !token.IsCancellationRequested)Show(text,value);
        },null);
    }
    public void Stop(){generation++;timer.Stop();clock.Reset();}
    public void Dispose(){Stop();timer.Dispose();}
    public static void Transfer(Action<string,int> report,string label,long bytes,long total,long offset,long ms){
        if(report==null)return;
        var culture=CultureInfo.GetCultureInfo("de-AT");
        string size=(bytes/1000000d).ToString("0.0",culture);
        if(total>0)size+=" von "+(total/1000000d).ToString("0.0",culture);
        string eta="";
        if(total>bytes && bytes>offset && ms>=750){
            long seconds=(long)Math.Ceiling((total-bytes)*(ms/1000d)/(bytes-offset));
            eta="\nNoch ca. "+Duration(seconds);
        }
        report(label+" · "+size+" MB"+eta,total>0?(int)Math.Min(100,bytes*100/total):-1);
    }
}
