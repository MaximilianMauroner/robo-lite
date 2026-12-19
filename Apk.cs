using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

public static class Apk {
    static int Length(BinaryReader r, bool utf8) {
        int n = utf8 ? (int)r.ReadByte() : r.ReadUInt16();
        if (utf8) return n < 128 ? n : ((n & 127) << 8) | r.ReadByte();
        return n < 32768 ? n : ((n & 32767) << 16) | r.ReadUInt16();
    }
    // Android binary XML string pool indices are relative to the string data.
    static string Value(BinaryReader r, long pool, int index) {
        var s = r.BaseStream;
        s.Position = pool + 2;
        int header = r.ReadUInt16();
        s.Position = pool + 8;
        int count = r.ReadInt32();
        if (index < 0 || index >= count) throw new InvalidDataException();
        s.Position = pool + 16;
        bool utf8 = (r.ReadInt32() & 256) != 0;
        uint start = r.ReadUInt32();
        s.Position = pool + header + 4L * index;
        uint offset = r.ReadUInt32();
        s.Position = pool + start + offset;
        if (utf8) Length(r,true);
        int size = checked(Length(r,utf8) * (utf8 ? 1 : 2));
        if (size > 65536 || size > s.Length - s.Position) throw new InvalidDataException();
        return (utf8 ? Encoding.UTF8 : Encoding.Unicode).GetString(r.ReadBytes(size));
    }
    public static bool RequiresArm64(string path){
        bool native=false,arm=false;
        using(var file=File.OpenRead(path))
        using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
            foreach(var entry in zip.Entries){
                string name=entry.FullName;
                if(!name.StartsWith("lib/",StringComparison.Ordinal) || !name.EndsWith(".so",StringComparison.Ordinal))continue;
                native=true;
                if(name.StartsWith("lib/x86_64/",StringComparison.Ordinal))return false;
                if(name.StartsWith("lib/arm64-v8a/",StringComparison.Ordinal))arm=true;
            }
        }
        if(native && !arm)throw Errors.Incompatible.Fail();
        return arm;
    }
    public sealed class Info {
        public string Package,Name;
        public long Code;
        public string Version {get{return String.IsNullOrEmpty(Name)?Code.ToString():Name+" ("+Code+")";}}
    }
    public static string Package(string path){return Read(path).Package;}
    public static Info Read(string path) {
        try{return ReadManifest(path);}
        catch(InvalidDataException){throw Errors.InvalidApk.Fail();}
        catch(EndOfStreamException){throw Errors.InvalidApk.Fail();}
        catch(OverflowException){throw Errors.InvalidApk.Fail();}
    }
    static Info ReadManifest(string path) {
        using (var file = File.OpenRead(path))
        using (var zip = new ZipArchive(file,ZipArchiveMode.Read))
        using (var data = new MemoryStream()) {
            var entry = zip.GetEntry("AndroidManifest.xml");
            if (entry == null || entry.Length > 16777216) throw Errors.InvalidApk.Fail();
            using (var source = entry.Open()) {
                var buffer = new byte[16384];
                int n;
                while ((n = source.Read(buffer,0,buffer.Length)) != 0) {
                    if (data.Length + n > entry.Length) throw new InvalidDataException();
                    data.Write(buffer,0,n);
                }
            }
            data.Position = 0;
            var r = new BinaryReader(data);
            if (r.ReadUInt16() != 3) throw new InvalidDataException();
            long pool = -1;
            for (long pos = r.ReadUInt16(); pos + 8 <= data.Length;) {
                data.Position = pos;
                int type = r.ReadUInt16(), header = r.ReadUInt16();
                uint size = r.ReadUInt32();
                if (header < 8 || size < header || pos + size > data.Length) throw new InvalidDataException();
                if (type == 1) pool = pos;
                if (type == 258 && pool >= 0) {
                    long ext = pos + header;
                    data.Position = ext + 4;
                    if (Value(r,pool,r.ReadInt32()) != "manifest") break;
                    data.Position = ext + 8;
                    int start = r.ReadUInt16(), stride = r.ReadUInt16(), count = r.ReadUInt16();
                    if (stride < 20 || ext + start + stride * (long)count > pos + size) throw new InvalidDataException();
                    string package = "", name=""; long code=0;
                    for (int i=0;i<count;i++) {
                        long a = ext + start + i * stride;
                        data.Position = a + 4;
                        string key = Value(r,pool,r.ReadInt32());
                        if (key == "split") throw Errors.Split.Fail();
                        if(key=="versionCode" || key=="versionCodeMajor"){
                            data.Position=a+15;
                            byte kind=r.ReadByte();
                            if(kind!=16 && kind!=17)throw Errors.VersionCode.Fail();
                            uint part=r.ReadUInt32();
                            if(part>Int32.MaxValue)throw Errors.VersionCode.Fail();
                            code|=(long)part<<(key=="versionCode"?0:32);
                            continue;
                        }
                        if(key=="versionName"){
                            data.Position=a+15;
                            if(r.ReadByte()==3)name=Value(r,pool,r.ReadInt32());
                            continue;
                        }
                        if (key != "package") continue;
                        data.Position = a + 8;
                        int index = r.ReadInt32();
                        if (index == -1) { data.Position = a + 16; index = r.ReadInt32(); }
                        package = Value(r,pool,index);
                    }
                    if (Regex.IsMatch(package,@"\A[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+\z") && package.Length <= 255) return new Info{Package=package,Name=name,Code=code};
                    break;
                }
                pos += size;
            }
            throw Errors.PackageId.Fail();
        }
    }
}
