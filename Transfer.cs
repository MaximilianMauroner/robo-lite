using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Diagnostics;
using System.Text.RegularExpressions;

// Keep partial bytes only for this operation. A conditional resume requires
// a strong validator and an exact Content-Range, never just a matching size.
static class Transfer {
    static bool Temporary(WebException ex){
        switch(ex.Status){
            case WebExceptionStatus.Timeout:case WebExceptionStatus.NameResolutionFailure:
            case WebExceptionStatus.ProxyNameResolutionFailure:case WebExceptionStatus.ConnectFailure:
            case WebExceptionStatus.ConnectionClosed:case WebExceptionStatus.ReceiveFailure:
            case WebExceptionStatus.SendFailure:case WebExceptionStatus.KeepAliveFailure:
            case WebExceptionStatus.PipelineFailure:return true;
            default:return false;
        }
    }
    internal static bool Matches(string range,long offset,long total,long length){
        var m=Regex.Match(range??"",@"\Abytes ([0-9]+)-([0-9]+)/([0-9]+)\z");
        long start,end,size;
        return m.Success && long.TryParse(m.Groups[1].Value,out start) &&
            long.TryParse(m.Groups[2].Value,out end) && long.TryParse(m.Groups[3].Value,out size) &&
            start==offset && start<=end && end==size-1 && total==size &&
            (length<0 || length==size-offset);
    }
    internal static bool GivesUp(bool pure,bool patient){return pure && !patient;}
    static void Reset(Stream output){output.SetLength(0);output.Position=0;}
    public static bool Get(Uri origin,Stream output,long limit,CancellationToken cancel,ref string etag,
                           bool pure=false,Action<string,int> progress=null,string label="App herunterladen",long expected=-1,bool patient=false){
        // A background update gives up on slow connections. The first setup shares its
        // connection with the Android download and keeps going.
        bool hurry=GivesUp(pure,patient);
        string validator=null;
        long total=-1;
        const int retries=5;
        for(int attempt=0;;attempt++){
            cancel.ThrowIfCancellationRequested();
            try{
                if(validator==null || total<=output.Length)Reset(output);
                Uri url=origin;
                for(int redirects=0;redirects<8;redirects++){
                    cancel.ThrowIfCancellationRequested();
                    if(url.Scheme!="https" || url.UserInfo!="" || (pure && (url.Port!=443 ||
                       (url.Host!="d.apkpure.net" && url.Host!="data.winudf.com"))))throw Errors.Redirect.Fail();
                    var req=(HttpWebRequest)WebRequest.Create(url);
                    req.AllowAutoRedirect=false;
                    req.UserAgent="Robo-Lite/3.0";
                    req.Timeout=req.ReadWriteTimeout=hurry?6000:15000;
                    req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                    if(attempt>0)req.KeepAlive=false;
                    long offset=output.Length;
                    if(offset>0){
                        req.AddRange(offset);
                        req.Headers[HttpRequestHeader.IfRange]=validator;
                    }else if(!String.IsNullOrEmpty(etag))req.Headers[HttpRequestHeader.IfNoneMatch]=etag;
                    using(cancel.Register(req.Abort)){
                        HttpWebResponse response;
                        try{response=(HttpWebResponse)req.GetResponse();}
                        catch(WebException ex){
                            using(var error=ex.Response as HttpWebResponse){
                                if(error==null)throw;
                                int code=(int)error.StatusCode;
                                if(code==304 && offset==0 && !String.IsNullOrEmpty(etag))return false;
                                if(code==416 && offset>0){validator=null;throw Errors.Incomplete.Fail();}
                                if(code==408 || code==502 || code==503 || code==504)throw Errors.Connection.Fail();
                                throw Errors.Http(error.StatusCode).Fail();
                            }
                        }
                        using(response){
                            int code=(int)response.StatusCode;
                            if(code==304 && offset==0 && !String.IsNullOrEmpty(etag))return false;
                            if(code>=300 && code<400){
                                string location=response.Headers["Location"];
                                if(String.IsNullOrEmpty(location))throw Errors.Redirect.Fail();
                                url=new Uri(url,location);continue;
                            }
                            string received=response.Headers["ETag"];
                            if(code==206){
                                if(offset==0 || validator!=received || !Matches(response.Headers["Content-Range"],offset,total,response.ContentLength)){
                                    validator=null;throw Errors.Incomplete.Fail();
                                }
                            }else if(code==200){
                                if(pure && !String.IsNullOrEmpty(etag) && received==etag)return false;
                                Reset(output);offset=0;
                                total=response.ContentLength>=0?response.ContentLength:expected;
                                validator=received!=null && received.StartsWith("\"") && received.EndsWith("\"")?received:null;
                            }else throw Errors.Download.Fail();
                            if(total>limit)throw Errors.DownloadSize.Fail();
                            if(expected>=0 && total!=expected)throw Errors.Incomplete.Fail();
                            var elapsed=Stopwatch.StartNew();
                            long last=-1;
                            using(var input=response.GetResponseStream()){
                                var buffer=new byte[81920];
                                while(true){
                                    cancel.ThrowIfCancellationRequested();
                                    int n;
                                    try{n=input.Read(buffer,0,buffer.Length);}
                                    catch(IOException){throw Errors.Connection.Fail();}
                                    if(n==0)break;
                                    if(output.Length+n>limit)throw Errors.DownloadSize.Fail();
                                    if(hurry && UpdateProfile.Slow(output.Length-offset+n,elapsed.ElapsedMilliseconds))throw Errors.SlowInternet.Fail();
                                    output.Write(buffer,0,n);
                                    long mark=total>0?output.Length*100/total:output.Length/262144;
                                    if(progress!=null && last!=mark){
                                        WorkProgress.Transfer(progress,label,output.Length,total,offset,elapsed.ElapsedMilliseconds);
                                        last=mark;
                                    }
                                }
                            }
                            if(total>=0 && output.Length!=total)throw Errors.Incomplete.Fail();
                            etag=received;
                            return true;
                        }
                    }
                }
                throw Errors.Redirect.Fail();
            }catch(WebException ex){
                cancel.ThrowIfCancellationRequested();
                if(attempt>=retries || !Temporary(ex))throw;
            }catch(AppFailure ex){
                cancel.ThrowIfCancellationRequested();
                if(attempt>=retries || (ex.Problem!=Errors.Connection && ex.Problem!=Errors.Incomplete))throw;
            }
            int seconds=Math.Min(16,2<<attempt);
            for(int left=seconds;left>0;left--){
                if(progress!=null)progress(WorkProgress.Offline(left),-1);
                if(cancel.WaitHandle.WaitOne(1000))cancel.ThrowIfCancellationRequested();
            }
        }
    }
}
