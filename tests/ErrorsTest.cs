using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Collections.Generic;

class ErrorsTest {
    static int checks;
    static void Expect(int code,Problem problem){
        if(problem.Code!=code || !problem.Text.StartsWith("Fehler "+code+" · ") ||
           problem.Text.Contains("secret"))throw new Exception("Bad mapping for "+code);
        checks++;
    }
    static void Throws(int code,Action action){
        try{action();}
        catch(Exception ex){Expect(code,Errors.Describe(ex));return;}
        throw new Exception("Missing error "+code);
    }
    // A pinned archive must unpack exactly, in any arrival order, and reject changed bytes.
    static void ArchiveTests(string local){
        var random=new Random(7);
        var big=new byte[300000];random.NextBytes(big);
        for(int i=0;i<200000;i++)big[i]=(byte)(i/1000);
        var packed=new MemoryStream();
        using(var deflate=new System.IO.Compression.DeflateStream(packed,CompressionMode.Compress,true))deflate.Write(big,0,big.Length);
        var body=packed.ToArray();
        // Layout: 10 unused bytes, the packed file, 5 unused bytes, a stored file.
        var raw=new byte[10+body.Length+5+4];
        Buffer.BlockCopy(body,0,raw,10,body.Length);
        int text=10+body.Length+5;
        raw[text]=(byte)'d';raw[text+1]=(byte)'o';raw[text+2]=(byte)'o';raw[text+3]=(byte)'r';
        var ranges=new List<string>();
        for(int at=10;at<raw.Length;at+=20000){
            int size=Math.Min(20000,raw.Length-at);
            using(var sha=System.Security.Cryptography.SHA256.Create())
                ranges.Add(at+"|"+size+"|"+BitConverter.ToString(sha.ComputeHash(raw,at,size)).Replace("-",""));
        }
        var files=new[]{"top/sub/big.bin|10|"+body.Length+"|"+big.Length+"|8","top/empty|"+text+"|0|0|0","top/door.txt|"+text+"|4|4|0"};
        var archive=new Archive("test",raw.Length,files,ranges.ToArray());
        int calls=0;
        Func<Archive.Part,System.Threading.CancellationToken,byte[]> fetch=(part,token)=>{
            System.Threading.Thread.Sleep(System.Threading.Interlocked.Increment(ref calls)%3*15);
            var data=new byte[part.Size];Buffer.BlockCopy(raw,(int)part.Start,data,0,part.Size);
            if(!Archive.Valid(data,part.Hash))throw Errors.Integrity.Fail();
            return data;
        };
        var folder=Path.Combine(local,"archive");
        archive.Unpack(folder,3,fetch,System.Threading.CancellationToken.None);
        var result=File.ReadAllBytes(Path.Combine(folder,"top","sub","big.bin"));
        if(!System.Linq.Enumerable.SequenceEqual(result,big) || calls!=ranges.Count ||
            new FileInfo(Path.Combine(folder,"top","empty")).Length!=0 ||
            File.ReadAllText(Path.Combine(folder,"top","door.txt"))!="door")throw new Exception("Parallel unpack");
        raw[40000]^=1;
        Throws(36,()=>archive.Unpack(folder+"2",3,fetch,System.Threading.CancellationToken.None));
        raw[40000]^=1;
        using(var stop=new System.Threading.CancellationTokenSource()){
            stop.Cancel();
            try{archive.Unpack(folder+"3",3,fetch,stop.Token);throw new Exception("Not cancelled");}
            catch(OperationCanceledException){}
        }
        // The original failure wins over the cancellation it causes elsewhere.
        Throws(29,()=>Bootstrap.Together(System.Threading.CancellationToken.None,
            token=>{throw Errors.Incomplete.Fail();},
            token=>{token.WaitHandle.WaitOne(5000);token.ThrowIfCancellationRequested();}));
        if(Packages.Emulator.Bytes>=Packages.Emulator.Length/3 || Packages.Android14.Bytes>Packages.Android14.Length)
            throw new Exception("Package pins");
        if(AndroidSession.CoresIn("77",77)!=2 || AndroidSession.CoresIn("77/4",77)!=4 || AndroidSession.CoresIn("78/4",77)!=0 || AndroidSession.CoresIn("77/9",77)!=0 || AndroidSession.CoresIn("",77)!=0)throw new Exception("saved session marker");
        if(AppLifetime.NewDisplay("[server] INFO: New display: 720x1280/160 (id=12)")!=12 || AppLifetime.NewDisplay("INFO: Renderer: direct3d")!=-1 || AppLifetime.NewDisplay(null)!=-1)throw new Exception("window display");
        if(!AppLifetime.Skipped("[server] ERROR: No known display id to start app \"org.example.demo\"") || AppLifetime.Skipped(null))throw new Exception("skipped start");
        if(!AppLifetime.Dropped("WARN: Device disconnected") || AppLifetime.Dropped(null))throw new Exception("dropped connection");
        // scrcpy ends two seconds after a drop. Earlier means that the user closed the window.
        if(AppLifetime.ClosedByUser(10,12.1) || !AppLifetime.ClosedByUser(10,10.8) || !AppLifetime.ClosedByUser(0,99))throw new Exception("closed by user");
        if(AndroidSession.CoresFor(2)!=2 || AndroidSession.CoresFor(4)!=2 || AndroidSession.CoresFor(8)!=4 || AndroidSession.CoresFor(16)!=4)
            throw new Exception("Android cores");
        checks+=5;
    }
    // Reads of missing blocks wait, move their segment to the front and return exact data.
    static void LiveImageTests(string local){
        const int count=6,each=40000;
        var image=new byte[count*each];new Random(11).NextBytes(image);
        var packed=new MemoryStream();
        var rows=new List<string>();
        for(int i=0;i<count;i++){
            rows.Add(packed.Length+"|"+i*each+"|"+i);
            // One stored block for each segment. Only the last one ends the stream.
            packed.WriteByte((byte)(i==count-1?1:0));
            packed.WriteByte(each&255);packed.WriteByte(each>>8);
            packed.WriteByte((byte)(255-(each&255)));packed.WriteByte((byte)(255-(each>>8)));
            packed.Write(image,i*each,each);
        }
        var body=packed.ToArray();
        string path=Path.Combine(local,"live.img"),holder=Path.Combine(local,"holder.img");
        var order=new List<long>();
        var asked=new System.Threading.ManualResetEvent(false);
        LiveImage.Create(path,image.Length);
        using(var live=new LiveImage(path,body.Length,image.Length,rows.ToArray())){
            int port=live.Serve();
            LiveImage.Placeholder(holder,image.Length,port);LiveImage.Stamp(path);
            if(new FileInfo(holder).Length!=Math.Max(image.Length,3*65536) && new FileInfo(holder).Length!=image.Length)throw new Exception("Placeholder size");
            if(File.GetLastWriteTimeUtc(holder)!=File.GetLastWriteTimeUtc(path))throw new Exception("Placeholder date");
            var fill=System.Threading.Tasks.Task.Run(()=>live.Fill(1,(from,to,token)=>{
                lock(order)order.Add(from);
                asked.WaitOne(5000);
                return new MemoryStream(body,(int)from,(int)(to-from));
            },System.Threading.CancellationToken.None));
            using(var client=new System.Net.Sockets.TcpClient("127.0.0.1",port)){
                var net=client.GetStream();net.ReadTimeout=10000;
                Func<int,byte[]> read=n=>{var b=new byte[n];for(int at=0,k;at<n;at+=k)if((k=net.Read(b,at,n-at))==0)throw new Exception("Closed");return b;};
                if(System.Text.Encoding.ASCII.GetString(read(152),0,8)!="NBDMAGIC")throw new Exception("Greeting");
                // Across the border of the last two segments, while the first is still blocked.
                int offset=(count-1)*each-1000;
                Action<int,int> ask=(at,n)=>net.Write(new byte[]{0x25,0x60,0x95,0x13,0,0,0,0,1,2,3,4,5,6,7,8,0,0,0,0,
                    (byte)(at>>24),(byte)(at>>16),(byte)(at>>8),(byte)at,(byte)(n>>24),(byte)(n>>16),(byte)(n>>8),(byte)n},0,28);
                ask(offset,3000);
                System.Threading.Thread.Sleep(300);
                if(net.DataAvailable)throw new Exception("Answered before the data arrived");
                asked.Set();
                var head=read(16);var data=read(3000);
                if(head[7]!=0 || head[8]!=1 || head[15]!=8)throw new Exception("Reply");
                for(int i=0;i<3000;i++)if(data[i]!=image[offset+i])throw new Exception("Live data");
                if(order.Count<2 || order[1]!=long.Parse(rows[count-2].Split('|')[0]))throw new Exception("Waiting read was not preferred");
                ask(image.Length-10,20);
                if(read(16)[7]!=22)throw new Exception("Read past the end");
            }
            fill.Wait();
        }
        if(!System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(path),image))throw new Exception("Finished image");
        long last=-1;
        foreach(string row in Packages.Android14Live){
            long at=long.Parse(row.Split('|')[0]);
            if(at<=last)throw new Exception("Segment order");
            last=at;
        }
        checks+=5;
    }
    // A dropped or damaged part is fetched again. Refused ranges and missing files are not.
    static void ReconnectTests(){
        var data=new byte[50000];new Random(3).NextBytes(data);
        string hash;
        using(var sha=System.Security.Cryptography.SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(data,1000,40000)).Replace("-","");
        var free=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0);free.Start();
        int port=((IPEndPoint)free.LocalEndpoint).Port;free.Stop();
        using(var server=new HttpListener()){
            server.Prefixes.Add("http://localhost:"+port+"/");server.Start();
            int flaky=0,missing=0;
            string range=null;
            var thread=new System.Threading.Thread(()=>{
                try{
                    while(true){
                        var c=server.GetContext();
                        string path=c.Request.Url.AbsolutePath;
                        if(path=="/missing"){missing++;c.Response.StatusCode=404;c.Response.Close();continue;}
                        if(path=="/whole"){c.Response.Close(data,false);continue;}
                        range=c.Request.Headers["Range"];
                        flaky++;
                        c.Response.StatusCode=206;
                        c.Response.ContentLength64=40000;
                        var part=new byte[40000];Buffer.BlockCopy(data,1000,part,0,40000);
                        if(flaky==1){c.Response.OutputStream.Write(part,0,20000);c.Response.OutputStream.Flush();c.Response.Abort();continue;}
                        if(flaky==2)part[7]^=1;
                        c.Response.Close(part,false);
                    }
                }catch(HttpListenerException){}catch(ObjectDisposedException){}
            }){IsBackground=true};
            thread.Start();
            string last="";
            var meter=new DownloadMeter((m,v)=>last=m,"Test");meter.Expect(40000);
            var want=new Archive.Part{Start=1000,Size=40000,Hash=hash};
            Func<string,byte[]> get=path=>Archive.Fetch(new Uri("http://localhost:"+port+path),want,meter,System.Threading.CancellationToken.None);
            var result=get("/flaky");
            if(flaky!=3 || range!="bytes=1000-40999" || !Archive.Valid(result,hash) || !last.Contains("gespeichert"))
                throw new Exception("Reconnect "+flaky+" "+range+" "+last);
            bool refused=false;
            try{get("/whole");}catch(RangeUnsupported){refused=true;}
            if(!refused)throw new Exception("Range fallback");
            Throws(22,()=>get("/missing"));
            if(missing!=1)throw new Exception("Missing file retried");
            checks+=3;
        }
    }
    static void Main(){
        var local=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(local);
        try{
            var program=Directory.CreateDirectory(Path.Combine(local,"Programs")).FullName;
            var data=Path.Combine(local,"SizeTest");
            File.WriteAllBytes(Path.Combine(program,"RoboLite.exe"),new byte[1025]);
            if(InstalledSize.KiB(program,data)!=2)throw new Exception("Initial size");
            var avd=Directory.CreateDirectory(Path.Combine(data,"Android","avd","demo.avd")).FullName;
            var disk=Path.Combine(avd,"userdata.img");
            File.WriteAllBytes(disk,new byte[4095]);
            File.WriteAllBytes(Path.Combine(local,"external.apk"),new byte[2048]);
            if(InstalledSize.KiB(program,data)!=5)throw new Exception("Profile size");
            File.Delete(disk);
            if(InstalledSize.KiB(program,data)!=2)throw new Exception("Removed data");
            checks+=3;
            if(Manusa.PreparedFile(local)!=null)throw new Exception("Unexpected APK");
            string staged=Path.Combine(local,"Manusa-eSAT.apk");
            File.WriteAllText(staged,"not a real APK");
            if(Manusa.PreparedFile(local)!=staged)throw new Exception("Prepared APK");
            Throws(57,()=>Apk.Read(Manusa.PreparedFile(local)));
            var landscape=new System.Drawing.Rectangle(0,0,1024,768);
            if(AppWindow.Display(landscape,96,Manusa.Package)!=" --new-display=480x640/160" ||
               AppWindow.Display(new System.Drawing.Rectangle(0,0,768,1024),144,Manusa.Package)!=" --new-display=640x856/240" ||
               !AppWindow.Display(landscape,96,"org.example.demo").Contains(" --flex-display"))
                throw new Exception("Display orientation");
            checks+=3;
            var surface=new System.Drawing.Rectangle(0,0,2736,1824);
            if(AppWindow.Display(surface,192,Manusa.Package)!=" --new-display=960x1280/268")
                throw new Exception("Surface virtual display budget");
            string taskbarId=Taskbar.Id("RoboLite_API34",Manusa.Package);
            if(taskbarId.Length>128 || taskbarId!=Taskbar.Id("RoboLite_API34",Manusa.Package) ||
                taskbarId==Taskbar.Id("RoboLite_Google34",Manusa.Package) || taskbarId==Taskbar.Id("RoboLite_API34","com.other"))
                throw new Exception("Taskbar grouping");
            string removed="I/wm_task_removed(  508): [9,9,3,removeChild, last child = ActivityRecord{5df49db u0 com.v2msoft.esat2019/.ui.activities.LoginActivity t-1 f}} in Task{c1def9a #9 type=standard A=10141:com.v2msoft.esat2019}]";
            if(AppLifetime.RemovedDisplay(removed,Manusa.Package)!=3 ||
                AppLifetime.RemovedDisplay(removed,"com.v2msoft.esat")!=-1 ||
                AppLifetime.RemovedDisplay(removed.Replace("9,9,3","9,9,0"),Manusa.Package)!=-1 ||
                AppLifetime.RemovedDisplay(removed.Replace("wm_task_removed","wm_finish_activity"),Manusa.Package)!=-1)
                throw new Exception("Unrelated task removed");
            const string empty="ACTIVITY MANAGER ACTIVITIES (dumpsys activity activities)\r\nDisplay #3 (activities from top to bottom):\r\n";
            const string other="Display #0 (activities from top to bottom):\r\n  * Task{home}";
            if(!AppLifetime.Empty(empty+other,3) ||
                !AppLifetime.Empty(empty+"  topDisplayFocusedRootTask=Task{home}",3) ||
                AppLifetime.Empty(empty+"  * Task{permission}\n"+other,3) ||
                AppLifetime.Empty(empty+"  * Hist  #0: ActivityRecord{paused}\n"+other,3) ||
                AppLifetime.Empty(empty+other,2) || AppLifetime.Empty(empty,3) || AppLifetime.Empty("",3))
                throw new Exception("Empty display validation");
            checks+=4;
            Manusa.CheckPackage("com.v2msoft.esat2019");
            Throws(70,()=>Manusa.CheckPackage("com.v2msoft.selector_android"));
            Throws(70,()=>Manusa.CheckPackage("com.v2msoft.esat2019.other"));
            Throws(71,()=>UpdateProfile.From("https://play.google.com/store/apps/details?id=com.v2msoft.esat2019").Validate());
            if(!AppTitle.Valid(Manusa.Title) || AppTitle.Valid("..") || AppTitle.Valid("Name."))
                throw new Exception("Invalid shortcut title");
            var first=Manusa.FirstDownload();
            if(!first.Pure || first.Check || !first.NeedsConfirmation)throw new Exception("Opt-in required");
            if(!Transfer.Matches("bytes 5-9/10",5,10,5) ||
                Transfer.Matches("bytes 4-9/10",5,10,6) || Transfer.Matches("bytes 5-9/11",5,10,5) ||
                Transfer.Matches("bytes 5-9/10",5,10,4) || Transfer.Matches(null,5,10,5))
                throw new Exception("Resume validation");
            string eta=null;
            WorkProgress.Transfer((msg,value)=>{if(value==50)eta=msg;},"Test",5000000,10000000,0,3000);
            if(eta==null || eta!="Test\nDer Download dauert noch ein paar Sekunden")throw new Exception("Download time");
            if(WorkProgress.Roughly(30)!="Der Download dauert noch etwa eine halbe Minute" || WorkProgress.Roughly(50)!="Der Download dauert noch etwa 1 Minute" || WorkProgress.Roughly(100)!="Der Download dauert noch etwa 2 Minuten")throw new Exception("Rounded time");
            string stalled=WorkProgress.Stalled("Android wird heruntergeladen\nNoch etwa 1 Minute",7);
            if(!stalled.StartsWith("Android wird heruntergeladen\n") || !stalled.Contains("7 Sek.") || stalled.Contains("Minute"))throw new Exception("Stalled download");
            var owned=Path.Combine(local,"owned");
            var files=Directory.CreateDirectory(Path.Combine(owned,"Android","emulator"));
            File.WriteAllText(Path.Combine(files.FullName,"test"),"managed");
            var keep=Path.Combine(owned,"personal.apk");
            File.WriteAllText(keep,"personal");
            Directory.CreateDirectory(Path.Combine(owned,"Android",Guid.NewGuid().ToString("N"),"files")); // power loss during a download
            foreach(string held in new[]{"Sitzung-RoboLite_API34.lock","Einrichtung.lock"})File.WriteAllText(Path.Combine(owned,"Android",held),"");
            Removal.Data(owned,"RoboLite");
            if(Directory.Exists(files.FullName) || !File.Exists(keep) || Directory.Exists(Path.Combine(owned,"Android")))throw new Exception("Cleanup scope");
            checks+=4;
            var pure=new UpdateProfile{Package=Manusa.Package,Url=Manusa.Latest,Code=1090700,Automatic=true};
            if(!pure.Pure || !pure.NeedsConfirmation || pure.Validate().Host!="d.apkpure.net" ||
                pure.CacheTag!=Manusa.Tag197)throw new Exception("APKPure defaults");
            pure.Code=1090600;
            if(pure.CacheTag!=null)throw new Exception("Wrong version cached");
            pure.ETag="tag";
            if(pure.CacheTag!="tag")throw new Exception("Stored tag");
            pure.Package="org.example.demo";
            if(pure.Pure)throw new Exception("Not eSAT");
            if(UpdateProfile.Slow(1,1999) || UpdateProfile.Slow(262144,2000) ||
               !UpdateProfile.Slow(262143,2000) || !UpdateProfile.Slow(1024,5000))
                throw new Exception("Speed threshold");
            if(Transfer.GivesUp(true,true) || !Transfer.GivesUp(true,false) || Transfer.GivesUp(false,false))
                throw new Exception("First download must not give up");
            checks+=5;
            var source=UpdateProfile.From("https://example.org/eSAT.apk");
            if(!source.Check || source.Automatic || source.Validate().Host!="example.org")
                throw new Exception("Update defaults");
            checks+=5;
            if(Bootstrap.StorageId(local)!="RoboLite")throw new Exception("Fresh install");
            Directory.CreateDirectory(Path.Combine(local,"DoorAppLite"));
            if(Bootstrap.StorageId(local)!="DoorAppLite")throw new Exception("Legacy install");
            Directory.CreateDirectory(Path.Combine(local,"RoboLite"));
            if(Bootstrap.StorageId(local)!="RoboLite")throw new Exception("Existing Robo-Lite install");
            checks+=3;
            ArchiveTests(local);
            LiveImageTests(local);
            ReconnectTests();
        }finally{Directory.Delete(local,true);}
        var ids=new HashSet<int>();
        foreach(var field in typeof(Errors).GetFields(BindingFlags.Static|BindingFlags.Public)){
            var problem=(Problem)field.GetValue(null);
            if(!ids.Add(problem.Code))throw new Exception("Duplicate number");
            Expect(problem.Code,Errors.Describe(problem.Fail()));
        }
        Expect(10,Errors.Link);
        Expect(20,Errors.Describe(new WebException("secret",WebExceptionStatus.ConnectFailure)));
        Expect(21,Errors.Describe(new WebException("secret",WebExceptionStatus.Timeout)));
        Expect(22,Errors.Http(HttpStatusCode.NotFound));
        Expect(23,Errors.Http(HttpStatusCode.Forbidden));
        Expect(24,Errors.Http((HttpStatusCode)429));
        Expect(25,Errors.Describe(new WebException("secret",WebExceptionStatus.TrustFailure)));
        Expect(30,Errors.Describe(new System.ComponentModel.Win32Exception(112)));
        Expect(31,Errors.Describe(new UnauthorizedAccessException("secret")));
        Expect(32,Errors.Describe(new System.ComponentModel.Win32Exception(32)));
        Expect(44,Errors.Android("secret"));
        Expect(51,Errors.Android("Failure [INSTALL_FAILED_UPDATE_INCOMPATIBLE: secret]"));
        Expect(52,Errors.Android("INSTALL_FAILED_INSUFFICIENT_STORAGE"));
        Expect(53,Errors.Android("INSTALL_FAILED_VERSION_DOWNGRADE"));
        Expect(54,Errors.Android("INSTALL_FAILED_NO_MATCHING_ABIS"));
        Expect(57,Errors.Android("INSTALL_PARSE_FAILED_NOT_APK"));
        Expect(99,Errors.Describe(new Exception("secret")));
        Throws(10,()=>UpdateProfile.From("http://example.org/secret").Validate());
        Throws(61,()=>new UpdateProfile{Kind=1,Url="https://example.org/secret"}.Validate());
        var gh=UpdateProfile.From("https://github.com/example/project");
        var asset=new UpdateProfile.Release.Item{name="app.apk",browser_download_url="https://example.org/app.apk"};
        string id;
        Throws(62,()=>gh.Resolve(new UpdateProfile.Release{assets=new[]{asset,asset}},out id));
        Throws(63,()=>gh.Resolve(new UpdateProfile.Release(),out id));
        var file=Path.GetTempFileName();
        try{
            File.WriteAllText(file,"not a real APK");
            Throws(57,()=>Apk.Read(file));
            File.Delete(file);
            using(var zip=ZipFile.Open(file,ZipArchiveMode.Create))zip.CreateEntry("wrong.txt");
            Throws(57,()=>Apk.Read(file));
            File.Delete(file);
            using(var zip=ZipFile.Open(file,ZipArchiveMode.Create))zip.CreateEntry("AndroidManifest.xml");
            Throws(57,()=>Apk.Read(file));
        }finally{File.Delete(file);}
        Console.WriteLine("{0} codes, {1} checks passed",ids.Count,checks);
    }
}
