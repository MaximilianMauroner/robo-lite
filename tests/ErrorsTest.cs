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
    static void Main(){
        var local=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(local);
        try{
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
            if(eta==null || !eta.Contains("Noch ca. 3 Sek."))throw new Exception("Download time");
            var owned=Path.Combine(local,"owned");
            var files=Directory.CreateDirectory(Path.Combine(owned,"Android","emulator"));
            File.WriteAllText(Path.Combine(files.FullName,"test"),"managed");
            var keep=Path.Combine(owned,"personal.apk");
            File.WriteAllText(keep,"personal");
            Removal.Data(owned,"RoboLite");
            if(Directory.Exists(files.FullName) || !File.Exists(keep))throw new Exception("Cleanup scope");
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
