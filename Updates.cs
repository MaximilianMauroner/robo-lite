using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Diagnostics;

public sealed class UpdateProfile {
    public string Target,Package,Title,Url,Asset,Version,ETag;
    public long Code;
    public bool Check=true,Automatic;
    public int Kind; // 0 = APK, 1 = GitHub, 2 = JSON
    public override string ToString(){return String.IsNullOrEmpty(Package)?"Neue Einrichtung":Title+" · "+Package+" · "+Target;}
    public static UpdateProfile From(string url){
        var profile=new UpdateProfile{Url=url};
        Uri uri;
        if(Uri.TryCreate(url,UriKind.Absolute,out uri)){
            if(uri.Host=="github.com" && Regex.IsMatch(uri.AbsolutePath,@"^/[^/]+/[^/]+(/releases(/latest)?)?/?$"))profile.Kind=1;
            else if(uri.AbsolutePath.EndsWith(".json",StringComparison.OrdinalIgnoreCase))profile.Kind=2;
        }
        return profile;
    }
    static string Folder {get{return Path.Combine(Bootstrap.Folder,"Updates");}}
    static string PathFor(string target,string package){
        using(var sha=SHA256.Create())
            return Path.Combine(Folder,BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(target+"\n"+package)))+".json");
    }
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=2097152,RecursionLimit=32};}
    static T Parse<T>(string text,Problem invalid){
        try{return Json().Deserialize<T>(text);}
        catch(ArgumentException){throw invalid.Fail();}
        catch(InvalidOperationException){throw invalid.Fail();}
        catch(FormatException){throw invalid.Fail();}
        catch(OverflowException){throw invalid.Fail();}
    }
    public void Save(){
        Directory.CreateDirectory(Folder);
        string file=PathFor(Target,Package),tmp=file+"."+Guid.NewGuid();
        try{
            File.WriteAllText(tmp,Json().Serialize(this));
            if(File.Exists(file))File.Replace(tmp,file,null);
            else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public static UpdateProfile Load(string target,string package){
        string file=PathFor(target,package);
        if(!File.Exists(file))return null;
        var p=Parse<UpdateProfile>(File.ReadAllText(file),Errors.UpdateSettings);
        if(p==null || p.Package!=package || p.Target!=target)throw Errors.UpdateSettings.Fail();
        return p;
    }
    public static IEnumerable<UpdateProfile> Profiles(){
        if(!Directory.Exists(Folder))yield break;
        foreach(string file in Directory.GetFiles(Folder,"*.json")){
            UpdateProfile p;
            try{p=Parse<UpdateProfile>(File.ReadAllText(file),Errors.UpdateSettings);}
            catch(Exception){continue;}
            if(p!=null && p.Package!=null && p.Target!=null && PathFor(p.Target,p.Package)==file)yield return p;
        }
    }
    static Uri Https(string url){
        Uri u;
        if(!Uri.TryCreate(url,UriKind.Absolute,out u)||u.Scheme!="https"||u.UserInfo!="")
            throw Errors.Link.Fail();
        if(Manusa.StoreLink(u))throw Errors.PlayStore.Fail();
        return u;
    }
    internal bool Pure {get{return Package==Manusa.Package && Kind==0 && Url==Manusa.Latest;}}
    internal bool NeedsConfirmation {get{return Pure || !Automatic;}}
    internal string CacheTag {get{return Pure && Code==1090700 && String.IsNullOrEmpty(ETag)?Manusa.Tag197:ETag;}}
    internal static bool Slow(long bytes,long milliseconds){
        // Measure the beginning of the real download, without a separate speed test.
        return milliseconds>=2000 && bytes*1000 < 128L*1024*milliseconds;
    }
    public Uri Validate(){
        var url=Https(Url);
        if(Kind==1){
            var m=Regex.Match(url.AbsolutePath,@"^/([a-zA-Z0-9_.-]+/[a-zA-Z0-9_.-]+)(/releases(/latest)?)?/?$");
            if(url.Host!="github.com" || !m.Success)throw Errors.Repository.Fail();
            return new Uri("https://api.github.com/repos/"+m.Groups[1].Value+"/releases/latest");
        }
        if(Kind!=0 && Kind!=2)throw Errors.UpdateSettings.Fail();
        return url;
    }
    public sealed class Release {
        public sealed class Item {public string name{get;set;} public string browser_download_url{get;set;} public long id{get;set;} }
        public Item[] assets{get;set;}
        public string url{get;set;}
        public long versionCode{get;set;}
        public string sha256{get;set;}
    }
    public Uri Resolve(Release release,out string identity){
        identity=null;
        if(Kind==2){
            if(String.IsNullOrWhiteSpace(release.url))throw Errors.Metadata.Fail();
            return Https(release.url);
        }
        string result=null;
        foreach(var a in release.assets??new Release.Item[0]){
            if(String.IsNullOrEmpty(a.name)||!a.name.EndsWith(".apk",StringComparison.OrdinalIgnoreCase))continue;
            if(!String.IsNullOrEmpty(Asset) && !Regex.IsMatch(a.name,"^"+Regex.Escape(Asset).Replace(@"\*",".*")+"$",RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(200)))continue;
            if(result!=null)throw Errors.Ambiguous.Fail();
            result=a.browser_download_url;
            if(a.id>0)identity="github-"+a.id;
        }
        if(result==null)throw Errors.NoAsset.Fail();
        return Https(result);
    }
    public bool Download(string path,CancellationToken cancel,bool initial=false,Action<string,int> progress=null){
        Uri url=Validate();
        Release release=null;
        string identity=null;
        string tag=initial?null:CacheTag;

        if(Kind!=0){
            using(var meta=new MemoryStream()){
                string unused=null;
                Transfer.Get(url,meta,2097152,cancel,ref unused,false,progress,"Versionsinformationen");
                release=Parse<Release>(Encoding.UTF8.GetString(meta.ToArray()).TrimStart('\ufeff'),Errors.Metadata);
                if(release==null)throw Errors.Metadata.Fail();
            }
            if(Kind==2 && release.versionCode<=0)throw Errors.Metadata.Fail();
            if(!initial && Kind==2 && release.versionCode<=Code)return false;
            url=Resolve(release,out identity);
            if(identity!=null && tag==identity)return false;
            tag=null;
        }
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
            if(!Transfer.Get(url,stream,1073741824,cancel,ref tag,Pure,progress,patient:initial))return false;
            if(progress!=null)progress("Die App wird geprüft …",-1);
            string expected=initial && Pure?Manusa.TestedHash:Kind==2?release.sha256:null;
            if(!String.IsNullOrEmpty(expected)){
                stream.Position=0;
                using(var sha=SHA256.Create())
                    if(!String.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-",""),expected,StringComparison.OrdinalIgnoreCase))
                        throw (initial && Pure?Errors.EsatChanged:Errors.Integrity).Fail();
            }
        }
        var info=Apk.Read(path);
        if(Kind==2 && info.Code!=release.versionCode)throw Errors.VersionMismatch.Fail();
        if(!initial && info.Package!=Package)throw Errors.WrongApp.Fail();
        ETag=identity??tag;
        return initial || info.Code>Code;
    }
}

// A candidate lives only for the current check. Do not retain APKs or partially downloaded files.
sealed class UpdateCheck : IDisposable {
    public readonly UpdateProfile Profile;
    public readonly string FileName=Path.Combine(Path.GetTempPath(),"RoboLite-"+Guid.NewGuid()+".apk");
    public Apk.Info Candidate;
    public UpdateCheck(UpdateProfile profile){Profile=profile;}
    public void Search(CancellationToken token,Action<string,int> progress=null){
        if(Profile.Download(FileName,token,false,progress))Candidate=Apk.Read(FileName);
    }
    public void Apply(AndroidSession session){
        if(Candidate==null)throw Errors.NotNewer.Fail();
        session.Update(Profile.Package,FileName);
        Profile.Code=Candidate.Code;
        Profile.Version=Candidate.Version;
        Profile.Save();
    }
    public static async Task Run(string target,string package,AndroidSession session,CancellationToken cancel,
                                 Func<Task> showWindow,Func<string,bool> confirm){
        UpdateProfile profile=null;
        try{profile=UpdateProfile.Load(target,package);}
        catch(Exception ex){Debug.WriteLine(ex.Message);}
        if(profile==null || !profile.Check || String.IsNullOrEmpty(profile.Url)){
            await showWindow();
            return;
        }
        using(var job=new UpdateCheck(profile))
        using(var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
            var search=Task.Run(async ()=>{
                try{
                    // Avoid competing with eSAT's cold start for CPU, disk and network.
                    if(package==Manusa.Package)await Task.Delay(8000,stop.Token);
                    job.Search(stop.Token);return true;
                }
                catch(Exception ex){Debug.WriteLine(ex.Message);return false;}
            });
            Exception failure=null;
            try{await showWindow();}
            catch(Exception ex){failure=ex;}
            if(!search.IsCompleted)stop.Cancel();
            bool success=await search;
            if(failure!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            if(cancel.IsCancellationRequested || !success || job.Candidate==null)return;
            // Respect settings changed while the window was open.
            var current=UpdateProfile.Load(target,package);
            if(current==null || !current.Check || current.Url!=profile.Url ||
                current.Kind!=profile.Kind || current.Asset!=profile.Asset)return;
            profile.Automatic=current.Automatic;
            if(profile.NeedsConfirmation && !confirm(job.Candidate.Version))return;
            await Task.Run(()=>job.Apply(session));
        }
    }
    public void Dispose(){try{File.Delete(FileName);}catch(IOException){}catch(UnauthorizedAccessException){}}
}
