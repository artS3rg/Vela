using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Windows.Management.Deployment;

[assembly: AssemblyTitle("Регистрация Vela")]
[assembly: AssemblyProduct("Vela")]
[assembly: AssemblyDescription("Группировка процессов Vela в Windows")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

sealed class VelaIdentity : Registration {
    const string Family="ArtS3rg.Vela_yrzd60atzdtpe";
    const string ExpectedPackage="ArtS3rg.Vela_1.0.0.0_neutral__yrzd60atzdtpe";
    const string PackageHash="1F4DDE8D752558B6560755ED39D7B3F34B79B9F0E1EC30B12918CFEA2391594B";
    const string CertHash="3B4BA8FFEDA97836169E2E0D5DFF1F4E8CFEB13BBDF701904000EED7B2A10719";
    static string Home=>Application.StartupPath;
    static string Marker=>Path.Combine(Home,"Vela.registration");
    static string Msix=>Path.Combine(Home,"Vela.Identity.msix");

    [DllImport("kernelbase.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagePathByFullName2(string name,int kind,ref int length,StringBuilder path);
    protected override string Current() {
        var pkg=new PackageManager().FindPackagesForUser("",Family).SingleOrDefault();
        if(pkg==null)return null;
        if(pkg.Id.FullName!=ExpectedPackage)throw new NotSupportedException();
        int n=32768;
        var path=new StringBuilder(n);
        int error=GetPackagePathByFullName2(pkg.Id.FullName,5,ref n,path);
        if(error!=0 || path.Length==0 || !Path.IsPathRooted(path.ToString()))
            throw new IOException("Windows не вернула папку Vela.");
        return path.ToString();
    }
    int State() {
        var path=Current();
        return path==null?Missing:Same(path,Home)?Ok:OtherFolder;
    }

    static void CheckHash(Stream stream,string expected) {
        using(var sha=SHA256.Create())
            if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=expected)
                throw new InvalidDataException("Проверка файлов Vela не пройдена.");
    }
    static X509Certificate2 Certificate() {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Vela.cer")) {
            CheckHash(stream,CertHash);
            stream.Position=0;
            using(var bytes=new MemoryStream()) {
                stream.CopyTo(bytes);
                return new X509Certificate2(bytes.ToArray());
            }
        }
    }
    static bool Trusted(X509Certificate2 cert) {
        using(var store=new X509Store(StoreName.TrustedPeople,StoreLocation.LocalMachine)) {
            store.Open(OpenFlags.ReadOnly|OpenFlags.OpenExistingOnly);
            return store.Certificates.Contains(cert);
        }
    }
    static string Signal(Guid id,string action)=>@"Local\Vela.Setup."+id.ToString("N")+"."+action;
    static EventWaitHandle CreateSignal(Guid id,string action) {
        var acl=new EventWaitHandleSecurity();
        foreach(var sid in new[]{WindowsIdentity.GetCurrent().User,
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null)})
            acl.AddAccessRule(new EventWaitHandleAccessRule(sid,EventWaitHandleRights.FullControl,AccessControlType.Allow));
        return new EventWaitHandle(false,EventResetMode.ManualReset,Signal(id,action),out _,acl);
    }

    // Only this operation runs elevated. It accepts no commands, paths or certificate data.
    static int TemporaryTrust(Guid id) {
        if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))return Declined;
        using(var ready=EventWaitHandle.OpenExisting(Signal(id,"ready")))
        using(var done=EventWaitHandle.OpenExisting(Signal(id,"done")))
        using(var cert=Certificate())
        using(var store=new X509Store(StoreName.TrustedPeople,StoreLocation.LocalMachine)) {
            if(MessageBox.Show("Чтобы объединить процессы, Windows должна доверять подписи пакета Vela.\n\n"+
                "Временно добавить сертификат Vela (artS3rg) в «Доверенные лица» для всех пользователей компьютера? "+
                "Установщик уберёт добавленную запись сразу после регистрации. Корневые сертификаты не изменятся.\n\n"+
                "Если выбрать «Нет», текущая привязка группировки не изменится.",
                "Группировка процессов Vela",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2,MessageBoxOptions.DefaultDesktopOnly)!=DialogResult.Yes)return Declined;
            if(done.WaitOne(0))return Declined;
            store.Open(OpenFlags.ReadWrite|OpenFlags.OpenExistingOnly);
            bool already=store.Certificates.Contains(cert);
            try {
                if(!already)store.Add(cert);
                ready.Set();
                done.WaitOne(TimeSpan.FromSeconds(60));
            } finally {
                if(!already) {
                    try {
                        store.Remove(cert);
                        if(Trusted(cert))ShowCleanupWarning(cert);
                    } catch {ShowCleanupWarning(cert);}
                }
            }
            return already || !Trusted(cert)?0:CleanupFailed;
        }
    }
    static void ShowCleanupWarning(X509Certificate2 cert) {
        MessageBox.Show("Не удалось подтвердить удаление временной записи Vela из «Доверенные лица» компьютера. "+
            "Проверьте запись с отпечатком "+cert.Thumbprint+".","Vela",MessageBoxButtons.OK,MessageBoxIcon.Warning);
    }

    static DeploymentResult Complete(Windows.Foundation.IAsyncOperationWithProgress<DeploymentResult,DeploymentProgress> operation) {
        var task=new System.Threading.Tasks.TaskCompletionSource<DeploymentResult>();
        operation.Completed=(finished,status)=>{
            try { task.TrySetResult(finished.GetResults()); }
            catch(Exception e) { task.TrySetException(e); }
        };
        return task.Task.GetAwaiter().GetResult();
    }
    protected override void Add(string directory) {
        var options=new AddPackageOptions {ExternalLocationUri=new Uri(directory)};
        var result=Complete(new PackageManager().AddPackageByUriAsync(new Uri(Msix),options));
        if(result.ExtendedErrorCode!=null)throw result.ExtendedErrorCode;
    }
    protected override void RemoveAt(string directory) {
        if(!Same(Current(),directory))throw new IOException();
        var result=Complete(new PackageManager().RemovePackageAsync(ExpectedPackage));
        if(result.ExtendedErrorCode!=null)throw result.ExtendedErrorCode;
    }
    protected override void Mark() {
        if(File.Exists(Marker)) {
            if(File.ReadAllText(Marker)!=ExpectedPackage)throw new InvalidDataException();
            return;
        }
        using(var file=new FileStream(Marker,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var writer=new StreamWriter(file))writer.Write(ExpectedPackage);
    }

    // Vela keeps the ordinary profile outside MSIX. Hold its existing lock only
    // during the switch. No copies, merges, edits or deletion of profile files.
    static FileStream LockIfPresent(string folder) {
        if(folder==null)return null;
        string path=Path.Combine(folder,"active.lock");
        return File.Exists(path)?File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None):null;
    }
    int Register(string previous) {
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var cache=Path.Combine(local,"Packages",Family,"LocalCache","Local","VelaBrowser");
        if(previous!=null && !Same(previous,Home) && Directory.Exists(cache))return Failed;
        try {
            using(var profile=LockIfPresent(Path.Combine(local,"VelaBrowser")))
            using(var portable=LockIfPresent(previous==null?null:Path.Combine(previous,"VelaData")))
                return Transfer(previous,Home);
        } catch(IOException) {return Busy;}
    }
    int Install() {
        var previous=Current();
        if(Same(previous,Home)) {Mark();return Ok;}
        if(!File.Exists(Path.Combine(Home,"Vela.exe")) || !File.Exists(Path.Combine(Home,"resources.pri")) ||
           !File.Exists(Path.Combine(Home,"Assets","Square44x44Logo.png")))return Failed;
        if(File.Exists(Marker) && File.ReadAllText(Marker)!=ExpectedPackage)return Failed;
        using(var file=File.OpenRead(Msix))
        using(var cert=Certificate()) {
            CheckHash(file,PackageHash);
            if(Trusted(cert))return Register(previous);
            var id=Guid.NewGuid();
            using(var ready=CreateSignal(id,"ready"))
            using(var done=CreateSignal(id,"done"))
            using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--trust "+id.ToString("N")){
                UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory
            })) {
                int status=Declined;
                try {
                    while(!child.HasExited && !ready.WaitOne(100)) { }
                    if(!child.HasExited && Trusted(cert))status=Register(previous);
                } finally {
                    done.Set();
                    child.WaitForExit();
                }
                return child.ExitCode==0?status:child.ExitCode;
            }
        }
    }
    int Remove() {
        if(!File.Exists(Marker) || File.ReadAllText(Marker)!=ExpectedPackage)return Ok;
        if(State()==Ok) {
            RemoveAt(Home);
            if(State()==Ok)return Failed;
        }
        File.Delete(Marker);
        return Ok;
    }
    [MTAThread]
    static int Main(string[] args) {
        try {
            if(args.Length==2 && args[0]=="--trust" && Guid.TryParseExact(args[1],"N",out var id))
                return TemporaryTrust(id);
            if(args.Length==1) {
                var registration=new VelaIdentity();
                if(args[0]=="--inspect")return registration.State();
                using(var guard=new Mutex(true,@"Local\Vela.Setup.Registration",out var owner)) {
                    if(!owner)return Busy;
                    try {
                        if(args[0]=="--register")return registration.Install();
                        if(args[0]=="--remove")return registration.Remove();
                    } finally {guard.ReleaseMutex();}
                }
            }
        } catch(System.ComponentModel.Win32Exception e) when(e.NativeErrorCode==1223) {
            return Declined;
        } catch(Exception e) {
            Debug.WriteLine(e);
        }
        return Failed;
    }
}
