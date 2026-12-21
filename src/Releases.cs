using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Windows.Forms;

namespace Vela {
static class Releases {
    const string Base="https://github.com/artS3rg/Vela/releases/";
    const string Prefix=".vela-update-";
    internal static Version Running=>typeof(Start).Assembly.GetName().Version;
    static string Hash(byte[] bytes) {
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
    }
    static void Check(bool ok){if(!ok)throw new InvalidDataException("Проверка обновления не пройдена.");}
    internal static Version Verify(string manifest,byte[] program=null) {
        var fields=manifest.Split('\n');
        Check(fields.Length==4 && fields[0]=="artS3rg/Vela win-x64 v1" && fields[2].Length==64 && fields[2].All(Uri.IsHexDigit));
        var payload=Encoding.ASCII.GetBytes(String.Join("\n",fields.Take(3))+"\n");
        using(var cert=new X509Certificate2(Start.Resource("ReleaseKey")))
        using(var rsa=cert.GetRSAPublicKey()) {
            Check(rsa.VerifyData(payload,Convert.FromBase64String(fields[3]),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
        }
        var version=Version.Parse(fields[1]);
        Check(fields[1]==version.ToString(4));
        if(program!=null)Check(program.Length>0 && program.Length<=32*1024*1024 && Hash(program)==fields[2]);
        return version;
    }
    internal static Task<byte[]> Latest()=>Download.Bytes(Base+"latest/download/Vela.update",8192);
    internal static Task<byte[]> Fetch(Version v)=>Download.Bytes(Base+"download/v"+v.ToString(3)+"/Vela.exe",32*1024*1024);
    static string Home=>AppDomain.CurrentDomain.BaseDirectory;
    static string Portable=>Start.Portable?" --portable":"";
    static void Launch(string file,string args) {
        using(var p=Process.Start(new ProcessStartInfo(file,args){UseShellExecute=false,
            WorkingDirectory=Path.GetDirectoryName(file),CreateNoWindow=true}))Check(p!=null);
    }
    internal static void Prepare(string manifest,byte[] program) {
        Check(Verify(manifest,program)>Running);
        Check(String.Equals(Path.GetFileName(Application.ExecutablePath),"Vela.exe",StringComparison.OrdinalIgnoreCase));
        string dir=Path.Combine(Home,Prefix+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            string helper=Path.Combine(dir,"Apply.exe");
            File.Copy(Application.ExecutablePath,helper);
            File.WriteAllText(Path.Combine(dir,"Vela.update"),manifest,Encoding.ASCII);
            File.WriteAllBytes(Path.Combine(dir,"Vela.next"),program);
            Launch(helper,"--apply-release="+Process.GetCurrentProcess().Id+Portable);
        } catch {Clean(dir);throw;}
    }
    static void Clean(string dir) {
        try {
            if(!Directory.Exists(dir) || (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
            foreach(string name in new[]{"Apply.exe","Vela.next","Vela.update","Vela.previous"})
                File.Delete(Path.Combine(dir,name));
            Directory.Delete(dir,false);
        } catch(IOException){} catch(UnauthorizedAccessException){}
    }
    internal static bool ApplyCommand(string[] args) {
        const string apply="--apply-release=", clean="--clean-release=";
        if(args.Length==0)return false;
        if(args[0].StartsWith(clean,StringComparison.Ordinal) && Guid.TryParseExact(args[0].Substring(clean.Length),"N",out var token)) {
            string old=Path.Combine(Home,Prefix+token.ToString("N"));
            Task.Run(async()=>{for(int i=0;i<8 && Directory.Exists(old);i++){await Task.Delay(500);Clean(old);}});
        }
        if(!args[0].StartsWith(apply,StringComparison.Ordinal))return false;
        var stage=new DirectoryInfo(Home);
        Check(stage.Name.StartsWith(Prefix,StringComparison.Ordinal) && Guid.TryParseExact(stage.Name.Substring(Prefix.Length),"N",out _));
        Check(Path.GetFileName(Application.ExecutablePath)=="Apply.exe" && (stage.Attributes&FileAttributes.ReparsePoint)==0);
        string target=Path.Combine(stage.Parent.FullName,"Vela.exe");
        string next=Path.Combine(Home,"Vela.next"),oldFile=Path.Combine(Home,"Vela.previous");
        int pid=int.Parse(args[0].Substring(apply.Length));
        try {
            using(var owner=Process.GetProcessById(pid)) {
                if(!owner.WaitForExit(60000))throw new TimeoutException();
            }
        } catch(ArgumentException){} // The previous instance has already exited.
        Check(Hash(File.ReadAllBytes(target))==Hash(File.ReadAllBytes(Application.ExecutablePath)));
        var manifest=File.ReadAllText(Path.Combine(Home,"Vela.update"),Encoding.ASCII);
        Check((File.GetAttributes(next)&FileAttributes.ReparsePoint)==0);
        var version=Verify(manifest,File.ReadAllBytes(next));
        Check(version>Running && FileVersionInfo.GetVersionInfo(next).FileVersion==version.ToString(4));
        var cleanup=clean+stage.Name.Substring(Prefix.Length)+Portable;
        for(int i=0;;i++) {
            try {File.Replace(next,target,oldFile);break;}
            catch(IOException) when(i<12){Thread.Sleep(250);}
        }
        try {
            Verify(manifest,File.ReadAllBytes(target));
            Launch(target,cleanup);
        } catch {
            File.Replace(oldFile,target,null);
            Launch(target,cleanup);
            throw;
        }
        return true;
    }
}
partial class Shell {
    bool checkingUpdate;
    string newManifest;
    byte[] newProgram;
    async void CheckForUpdate() {
        if(checkingUpdate || isPrivate || ending)return;
        checkingUpdate=true;
        Invalidate();
        try {
            string manifest=Encoding.ASCII.GetString(await Releases.Latest());
            var version=Releases.Verify(manifest);
            if(ending)return;
            if(version<=Releases.Running) {
                MessageBox.Show(this,"Установлена последняя версия Vela "+Releases.Running.ToString(3)+".","Обновления Vela",
                    MessageBoxButtons.OK,MessageBoxIcon.Information);
                return;
            }
            if(MessageBox.Show(this,"Доступна Vela "+version.ToString(3)+". Скачать и перезапустить браузер?\n\nВкладки будут сохранены. Сохраните изменения в формах до перезапуска.",
                "Обновление Vela "+Releases.Running.ToString(3),MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            var bytes=await Releases.Fetch(version);
            Releases.Verify(manifest,bytes);
            if(ending)return;
            if(incognito!=null || pages.Any(t=>t.Downloads>0) || extensionsBusy || storeBusy) {
                MessageBox.Show(this,"Закройте приватное окно и дождитесь завершения загрузок. Затем повторите проверку.","Обновления Vela");
                return;
            }
            newManifest=manifest;
            newProgram=bytes;
            Close();
        } catch(Exception ex) {
            Debug.WriteLine(ex);
            if(!ending)MessageBox.Show(this,ex is CryptographicException || ex is InvalidDataException || ex is FormatException?
                "Проверка подписи или содержимого не пройдена. Текущая версия сохранена.":
                "Не удалось получить обновление. Проверьте подключение к GitHub и повторите попытку.","Обновления Vela",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        } finally {
            checkingUpdate=false;newManifest=null;newProgram=null;
            if(!ending)Invalidate();
        }
    }
}
}
