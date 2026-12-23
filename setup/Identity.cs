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
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

static class VelaIdentity {
    const string Family="ArtS3rg.Vela_yrzd60atzdtpe";
    const string ExpectedPackage="ArtS3rg.Vela_1.0.0.0_neutral__yrzd60atzdtpe";
    const string PackageHash="1F4DDE8D752558B6560755ED39D7B3F34B79B9F0E1EC30B12918CFEA2391594B";
    const string CertHash="3B4BA8FFEDA97836169E2E0D5DFF1F4E8CFEB13BBDF701904000EED7B2A10719";
    const int OtherFolder=2, Declined=3, Missing=4, Failed=5, CleanupFailed=6;
    static string Home=>Application.StartupPath;
    static string Marker=>Path.Combine(Home,"Vela.registration");
    static string Msix=>Path.Combine(Home,"Vela.Identity.msix");

    [DllImport("kernelbase.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagePathByFullName2(string name,int kind,ref int length,StringBuilder path);
    static int State() {
        var pkg=new PackageManager().FindPackagesForUser("",Family).SingleOrDefault();
        if(pkg==null)return Missing;
        if(pkg.Id.FullName!=ExpectedPackage)return OtherFolder;
        int n=32768;
        var path=new StringBuilder(n);
        if(GetPackagePathByFullName2(pkg.Id.FullName,5,ref n,path)!=0)return Failed;
        return String.Equals(path.ToString().TrimEnd('\\'),Home.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)?0:OtherFolder;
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
                "Если выбрать «Нет», браузер продолжит работать без группировки.",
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
    static int Register() {
        int state=State();
        if(state!=Missing)return state;
        var options=new AddPackageOptions {ExternalLocationUri=new Uri(Home)};
        var result=Complete(new PackageManager().AddPackageByUriAsync(new Uri(Msix),options));
        if(result.ExtendedErrorCode!=null)throw result.ExtendedErrorCode;
        if(State()!=0)return Failed;
        File.WriteAllText(Marker,ExpectedPackage);
        return 0;
    }
    static int Install() {
        int state=State();
        if(state!=Missing)return state;
        using(var file=File.OpenRead(Msix))
        using(var cert=Certificate()) {
            CheckHash(file,PackageHash);
            if(Trusted(cert))return Register();
            var id=Guid.NewGuid();
            using(var ready=CreateSignal(id,"ready"))
            using(var done=CreateSignal(id,"done"))
            using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--trust "+id.ToString("N")){
                UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory
            })) {
                int status=Declined;
                try {
                    while(!child.HasExited && !ready.WaitOne(100)) { }
                    if(!child.HasExited && Trusted(cert))status=Register();
                } finally {
                    done.Set();
                    child.WaitForExit();
                }
                return child.ExitCode==0?status:child.ExitCode;
            }
        }
    }
    static int Remove() {
        if(!File.Exists(Marker) || File.ReadAllText(Marker)!=ExpectedPackage)return 0;
        var state=State();
        if(state==Failed)return Failed;
        if(state==0) {
            var result=Complete(new PackageManager().RemovePackageAsync(ExpectedPackage));
            if(result.ExtendedErrorCode!=null || State()==0)return Failed;
        }
        File.Delete(Marker);
        return 0;
    }
    [MTAThread]
    static int Main(string[] args) {
        try {
            if(args.Length==2 && args[0]=="--trust" && Guid.TryParseExact(args[1],"N",out var id))
                return TemporaryTrust(id);
            if(args.Length==1) {
                if(args[0]=="--inspect")return State();
                if(args[0]=="--register")return Install();
                if(args[0]=="--remove")return Remove();
            }
        } catch(System.ComponentModel.Win32Exception e) when(e.NativeErrorCode==1223) {
            return Declined;
        } catch(Exception e) {
            Debug.WriteLine(e);
        }
        return Failed;
    }
}
