using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Foundation;
using Windows.Security.Credentials.UI;

namespace Vela {
// Windows Hello gates the ordinary window. WebView2 owns all saved credentials.
static class Hello {
    static string Marker=>Path.Combine(Start.Folder,"hello.lock");
    public static bool Required=>File.Exists(Marker);
    public static void Set(bool enabled) {
        if(enabled) File.WriteAllText(Marker,"Windows Hello");
        else File.Delete(Marker);
    }
    [ComImport,Guid("39E050C3-4E74-441A-8DC0-B81104DF949C"),InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
    interface IUserConsentVerifierInterop {
        IntPtr RequestVerificationForWindowAsync(IntPtr hwnd,[MarshalAs(UnmanagedType.HString)] string reason,ref Guid iid);
    }
    static IUserConsentVerifierInterop Factory()=>
        (IUserConsentVerifierInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(UserConsentVerifier));
    static Task<T> Complete<T>(IAsyncOperation<T> operation) {
        var result=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        operation.Completed=(finished,status)=>{
            try {result.TrySetResult(finished.GetResults());}
            catch(Exception ex){result.TrySetException(ex);}
        };
        return result.Task;
    }
    internal static async Task<bool> Available(){
        return await Complete(UserConsentVerifier.CheckAvailabilityAsync())==UserConsentVerifierAvailability.Available && Factory()!=null;
    }
    internal static async Task<bool> Verify(IntPtr window,string reason) {
        if(!await Available())throw new InvalidOperationException();
        // IID of IAsyncOperation<UserConsentVerificationResult> in windows.security.credentials.ui.h.
        var iid=new Guid("FD596FFD-2318-558F-9DBE-D21DF43764A5");
        var ptr=Factory().RequestVerificationForWindowAsync(window,reason,ref iid);
        if(ptr==IntPtr.Zero)return false;
        IAsyncOperation<UserConsentVerificationResult> op;
        try {op=(IAsyncOperation<UserConsentVerificationResult>)Marshal.GetObjectForIUnknown(ptr);}
        finally {Marshal.Release(ptr);}
        var result=await Complete(op);
        return result==UserConsentVerificationResult.Verified;
    }
}
partial class Shell {
    bool verifying;
    bool helloOn=Hello.Required;
    async Task<bool> VerifyHello(string text) {
        if(verifying || ending)return false;
        verifying=true;
        try {return await Hello.Verify(Handle,text) && !ending;}
        catch {
            if(!ending)MessageBox.Show(this,"Проверка Windows Hello недоступна. Проверьте варианты входа в параметрах Windows.","Vela",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return false;
        } finally {verifying=false;}
    }
    async void ChangeHello() {
        if(isPrivate || verifying)return;
        bool enable=!helloOn;
        if(!await VerifyHello((enable?"Включить":"Отключить")+" проверку при запуске Vela"))return;
        try {
            Hello.Set(enable);
            helloOn=Hello.Required;
            Info(helloOn?"Проверка Windows Hello включена":"Проверка Windows Hello отключена");
        } catch { Info("Не удалось изменить настройку Windows Hello"); }
    }
}
}
