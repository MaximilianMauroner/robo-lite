using System;
using System.IO;
using System.Net;
using System.ComponentModel;

sealed class Problem {
    public readonly int Code;
    public readonly string Summary,Action;
    public Problem(int code,string summary,string action){
        Code=code;Summary=summary;Action=action;
    }
    public string Label {get{return "Fehler "+Code;}}
    public string Text {get{return Label+" · "+Summary+"\n"+Action;}}
    public AppFailure Fail(){return new AppFailure(this);}
}

// Preserve the existing IOException retry path for Quick Boot.
sealed class AppFailure : IOException {
    public readonly Problem Problem;
    public AppFailure(Problem problem):base(problem.Text){Problem=problem;}
}

static partial class Errors {
    // Match stable Android status tokens, never translated UI messages.
    public static Problem Android(string output){
        if(output.Contains("INSTALL_FAILED_UPDATE_INCOMPATIBLE") || output.Contains("INSTALL_PARSE_FAILED_INCONSISTENT_CERTIFICATES"))return Signature;
        if(output.Contains("INSTALL_FAILED_INSUFFICIENT_STORAGE"))return AndroidSpace;
        if(output.Contains("INSTALL_FAILED_VERSION_DOWNGRADE"))return OlderVersion;
        if(output.Contains("INSTALL_FAILED_NO_MATCHING_ABIS") || output.Contains("INSTALL_FAILED_OLDER_SDK"))return Incompatible;
        if(output.Contains("INSTALL_FAILED_INVALID_APK") || output.Contains("INSTALL_PARSE_FAILED_"))return InvalidApk;
        if(output.Contains("INSTALL_FAILED_"))return Install;
        return AndroidCommand;
    }
    public static Problem Http(HttpStatusCode status){
        switch((int)status){
            case 401:case 403:return Restricted;
            case 404:case 410:return MissingDownload;
            case 429:return RateLimit;
            default:return Download;
        }
    }
    public static Problem Describe(Exception ex){
        var failure=ex as AppFailure;
        if(failure!=null)return failure.Problem;
        var web=ex as WebException;
        if(web!=null){
            var response=web.Response as HttpWebResponse;
            if(response!=null)return Http(response.StatusCode);
            switch(web.Status){
                case WebExceptionStatus.Timeout:return Timeout;
                case WebExceptionStatus.SecureChannelFailure:
                case WebExceptionStatus.TrustFailure:return UnsafeConnection;
                case WebExceptionStatus.NameResolutionFailure:
                case WebExceptionStatus.ConnectFailure:return Connection;
                default:return Download;
            }
        }
        if(ex is UriFormatException)return Link;
        if(ex is UnauthorizedAccessException)return Permission;
        if(ex is FileNotFoundException || ex is DirectoryNotFoundException)return MissingFile;
        var win=ex as Win32Exception;
        int number=win==null?ex.HResult & 65535:win.NativeErrorCode;
        if(win!=null || ex is IOException){
            if(number==112 || number==39)return DiskSpace;
            if(number==32 || number==33)return FileBusy;
            if(number==5)return Permission;
            if(number==1223)return Elevation;
            if(number==2 || number==3)return MissingFile;
        }
        if(ex is IOException)return FileAccess;
        return Unknown;
    }
}
