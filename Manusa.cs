using System;
using System.IO;
using System.Text.RegularExpressions;

// Public Play listing: https://play.google.com/store/apps/details?id=com.v2msoft.esat2019
static class Manusa {
    public const string Package="com.v2msoft.esat2019";
    public const string Title="Manusa eSAT 2.0";
    public const string Latest="https://d.apkpure.net/b/APK/"+Package+"?version=latest";
    // Observed on the verified 1.9.7-PROD download. A cache hint only, never a signature.
    public const string Tag197="\"b40369c950813d4481711165474496df\"";
    public const string Contact="https://www.manusa.com/de/kontakt";
    public const string FileName="Manusa-eSAT.apk";

    // With no installed signature to compare, accept only the tested APK on first download.
    public const string TestedHash="2f228f121943f9aced6c10178fd397898698bd492747c2cde6989c4ea055f551";
    public static UpdateProfile FirstDownload(){
        return new UpdateProfile{Package=Package,Url=Latest,Check=false,Automatic=false};
    }

    // A package match prevents accidental mix-ups. It is not proof of publisher identity.
    public static void CheckPackage(string id){
        if(!String.Equals(id,Package,StringComparison.Ordinal))throw Errors.NotEsat.Fail();
    }
    public static string PreparedFile(string directory){
        var path=Path.Combine(directory,FileName);
        return File.Exists(path)?path:null;
    }
    public static bool StoreLink(Uri uri){
        return uri.Host=="play.google.com" || uri.Host=="market.android.com";
    }
}

static class AppTitle {
    // The preset contains a period. Keep all other Windows shortcut names restricted.
    public static bool Valid(string name){
        return name==Manusa.Title || Regex.IsMatch(name,@"\A[\p{L}\p{N}][\p{L}\p{N} _()-]{0,59}\z");
    }
}
