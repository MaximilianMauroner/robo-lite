using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

// One progress bar for all parallel downloads.
sealed class DownloadMeter {
    readonly Action<string,int> report;
    readonly string label;
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly object gate=new object();
    long bytes,total,next;
    public DownloadMeter(Action<string,int> report,string label){this.report=report;this.label=label;}
    public void Expect(long size){lock(gate)total+=size;}
    public void Add(long size){
        lock(gate){
            bytes+=size;
            long now=clock.ElapsedMilliseconds;
            if(now<next && bytes<total)return;
            next=now+250;
            if(bytes>=total)report("Android wird fertig gespeichert …",-1);
            else WorkProgress.Transfer(report,label,Math.Max(0,bytes),total,0,now);
        }
    }
    // Seconds until everything has arrived at the average speed so far.
    public double Remaining(){
        lock(gate)return bytes<=0?Double.MaxValue:(total-bytes)*(clock.ElapsedMilliseconds/1000d)/bytes;
    }
    public void Waiting(int seconds){
        lock(gate){
            next=clock.ElapsedMilliseconds+1000;
            report(WorkProgress.Offline(seconds),-1);
        }
    }
}

sealed class RangeUnsupported : IOException {}

// Fetch only the pinned parts of a Google archive and unpack them while the
// rest is still arriving. Every part is hashed before any of it is unpacked.
sealed class Archive {
    internal sealed class Entry {public string Name;public long Start,Packed,Size;public bool Deflated;}
    internal sealed class Part {public long Start;public int Size;public string Hash;}
    public readonly string Url;
    public readonly long Length,Bytes;
    readonly List<Entry> entries=new List<Entry>();
    readonly List<Part> parts=new List<Part>();
    public Archive(string url,long length,string[] files,string[] ranges){
        Url=url;Length=length;
        foreach(string row in files){
            var f=row.Split('|');
            entries.Add(new Entry{Name=f[0],Start=Int64.Parse(f[1]),Packed=Int64.Parse(f[2]),Size=Int64.Parse(f[3]),Deflated=f[4]=="8"});
        }
        foreach(string row in ranges){
            var f=row.Split('|');
            parts.Add(new Part{Start=Int64.Parse(f[0]),Size=Int32.Parse(f[1]),Hash=f[2]});
            Bytes+=parts[parts.Count-1].Size;
        }
    }
    internal static bool Valid(byte[] data,string hash){
        using(var sha=SHA256.Create())
            return String.Equals(BitConverter.ToString(sha.ComputeHash(data)).Replace("-",""),hash,StringComparison.OrdinalIgnoreCase);
    }
    Func<Part,CancellationToken,byte[]> Download(DownloadMeter meter){
        var url=new Uri("https://dl.google.com/android/repository/"+Url);
        return (part,token)=>Fetch(url,part,meter,token);
    }
    public void Unpack(string folder,int connections,DownloadMeter meter,CancellationToken cancel,string except=null){
        Unpack(folder,connections,Download(meter),cancel,except);
    }
    internal Entry Find(string name){return entries.Find(e=>e.Name==name);}
    // The packed bytes of one file, or of a segment that starts at a pinned part.
    public Stream Open(long start,long end,int connections,DownloadMeter meter,CancellationToken cancel){
        return Open(start,end,connections,Download(meter),cancel);
    }
    internal Stream Open(long start,long end,int connections,Func<Part,CancellationToken,byte[]> fetch,CancellationToken cancel){
        var data=new PartStream(parts.FindAll(p=>p.Start<end && p.Start+p.Size>start),connections,fetch,cancel);
        data.Select(start,end-start);
        return data;
    }
    internal void Unpack(string folder,int connections,Func<Part,CancellationToken,byte[]> fetch,CancellationToken cancel,string except=null){
        var wanted=entries.FindAll(e=>e.Name!=except);
        var needed=parts.FindAll(p=>wanted.Exists(e=>e.Packed>0 && p.Start<e.Start+e.Packed && p.Start+p.Size>e.Start));
        using(var data=new PartStream(needed,connections,fetch,cancel)){
            try{
                foreach(var entry in wanted){
                    cancel.ThrowIfCancellationRequested();
                    string path=Path.Combine(folder,entry.Name.Replace('/',Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,1<<20)){
                        if(entry.Packed>0){
                            data.Select(entry.Start,entry.Packed);
                            if(entry.Deflated)
                                using(var inflate=new DeflateStream(data,CompressionMode.Decompress,true))Copy(inflate,output,cancel);
                            else Copy(data,output,cancel);
                        }
                        if(output.Length!=entry.Size)throw Errors.Unpack.Fail();
                    }
                }
            }catch(InvalidDataException){throw Errors.Unpack.Fail();}
        }
    }
    static void Copy(Stream input,Stream output,CancellationToken cancel){
        var buffer=new byte[1<<18];
        int n;
        while((n=input.Read(buffer,0,buffer.Length))!=0){
            cancel.ThrowIfCancellationRequested();
            output.Write(buffer,0,n);
        }
    }

