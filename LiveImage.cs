using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

// Unpacks one large image in independent segments and lets the emulator read it meanwhile.
// A read of a missing block waits for that block and moves its segment to the front.
sealed class LiveImage : IDisposable {
    sealed class Segment {public long Packed,PackedEnd,Start,End,Done;public int Rank;public bool Taken,Wanted;}
    readonly List<Segment> segments=new List<Segment>();
    readonly object gate=new object();
    readonly string path;
    readonly long size;
    TcpListener server;
    volatile bool closed;
    public LiveImage(string path,long packed,long size,string[] rows){
        this.path=path;this.size=size;
        foreach(string row in rows){
            var f=row.Split('|');
            segments.Add(new Segment{Packed=Int64.Parse(f[0]),Start=Int64.Parse(f[1]),Rank=Int32.Parse(f[2])});
        }
        for(int i=0;i<segments.Count;i++){
            bool last=i==segments.Count-1;
            segments[i].PackedEnd=last?packed:segments[i+1].Packed;
            segments[i].End=last?size:segments[i+1].Start;
            segments[i].Done=segments[i].Start;
        }
    }
    [DllImport("kernel32.dll")]
    static extern bool DeviceIoControl(SafeFileHandle h,uint code,IntPtr input,int inputSize,IntPtr output,int outputSize,out int written,IntPtr overlapped);
    // Sparse, so that Windows need not write zeros up to a segment that arrives early.
    static void Extend(FileStream file,long size){
        int written;
        try{DeviceIoControl(file.SafeFileHandle,0x900C4,IntPtr.Zero,0,IntPtr.Zero,0,out written,IntPtr.Zero);} // FSCTL_SET_SPARSE
        catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        file.SetLength(size);
    }
    public static void Create(string path,long size){
        using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write))Extend(file,size);
    }
    // The emulator discards a saved session when the size or date of its image changes.
    // The placeholder and the finished image therefore share both.
    public static void Stamp(string path){File.SetLastWriteTimeUtc(path,new DateTime(2008,1,1,0,0,0,DateTimeKind.Utc));}
    // An empty qcow2 disk that forwards every read to the server below.
    public static void Placeholder(string path,long size,int port){
        const int cluster=65536;
        var origin=Encoding.ASCII.GetBytes("nbd:127.0.0.1:"+port);
        var head=new byte[3*cluster];
        Put(head,0,0x514649fb,4);Put(head,4,3,4);                   // "QFI\xfb", version 3
        Put(head,8,128,8);Put(head,16,(ulong)origin.Length,4);      // origin of missing blocks
        Put(head,20,16,4);Put(head,24,(ulong)size,8);               // 64 KB clusters
        Put(head,36,(ulong)((size+(8192L*cluster)-1)/(8192L*cluster)),4);Put(head,40,3*cluster,8); // empty first-level table
        Put(head,48,cluster,8);Put(head,56,1,4);                    // reference counts
        Put(head,96,4,4);Put(head,100,104,4);
        Put(head,104,0xe2792aca,4);Put(head,108,3,4);Encoding.ASCII.GetBytes("raw").CopyTo(head,112);
        // A zero header extension ends the list before the origin at byte 128.
        origin.CopyTo(head,128);
        Put(head,cluster,2*cluster,8);
        for(int i=0;i<4;i++)Put(head,2*cluster+2*i,1,2);
        using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write)){
            Extend(file,size);
            file.Position=0;
            file.Write(head,0,head.Length);
        }
        Stamp(path);
    }
    // open(from,to) returns the packed bytes of one segment, already verified.
    public void Fill(int workers,Func<long,long,CancellationToken,Stream> open,CancellationToken cancel){
        using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
            // One extra worker only fetches what Android is waiting for right now.
            var tasks=new Task[workers+1];
            for(int i=0;i<=workers;i++){
                bool urgent=i==workers;
                tasks[i]=Task.Factory.StartNew(()=>{
                    try{
                        Segment s;
                        while((s=Take(urgent,stop.Token))!=null)Unpack(s,open,stop.Token);
                    }catch(Exception){stop.Cancel();throw;}
                },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
            }
            try{Task.WaitAll(tasks);}
            catch(AggregateException ex){
                cancel.ThrowIfCancellationRequested();
                // Report the cause, not the workers that were stopped because of it.
                Exception cause=ex.Flatten().InnerExceptions[0];
                foreach(var e in ex.Flatten().InnerExceptions)if(!(e is OperationCanceledException)){cause=e;break;}
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cause).Throw();
            }
        }
    }
    Segment Take(bool urgent,CancellationToken cancel){
        lock(gate){
            while(urgent && !segments.Exists(s=>s.Wanted && !s.Taken)){
                if(!segments.Exists(s=>!s.Taken))return null;
                cancel.ThrowIfCancellationRequested();
                Monitor.Wait(gate,250);
            }
            Segment pick=null;
            foreach(var s in segments)if(!s.Taken && (pick==null || (s.Wanted && !pick.Wanted) ||
                (s.Wanted==pick.Wanted && s.Rank<pick.Rank)))pick=s;
            if(pick!=null)pick.Taken=true;
            return pick;
        }
    }
    // The pinned segments refer back to nothing but zeros. Supply those as a stored block.
    static readonly byte[] Zeros=History();
    static byte[] History(){
        var block=new byte[5+32768];
        block[2]=0x80;block[3]=0xff;block[4]=0x7f;
        return block;
    }
    void Unpack(Segment s,Func<long,long,CancellationToken,Stream> open,CancellationToken cancel){
        using(var packed=open(s.Packed,s.PackedEnd,cancel))
        using(var inflate=new DeflateStream(new Joined(Zeros,packed),CompressionMode.Decompress))
        using(var output=new FileStream(path,FileMode.Open,FileAccess.Write,FileShare.ReadWrite,1)){
            var buffer=new byte[1<<18];
            for(int skip=32768;skip>0;){
                int n=inflate.Read(buffer,0,skip);
                if(n==0)throw new InvalidDataException();
                skip-=n;
            }
            output.Position=s.Start;
            while(s.Done<s.End){
                GiveWay(s,cancel);
                int n=inflate.Read(buffer,0,(int)Math.Min(buffer.Length,s.End-s.Done));
                if(n==0)throw new InvalidDataException();
                output.Write(buffer,0,n);
                output.Flush();
                lock(gate){s.Done+=n;Monitor.PulseAll(gate);}
            }
        }
    }
    // Leave the connection to segments that Android is waiting for. The emulator kills
    // itself when a virtual CPU is stuck for 15 seconds.
    void GiveWay(Segment own,CancellationToken cancel){
        lock(gate){
            while(!own.Wanted && segments.Exists(s=>s.Wanted && s.Done<s.End)){
                cancel.ThrowIfCancellationRequested();
                Monitor.Wait(gate,250);
            }
        }
        cancel.ThrowIfCancellationRequested();
    }
    void Await(long start,long end){
        lock(gate){
            foreach(var s in segments){
                if(s.End<=start || s.Start>=end)continue;
                long need=Math.Min(end,s.End);
                while(s.Done<need){
                    if(closed)throw new IOException();
                    if(!s.Wanted){s.Wanted=true;Monitor.PulseAll(gate);}
                    Monitor.Wait(gate,1000);
                }
            }
        }
    }
    // A read-only NBD server on the loopback interface. Returns its port.
    public int Serve(){
        server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        Task.Factory.StartNew(()=>{
            try{while(true){var c=server.AcceptTcpClient();Task.Factory.StartNew(()=>Client(c),TaskCreationOptions.LongRunning);}}
            catch(SocketException){}catch(ObjectDisposedException){}catch(InvalidOperationException){}
        },TaskCreationOptions.LongRunning);
        return ((IPEndPoint)server.LocalEndpoint).Port;
    }
    static void Put(byte[] b,int at,ulong v,int n){for(int i=n-1;i>=0;i--){b[at+i]=(byte)v;v>>=8;}}
    static ulong Get(byte[] b,int at,int n){ulong v=0;for(int i=0;i<n;i++)v=v<<8|b[at+i];return v;}
    static bool Fill(Stream s,byte[] b){
        for(int at=0,n;at<b.Length;at+=n)if((n=s.Read(b,at,b.Length-at))==0)return false;
        return true;
    }
    void Client(TcpClient client){
        try{using(client){
            client.NoDelay=true;
            var net=client.GetStream();
            var hello=new byte[152];
            System.Text.Encoding.ASCII.GetBytes("NBDMAGIC").CopyTo(hello,0);
            Put(hello,8,0x420281861253UL,8);Put(hello,16,(ulong)size,8);Put(hello,24,3,4);
            net.Write(hello,0,hello.Length);
            while(true){
                var request=new byte[28];
                if(!Fill(net,request) || Get(request,0,4)!=0x25609513)return;
                ulong kind=Get(request,4,4);
                if(kind==2)return;
                long offset=(long)Get(request,16,8);uint length=(uint)Get(request,24,4);
                bool good=kind==0 && offset>=0 && length<=1<<25 && offset+length<=size;
                // One waiting read must not hold up others that can be answered.
                ThreadPool.QueueUserWorkItem(x=>Answer(net,request,good,offset,(int)length));
            }
        }}catch(IOException){}catch(ObjectDisposedException){}
    }
    void Answer(Stream net,byte[] request,bool good,long offset,int length){
        try{
            var reply=new byte[16+(good?length:0)];
            Put(reply,0,0x67446698,4);Array.Copy(request,8,reply,8,8);
            if(good){
                Await(offset,offset+length);
                using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,1)){
                    file.Position=offset;
                    for(int at=16,n;at<reply.Length;at+=n)
                        if((n=file.Read(reply,at,reply.Length-at))==0)throw new IOException();
                }
            }else Put(reply,4,22,4);
            lock(net)net.Write(reply,0,reply.Length);
        }catch(IOException){net.Dispose();}catch(ObjectDisposedException){}
    }
    public void Dispose(){
        closed=true;
        if(server!=null)server.Stop();
        lock(gate)Monitor.PulseAll(gate);
    }
    sealed class Joined : Stream {
        readonly byte[] head;readonly Stream tail;int at;
        public Joined(byte[] head,Stream tail){this.head=head;this.tail=tail;}
        public override int Read(byte[] b,int o,int c){
            if(at==head.Length)return tail.Read(b,o,c);
            int n=Math.Min(c,head.Length-at);Buffer.BlockCopy(head,at,b,o,n);at+=n;return n;
        }
        public override bool CanRead{get{return true;}} public override bool CanSeek{get{return false;}} public override bool CanWrite{get{return false;}}
        public override long Length{get{throw new NotSupportedException();}}
        public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
        public override void Flush(){} public override long Seek(long o,SeekOrigin s){throw new NotSupportedException();}
        public override void SetLength(long v){throw new NotSupportedException();} public override void Write(byte[] b,int o,int c){throw new NotSupportedException();}
    }
}
