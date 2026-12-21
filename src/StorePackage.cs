using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace Vela {
// CRX3 container layout and production store public-key pin:
// https://chromium.googlesource.com/chromium/src/+/main/components/crx_file/
static class StorePackage {
    const string Publisher="61f7f2a6bfcf74cd0bc1fe2497cc9b04254c658f79f2145392867ea8366367cf";
    internal static string PageId(string url) {
        if(!Uri.TryCreate(url,UriKind.Absolute,out var page) || page.Scheme!="https" || !page.IsDefaultPort ||
           page.UserInfo!="" || page.IdnHost!="chromewebstore.google.com")return null;
        var match=Regex.Match(page.AbsolutePath,@"^/detail/(?:[^/]+/)?([a-p]{32})/?$");
        return match.Success?match.Groups[1].Value:null;
    }
    static void Require(bool ok) { if(!ok)throw new InvalidDataException("Пакет Chrome не прошёл проверку."); }
    static byte[] Read(BinaryReader reader,int count) {
        Require(count>=0 && count<=reader.BaseStream.Length-reader.BaseStream.Position);
        return reader.ReadBytes(count);
    }
    static int Number(BinaryReader r) {
        int value=0;
        for(int i=0;i<28;i+=7) {
            byte b=r.ReadByte();
            value|=(b&127)<<i;
            if(b<128)return value;
        }
        throw new InvalidDataException();
    }
    // Only length-delimited fields are defined in the CRX3 header.
    static List<KeyValuePair<int,byte[]>> Fields(byte[] bytes) {
        var result=new List<KeyValuePair<int,byte[]>>();
        using(var r=new BinaryReader(new MemoryStream(bytes))) {
            while(r.BaseStream.Position<bytes.Length) {
                int tag=Number(r);
                Require((tag&7)==2 && result.Count<64);
                result.Add(new KeyValuePair<int,byte[]>(tag>>3,Read(r,Number(r))));
            }
        }
        return result;
    }
    static byte[] Field(byte[] bytes,int id) => Fields(bytes).Single(p=>p.Key==id).Value;
    static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
    static byte[] Der(BinaryReader r,int tag) {
        Require(r.ReadByte()==tag);
        int n=r.ReadByte();
        if(n>=128) {
            int length=n-128; Require(length==1 || length==2);
            n=0;while(length-->0)n=n*256+r.ReadByte();
        }
        return Read(r,n);
    }
    static byte[] Positive(BinaryReader r) {
        var n=Der(r,2);Require(n.Length>0 && n[0]<128);
        return n[0]==0?n.Skip(1).ToArray():n;
    }
    static bool Verify(int algorithm,byte[] key,byte[] signature,byte[] hash) {
        using(var input=new BinaryReader(new MemoryStream(key)))
        using(var info=new BinaryReader(new MemoryStream(Der(input,48)))) {
            string oid=Hex(Der(info,48));
            byte[] bits=Der(info,3);
            Require(input.BaseStream.Position==key.Length && info.BaseStream.Position==info.BaseStream.Length &&
                bits.Length>1 && bits[0]==0);
            if(algorithm==2) {
                Require(oid=="06092a864886f70d0101010500");
                using(var data=new BinaryReader(new MemoryStream(bits,1,bits.Length-1)))
                using(var pair=new BinaryReader(new MemoryStream(Der(data,48))))
                using(var rsa=new RSACng()) {
                    var n=Positive(pair);var e=Positive(pair);
                    Require(n.Length>=256 && n.Length<=1024 && e.Length<=4);
                    rsa.ImportParameters(new RSAParameters{Modulus=n,Exponent=e});
                    return rsa.VerifyHash(hash,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                }
            }
            Require(algorithm==3 && oid=="06072a8648ce3d020106082a8648ce3d030107" && bits.Length==66 && bits[1]==4);
            var fixedSignature=new byte[64];
            using(var src=new BinaryReader(new MemoryStream(signature)))
            using(var values=new BinaryReader(new MemoryStream(Der(src,48)))) {
                for(int offset=32;offset<=64;offset+=32) {
                    var n=Positive(values);Require(n.Length>0 && n.Length<=32);
                    Buffer.BlockCopy(n,0,fixedSignature,offset-n.Length,n.Length);
                }
                Require(src.BaseStream.Position==signature.Length && values.BaseStream.Position==values.BaseStream.Length);
            }
            // Windows BCRYPT_ECDSA_PUBLIC_P256_MAGIC, coordinate size, X and Y.
            var blob=new byte[72];blob[0]=69;blob[1]=67;blob[2]=83;blob[3]=49;blob[4]=32;
            Buffer.BlockCopy(bits,2,blob,8,64);
            using(var native=CngKey.Import(blob,CngKeyBlobFormat.EccPublicBlob))
            using(var ec=new ECDsaCng(native))return ec.VerifyHash(hash,fixedSignature);
        }
    }

    internal static int Verify(byte[] file,string expectedId,out string key) {
        Require(file.Length>16 && Encoding.ASCII.GetString(file,0,4)=="Cr24" && BitConverter.ToInt32(file,4)==3);
        int size=BitConverter.ToInt32(file,8);
        Require(size>0 && size<1024*1024 && 16+size<file.Length);
        int zip=12+size;
        Require(BitConverter.ToInt32(file,zip)==0x04034b50);
        var header=file.Skip(12).Take(size).ToArray();
        byte[] signed=Field(header,10000),id=Field(signed,1);
        Require(id.Length==16 && String.Concat(Hex(id).Select(c=>(char)('a'+Convert.ToInt32(c.ToString(),16))))==expectedId);
        byte[] prefix=Encoding.ASCII.GetBytes("CRX3 SignedData\0").Concat(BitConverter.GetBytes(signed.Length)).Concat(signed).ToArray();
        bool publisher=false;
        key=null;
        using(var sha=SHA256.Create()) {
            sha.TransformBlock(prefix,0,prefix.Length,null,0);
            sha.TransformBlock(file,zip,file.Length-zip,null,0);
            sha.TransformFinalBlock(new byte[0],0,0);
            var digest=sha.Hash;
            foreach(var pair in Fields(header)) {
                if(pair.Key!=2 && pair.Key!=3)continue;
                var spki=Field(pair.Value,1);
                byte[] hash;
                using(var fingerprint=SHA256.Create())hash=fingerprint.ComputeHash(spki);
                bool owner=hash.Take(16).SequenceEqual(id);
                bool store=Hex(hash)==Publisher;
                if(!owner && !store)continue;
                Require(Verify(pair.Key,spki,Field(pair.Value,2),digest));
                if(owner)key=Convert.ToBase64String(spki);
                if(store)publisher=true;
            }
        }
        Require(publisher && key!=null);
        return zip;
    }

    internal static string FilePath(string root,string name) {
        Require(name.Length>0 && !name.Contains('\\') && !name.Contains(':') && !name.StartsWith("/") && !name.Contains('\0'));
        foreach(string part in name.TrimEnd('/').Split('/')) {
            Require(part.Length>0 && part==part.TrimEnd(' ','.') && part.IndexOfAny(Path.GetInvalidFileNameChars())<0 &&
                !Regex.IsMatch(part,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",RegexOptions.IgnoreCase));
        }
        string full=Path.GetFullPath(Path.Combine(root,name));
        Require(full.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));
        return full;
    }

    internal static string Extract(byte[] file,string id,string root) {
        int start=Verify(file,id,out var key);
        Require(!Directory.Exists(root));
        Directory.CreateDirectory(root);
        using(var archive=new ZipArchive(new MemoryStream(file,start,file.Length-start,false),ZipArchiveMode.Read)) {
            Require(archive.Entries.Count<15000);
            long remaining=192*1024*1024;
            var buffer=new byte[65536];
            foreach(var entry in archive.Entries) {
                if(entry.FullName.StartsWith("_metadata/",StringComparison.Ordinal) || entry.FullName.EndsWith("/"))continue;
                string path=FilePath(root,entry.FullName);
                Require(entry.Length<=remaining);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var source=entry.Open())
                using(var dest=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    int read;
                    while((read=source.Read(buffer,0,buffer.Length))>0) {
                        remaining-=read;Require(remaining>=0);
                        dest.Write(buffer,0,read);
                    }
                    Require(dest.Length==entry.Length);
                }
            }
        }
        var manifest=Path.Combine(root,"manifest.json");
        Require(new FileInfo(manifest).Length<=2097152);
        var text=File.ReadAllText(manifest,Encoding.UTF8).TrimStart();
        var data=new JavaScriptSerializer().DeserializeObject(text) as Dictionary<string,object>;
        Require(data!=null && text.StartsWith("{") && data.ContainsKey("manifest_version"));
        if(Convert.ToInt32(data["manifest_version"])!=3 || data.ContainsKey("theme") || data.ContainsKey("app"))
            throw new NotSupportedException("Нужно расширение Manifest V3. Темы и приложения не поддерживаются.");
        // Unpacked extensions otherwise get a path-dependent ID. Use only the verified developer key.
        if(data.TryGetValue("key",out var declared))Require((string)declared==key);
        else File.WriteAllText(manifest,"{\"key\":\""+key+"\","+text.Substring(1),new UTF8Encoding(false));
        return manifest;
    }
}
}