    // A failed part is fetched again on its own. Finished parts are kept.
    internal static byte[] Fetch(Uri url,Part part,DownloadMeter meter,CancellationToken cancel){
        // About five minutes, so that a tablet can lose and regain its Wi-Fi.
        const int retries=20;
        for(int attempt=0;;attempt++){
            cancel.ThrowIfCancellationRequested();
            var data=new byte[part.Size];
            int have=0;
            Exception problem;
            try{
                var req=(HttpWebRequest)WebRequest.Create(url);
                req.AllowAutoRedirect=false;
                req.UserAgent="Robo-Lite/3.0";
                req.Timeout=req.ReadWriteTimeout=15000;
                req.AddRange(part.Start,part.Start+part.Size-1);
                using(cancel.Register(req.Abort))
                using(var response=(HttpWebResponse)req.GetResponse()){
                    // Some proxies strip ranges. The complete archive still works there.
                    if(response.StatusCode!=HttpStatusCode.PartialContent)throw new RangeUnsupported();
                    using(var input=response.GetResponseStream()){
                        int n;
                        while(have<data.Length && (n=input.Read(data,have,data.Length-have))!=0){
                            have+=n;
                            meter.Add(n);
                        }
                    }
                }
                if(have==data.Length && Valid(data,part.Hash))return data;
                problem=(have==data.Length?Errors.Integrity:Errors.Incomplete).Fail();
            }catch(RangeUnsupported){throw;}
            catch(WebException ex){
                var error=ex.Response as HttpWebResponse;
                if(error!=null){
                    int code=(int)error.StatusCode;
                    error.Close();
                    if(code!=408 && code!=429 && code<500)throw Errors.Http((HttpStatusCode)code).Fail();
                }
                problem=ex;
            }catch(IOException){problem=Errors.Connection.Fail();}
            cancel.ThrowIfCancellationRequested();
            meter.Add(-have);
            if(attempt>=retries)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(problem).Throw();
            int seconds=Math.Min(16,1<<Math.Min(attempt,4));
            // One dropped connection is routine. Tell the user once it persists.
            for(int left=seconds;left>0;left--){
                if(attempt>0)meter.Waiting(left);
                if(cancel.WaitHandle.WaitOne(1000))cancel.ThrowIfCancellationRequested();
            }
        }
    }

    // Presents parallel downloads in archive order, with a bounded read-ahead.
    sealed class PartStream : Stream {
        readonly List<Part> parts;
        readonly Func<Part,CancellationToken,byte[]> fetch;
        readonly CancellationTokenSource stop;
        readonly int window;
        readonly Queue<Task<byte[]>> pending=new Queue<Task<byte[]>>();
        int started,index=-1;
        byte[] data;
        long position,left;
        public PartStream(List<Part> parts,int window,Func<Part,CancellationToken,byte[]> fetch,CancellationToken cancel){
            this.parts=parts;this.window=window;this.fetch=fetch;
            stop=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        }
        public void Select(long start,long length){
            if(start<position)throw new InvalidDataException();
            position=start;left=length;
        }
        void Next(){
            while(pending.Count<window && started<parts.Count){
                var part=parts[started++];
                pending.Enqueue(Task.Factory.StartNew(()=>fetch(part,stop.Token),CancellationToken.None,
                    TaskCreationOptions.LongRunning,TaskScheduler.Default));
            }
            if(pending.Count==0)throw new InvalidDataException();
            data=null;
            data=pending.Dequeue().GetAwaiter().GetResult();
            index++;
        }
        public override int Read(byte[] buffer,int offset,int count){
            if(left==0 || count==0)return 0;
            while(index<0 || position>=parts[index].Start+parts[index].Size)Next();
            long at=position-parts[index].Start;
            if(at<0)throw new InvalidDataException();
            int n=(int)Math.Min(Math.Min(count,left),data.Length-at);
            Buffer.BlockCopy(data,(int)at,buffer,offset,n);
            position+=n;left-=n;
            return n;
        }
        protected override void Dispose(bool disposing){
            stop.Cancel();
            foreach(var task in pending)
                try{task.Wait();}catch(AggregateException){}
            pending.Clear();
            base.Dispose(disposing);
        }
        public override bool CanRead {get{return true;}}
        public override bool CanSeek {get{return false;}}
        public override bool CanWrite {get{return false;}}
        public override long Length {get{throw new NotSupportedException();}}
        public override long Position {get{return position;}set{throw new NotSupportedException();}}
        public override void Flush(){}
        public override long Seek(long offset,SeekOrigin origin){throw new NotSupportedException();}
        public override void SetLength(long value){throw new NotSupportedException();}
        public override void Write(byte[] buffer,int offset,int count){throw new NotSupportedException();}
    }
}
