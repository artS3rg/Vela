using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Vela {
partial class Shell {
    HintBox proxyField;
    const int DirectMode=4;
    int proxyType;
    bool ManualProxy=>proxyType>0 && proxyType<DirectMode;
    bool NetworkPending=>state.NoProxy!=DirectConnection || (!state.NoProxy && (state.Proxy??"")!=activeProxy);
    static void SetActiveNetwork(State settings) {
        DirectConnection=settings.NoProxy;
        activeProxy=DirectConnection?"":settings.Proxy??"";
    }
    void RestartNetwork() {
        if(!NetworkPending || ending || isPrivate)return;
        if(incognito!=null || pages.Any(t=>t.Downloads>0) || checkingUpdate || storeBusy || extensionsBusy) {
            MessageBox.Show(this,"Закройте приватное окно и дождитесь завершения загрузок.","Перезапуск Vela");
            return;
        }
        if(MessageBox.Show(this,"Перезапустить Vela для изменения подключения? Вкладки сохранятся. Несохранённые данные в формах могут пропасть.",
            "Перезапуск Vela",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        RestartAfterNetworkChange();
    }
    void RestartAfterNetworkChange() {
        if(!SaveSession()){Info("Не удалось сохранить вкладки");return;}
        Start.RestartForNetwork=true;
        Close();
        if(!ending)Start.RestartForNetwork=false;
    }
    string proxyMessage="";
    static readonly string[] protocols={"","http","https","socks5"};
    static int NavHeight(int height)=>height<535?47:66;
    void ShowProxy() {
        if(isPrivate)return;
        if(proxyField==null){
            proxyField=new HintBox{Hint="127.0.0.1:8080",BorderStyle=BorderStyle.None,ForeColor=Ink,BackColor=PanelBg,
                Font=new Font("Segoe UI",15*scale,FontStyle.Regular,GraphicsUnit.Pixel),MaxLength=280};
            proxyField.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;SaveProxy();}};
            Controls.Add(proxyField);
        }
        var parts=(state.Proxy??"").Split(new[]{"://"},StringSplitOptions.None);
        proxyType=state.NoProxy?DirectMode:parts.Length==2?Math.Max(0,Array.IndexOf(protocols,parts[0])):0;
        proxyField.Text=parts.Length==2?parts[1]:"";
        proxyMessage="";PositionProxy();Invalidate();
    }
    void PositionProxy() {
        if(proxyField==null)return;
        proxyField.Visible=mode==ScreenKind.Network && ManualProxy;
        if(!proxyField.Visible)return;
        int w=Math.Min(850,W-78);
        proxyField.SetBounds(D((W-w)/2+13),D(TopBar+80+NavHeight(H)+73)-proxyField.PreferredHeight/2,D(w-195),proxyField.PreferredHeight);
    }
    void SaveProxy() {
        if(isPrivate)return;
        string old=state.Proxy;
        bool direct=state.NoProxy;
        string address=old;
        if(proxyType==0)address="";
        if(ManualProxy && !ProxyAddress(protocols[proxyType]+"://"+proxyField.Text.Trim(),out address)) {
            proxyMessage="Введите сервер и порт от 1 до 65535. Например, 127.0.0.1:8080";
        } else {
            // Keep the manual server when direct mode is selected.
            state.NoProxy=proxyType==DirectMode;
            state.Proxy=address;
            if(!state.Save()){
                state.NoProxy=direct;state.Proxy=old;proxyMessage="Не удалось сохранить настройки";
            } else {
                if(environment==null && incognito==null)SetActiveNetwork(state);
                proxyMessage=NetworkPending?"Сохранено. Для применения перезапустите Vela.":"Сохранено. Настройка уже действует.";
            }
        }
        Invalidate();
    }
    void Settings(Graphics g,int x,int y,int w) {
        string[] labels={"Основные","Защита","Разрешения","Пароли","Прокси","Расширения"};
        if(w<710)labels[2]="Доступы";
        for(int i=0;i<labels.Length;i++) {
            ScreenKind target=ScreenKind.Settings+i;
            Button(g,new Rectangle(x+w*i/labels.Length,y,w*(i+1)/labels.Length-w*i/labels.Length-4,36),labels[i],()=>{if(mode!=target){
                mode=ScreenKind.Web;Toggle(target);
            }},mode==target);
        }
        y+=NavHeight(H);
        int dy=Math.Max(43,Math.Min(67,(H-y-12)/4));
        int left=x+Math.Min(275,w/3);
        void Row(string header,string[] options,int selected,Action<int> change) {
            int btn=(x+w-left)/options.Length;
            Label(g,header,x,y,left-x-6,40,14,Ink,true);
            for(int i=0;i<options.Length;i++) {
                int id=i;
                Button(g,new Rectangle(left+i*btn,y+1,btn-6,37),options[i],()=>{if(id!=selected)change(id);},i==selected);
            }
            y+=dy;
        }
        void Note(string line) {
            if(y+22<=H)Label(g,line,x,y,w,22,13,Mute);
            y+=24;
        }
        var onOff=new[]{"Включено","Выключено"};
        if(mode==ScreenKind.Settings) {
            int[] limits={1,3,5,8,0},mins={5,15,30,0};
            string[] engines={"Google","Яндекс","DuckDuckGo"};
            Row("Страниц в памяти",new[]{"1","3","5","8","Без лимита"},Array.IndexOf(limits,state.Limit),n=>{state.Limit=limits[n];Save();Trim();});
            Row("Выгружать через",new[]{"5 мин","15 мин","30 мин","Никогда"},Array.IndexOf(mins,state.Minutes),n=>{state.Minutes=mins[n];Save();Trim();});
            Row("Поиск",engines,Array.IndexOf(engines,state.Engine),n=>{state.Engine=engines[n];Save();});
            Row("Реклама и трекеры",new[]{"Блокировать","Пропускать"},state.Block?0:1,n=>UpdateProfile(n==0,state.SavePasswords));
            Note(isPrivate?"Изменения действуют до закрытия приватного окна.":"ПКМ по вкладке оставляет её в памяти. После выгрузки сайт откроется заново.");
            Note("Закреплённые страницы, ввод в форму и медиаплееры могут превысить лимит.");
        } else if(mode==ScreenKind.Privacy) {
            Row("Реклама и трекеры",new[]{"Блокировать","Пропускать"},state.Block?0:1,n=>UpdateProfile(n==0,state.SavePasswords));
            Row("Сторонние cookie",new[]{"Блокировать","По умолчанию"},state.BlockCookies?0:1,n=>ChangeCookies(n==0));
            Note("После изменения обновите открытые страницы. Некоторые формы входа могут требовать cookie.");
            Note("На YouTube фильтр также убирает рекламные карточки и вставки плеера.");
            Note("Счётчик на щите учитывает только заблокированные сетевые запросы.");
            y+=12;
            Note(isPrivate?"История, вкладки и закладки этого окна не сохраняются.":"Ctrl+Shift+N открывает приватное окно с отдельными данными сайтов.");
            Note("Приватный режим не скрывает IP-адрес. Скачанные файлы остаются на диске.");
        } else if(mode==ScreenKind.Passwords) {
            if(isPrivate){Note("В приватном окне пароли из обычного профиля недоступны. Новые пароли не сохраняются.");return;}
            Row("Сохранение паролей",onOff,state.SavePasswords?0:1,n=>UpdateProfile(state.Block,n==0));
            Row("Hello при запуске",onOff,helloOn?0:1,n=>ChangeHello());
            Button(g,new Rectangle(x,y+1,Math.Min(310,w),37),"Удалить все сохранённые пароли",ErasePasswords);
            y+=dy+3;
            Note("Если отключить сохранение, WebView2 продолжит подставлять уже сохранённые пароли.");
            Note("Windows Hello проверяет вход в обычное окно при запуске Vela.");
            Note("Обновить пароль можно при следующем входе. Просмотр списка паролей недоступен.");
        } else if(mode==ScreenKind.Permissions) {
            if(permissionBusy){Note("Загружаем разрешения…");return;}
            if(permissionError!=""){Note(permissionError);return;}
            if(site==null) {Note("Откройте сайт по HTTPS, затем вернитесь сюда, чтобы настроить доступ.");Note("Пока нет сайтов с сохранёнными разрешениями.");return;}
            var list=sites.Keys.ToList();
            int pos=list.IndexOf(site);
            Label(g,site,x,y,w-149,37,16,Ink,true);
            Label(g,(pos+1)+" / "+list.Count,x+w-151,y,69,37,13,Mute,false,2);
            IconButton(g,x+w-58,y+18,"back","Предыдущий сайт",()=>site=list[pos-1],false,pos>0);
            IconButton(g,x+w-20,y+18,"next","Следующий сайт",()=>site=list[pos+1],false,pos+1<list.Count);
            y+=dy;
            for(int i=0;i<3;i++) {
                int idx=i;
                Row(kindsText[idx],new[]{"Спрашивать","Разрешить","Запретить"},Array.IndexOf(decisions,sites[site][idx]),n=>ReadPermissions(site,idx,n));
            }
            Note("Настройки действуют для указанного адреса. После изменения обновите страницу.");
            if(isPrivate)Note("Разрешения временные и действуют в приватном профиле.");
        } else if(mode==ScreenKind.Network) {
            NoteProxy(g,x,y,w);
        } else if(mode==ScreenKind.Extensions) {
            PaintExtensions(g,x,y,w);
        }
    }
    void NoteProxy(Graphics g,int x,int y,int w) {
        if(!isPrivate) {
            var names=new[]{"Системный","HTTP","HTTPS","SOCKS5","Без прокси"};
            int[] order={DirectMode,0,1,2,3};
            for(int i=0;i<order.Length;i++){
                int id=order[i];
                Button(g,new Rectangle(x+i*(w/5),y,w/5-5,37),names[id],()=>{
                    proxyType=id;proxyMessage="";PositionProxy();if(ManualProxy)proxyField.Focus();
                },id==proxyType);
            }
            if(ManualProxy)Round(g,new Rectangle(x,y+53,w-168,40),10,PanelBg,Line);
            else Label(g,proxyType==DirectMode?"Подключаться напрямую, без прокси Windows":"Использовать параметры Windows",x,y+53,w-175,40,15,Ink,true);
            Button(g,new Rectangle(x+w-153,y+53,148,40),"Сохранить",SaveProxy,true);
            y+=104;
            if(NetworkPending)Button(g,new Rectangle(x+w-153,y,148,35),"Перезапустить",RestartNetwork);
            string hint=NetworkPending?"Есть изменения. Перезапустите Vela.":"Выберите режим подключения и нажмите «Сохранить».";
            Label(g,proxyMessage==""?hint:proxyMessage,x,y,w-(NetworkPending?165:0),35,14,Ink,true);
            y+=39;
        }
        string active=DirectConnection?"без прокси":activeProxy==""?"системные настройки Windows":activeProxy;
        Label(g,"Текущее подключение — "+active,x,y,w,22,13,Mute);
        Label(g,isPrivate?"Прокси настраивается в обычном окне.":proxyType==DirectMode?
            "Режим «Без прокси» охватывает сайты, обновления Vela и загрузку расширений.":
            "Для ручного прокси укажите сервер и порт без логина и пароля.",x,y+23,w,22,13,Mute);
    }
}
}
