using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace Vela {
class HintBox : TextBox {
    public string Hint="";
    protected override void WndProc(ref Message m) {
        base.WndProc(ref m);
        if(m.Msg==15 && TextLength==0 && !IsDisposed && IsHandleCreated) {
            using(var g=CreateGraphics())TextRenderer.DrawText(g,Hint,Font,new Rectangle(2,0,Width-2,Height),
                Color.FromArgb(181,181,181),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
    }
}
class Page {
    public string Url="",Title="Новая вкладка",Error="";
    public Bitmap SiteIcon;
    public string IconHost="";
    public int IconRequest;
    public DateTime AllowSleep=DateTime.MinValue,NextCheck=DateTime.MinValue;
    public bool Low,OpeningVideo;
    public Page Opener;
    public bool CreatedByPage,Auxiliary,OpeningChild,Attached;
    public int Document;
    public void ClearIcon() {
        IconRequest++; SiteIcon?.Dispose(); SiteIcon=null; IconHost="";
    }
    public DateTime Used=DateTime.UtcNow;
    public CoreWebView2Controller View;
    public CoreWebView2 Web=>View?.CoreWebView2;
    public bool Opening,Loading,Keep,Protected,Checking,Audio;
    public int Generation,Blocked,Downloads;
    public string FilterId;
    public bool FilterPending;
    public long Memory=-1;
    public bool Home=>Url=="";
    public bool Sleeping=>!Home && View==null && !Opening && Error=="";
    public string Caption=>Sleeping?"Сон":Home?"":Opening?"…":Meter.Format(Memory);
}
enum ScreenKind { Web, Favorites, History, Memory, Settings, Privacy, Permissions, Passwords, Network, Extensions }
partial class Shell : Form {
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int sz);
    [DllImport("user32.dll")] static extern short GetKeyState(int key);
    readonly List<Page> pages=new List<Page>();
    readonly Stack<string> recent=new Stack<string>();
    readonly State state;
    readonly bool isPrivate;
    static ApplicationContext lifetime;
    static Shell normal,incognito;
    static string activeProxy;
    internal static bool DirectConnection {get;private set;}
    static Task<CoreWebView2Environment> environment;
    static void OpenShell(string[] args,State settings,bool hiddenHistory) {
        var window=new Shell(args,settings,hiddenHistory);
        if(hiddenHistory)incognito=window;else normal=window;
        window.FormClosed+=(s,e)=>{
            if(hiddenHistory)incognito=null;else normal=null;
            if(normal==null && incognito==null)lifetime.ExitThread();
        };
        window.Show();
    }
    internal static void Launch(ApplicationContext context,string[] args) {
        lifetime=context;
        var prefs=State.Read();
        SetActiveNetwork(prefs);
        bool priv=args.Contains("--private");
        OpenShell(args,priv?prefs.PrivateCopy():prefs,priv);
    }
    void OpenOther() {
        var other=isPrivate?normal:incognito;
        if(other==null) {
            OpenShell(new string[0],isPrivate?State.Read():state.PrivateCopy(),!isPrivate);
        } else if(!other.ending) {
            if(other.WindowState==FormWindowState.Minimized)other.WindowState=FormWindowState.Normal;
            other.Activate();
            if(!isPrivate && other.current!=null)other.Add();
        }
    }
    Page current;
    readonly Panel surface=new Panel {BackColor=Bg,Visible=false,TabStop=false};
    readonly HintBox address=new HintBox{Hint="Поиск или адрес"}, search=new HintBox{Hint="Введите запрос или адрес сайта"};
    readonly Timer tick=new Timer{Interval=3000};
    readonly Timer toastTimer=new Timer{Interval=2500};
    readonly ToolTip hint=new ToolTip {InitialDelay=450,ReshowDelay=150,AutoPopDelay=9000};
    string toast="";
    ScreenKind mode;
    int first,offset,ownId=Process.GetCurrentProcess().Id;
    long total=-1;
    bool sampling,ending,started,editing;
    readonly string[] requests;
    float scale=1f;
    int D(int v)=>(int)Math.Round(v*scale);
    int W=0,H=0;
    const int TopBar=98;
    Shell(string[] args,State settings,bool priv) {
        isPrivate=priv;state=settings;
        requests=args.Where(Nav.Valid).Take(40).ToArray();
        foreach(string arg in args) if(arg.StartsWith("--keep=") && int.TryParse(arg.Substring(7),out int n) && n>=0 && n<=50) state.Limit=n;
        AutoScaleMode=AutoScaleMode.None;
        using(var g=CreateGraphics()) scale=g.DpiX/96f;
        int dark=1,caption=ColorTranslator.ToWin32(Bg),captionText=ColorTranslator.ToWin32(Ink);
        try {
            DwmSetWindowAttribute(Handle,20,ref dark,4);
            if(!SystemInformation.HighContrast) {
                DwmSetWindowAttribute(Handle,35,ref caption,4);
                DwmSetWindowAttribute(Handle,36,ref captionText,4);
            }
        } catch {}
        Text="Vela";
        BackColor=Bg;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        DoubleBuffered=true;
        SetStyle(ControlStyles.ResizeRedraw,true);
        StartPosition=FormStartPosition.CenterScreen;
        var available=Screen.FromHandle(Handle).WorkingArea;
        MinimumSize=new Size(D(650),D(450));
        Size=new Size(Math.Min(available.Width,D(1170)),Math.Min(available.Height,D(800)));
        Location=new Point(available.Left+(available.Width-Width)/2,available.Top+(available.Height-Height)/2);
        Controls.Add(surface);
        // Keep the address editor out of WinForms' automatic focus traversal.
        address.TabStop=false;
        foreach (var t in new[]{address,search}) {
            t.BorderStyle=BorderStyle.None;
            t.Font=new Font("Segoe UI",(t==address?14:16)*scale,FontStyle.Regular,GraphicsUnit.Pixel);
            t.ForeColor=Ink; t.BackColor=t==address?Field:SearchBg;
            t.MaxLength=8192;
            t.ShortcutsEnabled=true;
            t.Visible=false;
            t.GotFocus+=(s,e)=>Invalidate();
            t.LostFocus+=(s,e)=>{
                if(t==address)EndAddress(true);
                Invalidate();
            };
            t.TextChanged+=(s,e)=>Invalidate();
            t.KeyDown+=(s,e)=>{
                if(e.KeyCode==Keys.Enter) { e.SuppressKeyPress=true; Submit(t); }
                if(e.KeyCode==Keys.Escape) { e.SuppressKeyPress=true; if(t==address)EndAddress(false);else t.Clear(); FocusPage(); Sync(); }
            };
            Controls.Add(t);
        }
        total=Meter.Bytes(ownId);
        Shown+=async (s,e)=>{
            if(!isPrivate && Hello.Required) {
                if(!await VerifyHello("Открыть обычное окно Vela")) {
                    if(!ending)Close();
                    return;
                }
            }
            if(ending)return;
            started=true;
            LayoutNow();
            var resume=ReadSession();
            if(requests.Length==0) {
                if(resume==null)Add();
                else SelectTab(resume);
            } else {
                // Explicit command-line URLs are new pages. Restored tabs stay asleep.
                foreach(var url in requests) {
                    if(ending) break;
                    var tab=Add(url,false);
                    SelectTab(tab,false);
                    await Wake(tab);
                }
            }
            if(ending)return;
            tick.Start(); Sample();
#if CHECKS
            if(!isPrivate)await RunChecks();
#endif
        };
        tick.Tick+=(s,e)=>Maintenance();
        toastTimer.Tick+=(s,e)=>{toastTimer.Stop();toast="";Invalidate();};
    }
    void Later(Action a) { if(!ending&&IsHandleCreated) BeginInvoke(new Action(()=>{if(!ending)a();})); }
    void Info(string text) { toast=text; toastTimer.Stop(); toastTimer.Start(); Invalidate(); }
    void Save() { if(!isPrivate && !state.Save()) Info("Не удалось сохранить данные"); }
    bool minimized,restorePending;
    HintBox restoreField;
    Page restoreTab;
    int restoreStart,restoreLength;
    string addressDraft,draftUrl;
    int draftStart,draftLength;
    void BeginAddress() {
        if(ending || current==null || !started || minimized)return;
        if(editing){address.Focus();return;}
        bool resume=addressDraft!=null && draftUrl==current.Url;
        address.Text=resume?addressDraft:current.Url;
        addressDraft=null;
        editing=true;
        address.Visible=true;
        address.Focus();
        if(resume)address.Select(draftStart,draftLength);
        else address.SelectAll();
        Invalidate();
    }
    void EndAddress(bool keepDraft) {
        if(!keepDraft)addressDraft=null;
        if(!editing)return;
        editing=false;
        if(keepDraft && !ending && current!=null && address.Text!=current.Url) {
            addressDraft=address.Text;draftUrl=current.Url;
            draftStart=address.SelectionStart;draftLength=address.SelectionLength;
        }
        address.Select(0,0);
        address.Visible=false;
        if(ActiveControl==address)ActiveControl=null;
        address.Text=current?.Url??"";
        Invalidate();
    }
    protected override void OnDeactivate(EventArgs e) {
        EndAddress(true);
        base.OnDeactivate(e);
    }
    void RememberFocus() {
        if(restorePending || minimized || current==null)return;
        EndAddress(true);
        restorePending=true;restoreTab=current;
        restoreField=search.Focused?search:proxyField?.Focused==true?proxyField:null;
        if(restoreField==null)return;
        restoreStart=restoreField.SelectionStart;restoreLength=restoreField.SelectionLength;
    }
    void RestoreFocus() {
        if(!restorePending || minimized)return;
        restorePending=false;
        var field=restoreField;restoreField=null;
        var tab=restoreTab;restoreTab=null;
        if(tab!=current || editing)return;
        if(field!=null && field.Visible) {
            field.Focus();
            field.Select(restoreStart,restoreLength);
        } else {
            FocusPage();Sync();
        }
    }
    protected override void OnResize(EventArgs e) {
        base.OnResize(e);
        if(!started || ending)return;
        bool was=minimized;
        minimized=WindowState==FormWindowState.Minimized;
        LayoutNow();
        if(was!=minimized) {
            if(!minimized && current!=null)SetBudget(current,false);
            Sync();
            if(!minimized){Later(RestoreFocus);Sample();}
        }
    }
    protected override void OnLocationChanged(EventArgs e) {
        base.OnLocationChanged(e);
        if(started && !ending) {try {current?.View?.NotifyParentWindowPositionChanged();} catch {}}
    }
    void LayoutNow() {
        if(WindowState==FormWindowState.Minimized)return;
        W=(int)(ClientSize.Width/scale); H=(int)(ClientSize.Height/scale);
        int top=fullPage==null?D(TopBar):0;
        surface.SetBounds(0,top,ClientSize.Width,Math.Max(1,ClientSize.Height-top));
        PositionAddress();
        search.SetBounds(D(SearchBox.X+48),D(SearchBox.Y+29)-search.PreferredHeight/2,D(SearchBox.Width-106),search.PreferredHeight);
        if(current?.View!=null) current.View.Bounds=surface.ClientRectangle;
        EnsureTab();
        PositionProxy();
        Invalidate();
    }
    void FocusPage() {
        EndAddress(true);
        ActiveControl=null;
        if(mode==ScreenKind.Web && current!=null) {
            if(current.Home) search.Focus();
            else if(current.View!=null && surface.Visible) {try{current.View.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);}catch{}}
        }
    }
    void PositionAddress() {
        address.SetBounds(D(157),D(69)-address.PreferredHeight/2,D(Math.Max(44,W-436-(StorePage!=null?132:0))),address.PreferredHeight);
    }
    void Sync() {
        if(ending || current==null) return;
        PositionAddress();
        if(current.Home)search.Top=D(SearchBox.Y+29)-search.PreferredHeight/2;
        if(draftUrl!=current.Url)addressDraft=null;
        if(!editing && address.Text!=current.Url){address.Text=current.Url;address.SelectionStart=0;}
        bool web=mode==ScreenKind.Web;
        search.Visible=web && current.Home;
        var view=current.View;
        bool show=web && !minimized && view!=null && current.Error=="";
        if(show)SetBudget(current,false);
        if(!current.Home && sky!=null){sky.Dispose();sky=null;}
        surface.Visible=show;
        if(view!=null) {
            if(show) view.Bounds=surface.ClientRectangle;
            if(view.IsVisible!=show) view.IsVisible=show;
        }
        PositionProxy();
        string title=isPrivate?"Vela  ·  Приватное окно":(current.Home?"Vela":current.Title+"  —  Vela");
        if(Text!=title)Text=title;
        Invalidate();
    }
    void Toggle(ScreenKind next) {
        ExitFullPage(true);
        if(next==ScreenKind.Settings && mode>=ScreenKind.Settings)next=mode;
        mode=mode==next?ScreenKind.Web:next; offset=0;
        ActiveControl=null; Sync(); FocusPage();
        if(mode==ScreenKind.Memory)Sample();
        if(mode==ScreenKind.Permissions)ReadPermissions();
        if(mode==ScreenKind.Network)ShowProxy();
        if(mode==ScreenKind.Extensions)ReadExtensions();
    }
    Page Add(string url="",bool activate=true) {
        var t=new Page{Url=url,Title=url==""?"Новая вкладка":new Uri(url).Host};
        pages.Add(t);
        if(activate)SelectTab(t);
        return t;
    }
    void SelectTab(Page t,bool wake=true) {
        if(!pages.Contains(t))return;
        EndAddress(false);
        ActiveControl=null;
        if(current!=null && current!=t){
            ExitFullPage(true);
            if(current.View!=null)current.View.IsVisible=false;
            current.Used=DateTime.UtcNow;
        }
        current=t; t.Used=DateTime.UtcNow;t.NextCheck=DateTime.MinValue;
        mode=ScreenKind.Web; offset=0;
        search.Clear();
        EnsureTab(); Sync();
        if(wake && t.Sleeping) _=Wake(t);
        else FocusPage();
        Trim();
    }
    void Release(Page t) {
        if(fullPage==t && !ending)ExitFullPage(false);
        ClearVideo(t);t.OpeningVideo=false;t.Low=false;t.NextCheck=DateTime.MinValue;
        t.FilterId=null;t.FilterPending=false;
        t.Generation++; t.Opening=t.Loading=t.Checking=t.Audio=t.Protected=false;
        var view=t.View; t.View=null; t.Memory=-1;
        if(view!=null){try{view.Close();}catch{}}
    }
    void ClosePage(Page t) {
        int i=pages.IndexOf(t);
        if(i<0)return;
        if(networkBusy && pages.Count==1){Info("Дождитесь смены подключения");return;}
        if(t.Downloads>0 && MessageBox.Show(this,"Загрузка файла может прерваться. Закрыть вкладку?","Vela",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        if(!t.Auxiliary && Nav.Valid(t.Url))recent.Push(t.Url);
        var opener=t.Opener;
        foreach(var child in pages)if(child.Opener==t)child.Opener=null;
        pages.RemoveAt(i); Release(t);t.ClearIcon();
        if(pages.Count==0){Close();return;}
        if(current==t)SelectTab(opener!=null && pages.Contains(opener)?opener:pages[Math.Min(i,pages.Count-1)]);
        EnsureTab(); Invalidate();
    }
    bool readyToExit;
    protected override void OnFormClosing(FormClosingEventArgs e) {
        if(!readyToExit && e.CloseReason==CloseReason.UserClosing) {
            e.Cancel=true;
            if(ending)return;
            if(networkBusy){Info("Дождитесь смены подключения");return;}
            if(pages.Any(t=>t.Downloads>0) && MessageBox.Show(this,"Есть активные загрузки. Закрыть Vela?","Vela",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            if(newProgram!=null) {
                if(!SaveSession()){Info("Не удалось сохранить вкладки. Обновление отложено.");return;}
                try { Releases.Prepare(newManifest,newProgram); }
                catch {MessageBox.Show(this,"Не удалось подготовить обновление. Проверьте имя Vela.exe и право записи в его папку.","Обновление Vela");return;}
            } else if(!SaveSession() && MessageBox.Show(this,"Не удалось сохранить список вкладок. Закрыть Vela без сохранения?","Vela",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            ending=true;
            BeginInvoke(new Action(Shutdown));
            return;
        }
        if(!ending)SaveSession();
        ending=true;tick.Stop();toastTimer.Stop();
        foreach(var t in pages){Release(t);t.ClearIcon();}
        hint.Dispose(); tick.Dispose();toastTimer.Dispose();
        sky?.Dispose();
        foreach(var f in fonts.Values) f.Dispose();
        base.OnFormClosing(e);
    }
    async void Shutdown() {
        tick.Stop();toastTimer.Stop();
        try {
            Hide();
            var exited=new TaskCompletionSource<bool>();
            var environment=CurrentEnvironment;
            var env=environment!=null && environment.Status==TaskStatus.RanToCompletion?environment.Result:null;
            var other=isPrivate?normal:incognito;
            bool running=pages.Any(p=>p.View!=null) && (other==null || other.CurrentEnvironment!=environment || !other.pages.Any(p=>p.View!=null));
            if(env!=null && running)env.BrowserProcessExited+=(s,e)=>exited.TrySetResult(true);
            foreach(var t in pages)Release(t);
            if(env!=null && running) await Task.WhenAny(exited.Task,Task.Delay(5000));
        } finally {
            readyToExit=true;
            if(IsHandleCreated)BeginInvoke(new Action(Close));
        }
    }
    void Submit(TextBox box) {
        if(current==null || ending)return;
        string url=Nav.Parse(box.Text,state.Engine);
        if(url==null){Info("Введите запрос или адрес HTTP / HTTPS");return;}
        Go(url);
    }
    void Go(string url) {
        if(!Nav.Valid(url))return;
        EndAddress(false);
        var t=current; mode=ScreenKind.Web; ActiveControl=null;
        search.Clear(); t.Error=""; t.Title=new Uri(url).Host;t.Url=new Uri(url).AbsoluteUri;
        Sync();
        if(t.Opening)return;
        if(t.View==null) _=Wake(t);
        else {t.Web.Navigate(t.Url);FocusPage();}
    }
    void Reload() {
        if(mode!=ScreenKind.Web){Toggle(mode);return;}
        if(current.Home) {search.Focus();return;}
        if(current.View==null) {current.Error="";_=Wake(current);}
        else if(current.Loading) current.Web.Stop(); else current.Web.Reload();
    }
    void Back() {if(mode!=ScreenKind.Web)Toggle(mode);else if(current.Web?.CanGoBack==true)current.Web.GoBack();}
    void Forward() {if(mode==ScreenKind.Web&&current.Web?.CanGoForward==true)current.Web.GoForward();}
    void Mark() {
        if(!Nav.Valid(current.Url))return;
        if(state.Bookmarks.RemoveAll(x=>x.Url==current.Url)==0) {
            homePage=0;
            state.Bookmarks.Insert(0,new Item{Icon=PackIcon(current.SiteIcon),Title=current.Title,Url=current.Url,Time=DateTime.Now});
            Info("Закладка добавлена");
        } else Info("Закладка удалена");
        Save(); Invalidate();
    }
    bool IsCommand(Keys k) {
        if(k==Keys.Escape && fullPage!=null)return true;
        return k==(Keys.Control|Keys.Shift|Keys.P)||k==(Keys.Control|Keys.Shift|Keys.N)||k==(Keys.Control|Keys.T)||k==(Keys.Control|Keys.W)||k==(Keys.Control|Keys.H)||k==(Keys.Control|Keys.D)
            ||k==(Keys.Control|Keys.Shift|Keys.E)||k==(Keys.Control|Keys.Shift|Keys.O)||k==(Keys.Control|Keys.Shift|Keys.T)||k==(Keys.Control|Keys.R)||k==Keys.F5
            ||k==(Keys.Alt|Keys.Left)||k==(Keys.Alt|Keys.Right)||k==(Keys.Control|Keys.Tab)||k==(Keys.Control|Keys.Shift|Keys.Tab)||k==(Keys.Shift|Keys.Escape)
            ||k==(Keys.Control|Keys.Oemcomma)||((k&Keys.Modifiers)==Keys.Control && (int)(k&Keys.KeyCode)>=49&&(int)(k&Keys.KeyCode)<=57);
    }
    void Command(Keys k) {
        if(current==null)return;
        switch(k) {
            case Keys.Escape:ExitFullPage(true);break;
            case Keys.Control|Keys.Shift|Keys.P:ToggleVideo();break;
            case Keys.Control|Keys.Shift|Keys.N:if(isPrivate)Add();else OpenOther();break;
            case Keys.Control|Keys.T:Add();break;
            case Keys.Control|Keys.W:ClosePage(current);break;
            case Keys.Control|Keys.D: Mark();break;
            case Keys.Control|Keys.H:Toggle(ScreenKind.History);break;
            case Keys.Control|Keys.Shift|Keys.E:Toggle(ScreenKind.Extensions);break;
            case Keys.Control|Keys.Shift|Keys.O:Toggle(ScreenKind.Favorites);break;
            case Keys.Control|Keys.Shift|Keys.T:if(recent.Count>0)Add(recent.Pop());break;
            case Keys.Control|Keys.Oemcomma:Toggle(ScreenKind.Settings);break;
            case Keys.Shift|Keys.Escape:Toggle(ScreenKind.Memory);break;
            case Keys.Control|Keys.R:case Keys.F5:Reload();break;
            case Keys.Alt|Keys.Left:Back();break;
            case Keys.Alt|Keys.Right:Forward();break;
            case Keys.Control|Keys.Tab:case Keys.Control|Keys.Shift|Keys.Tab:
                SelectTab(pages[(pages.IndexOf(current)+pages.Count+((k&Keys.Shift)!=0?-1:1))%pages.Count]);break;
            default:int num=(int)(k&Keys.KeyCode)-49;if(num==8)num=pages.Count-1;if(num>=0 && num<pages.Count)SelectTab(pages[num]);break;
        }
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key) {
        if(IsCommand(key)){Command(key);return true;}
        if(key==Keys.Escape&&mode!=ScreenKind.Web){Toggle(mode);return true;}
        if(mode!=ScreenKind.Web && (key==Keys.PageDown || key==Keys.PageUp)){ScrollList(key==Keys.PageDown?5:-5);return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
}
}
