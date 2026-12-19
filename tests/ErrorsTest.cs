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
