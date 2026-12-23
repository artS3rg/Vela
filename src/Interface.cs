using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Vela {
partial class Shell {
    class Hit {
        public Rectangle Box; public Action Click,Other,Middle; public string Tip;
    }
    readonly List<Hit> hits=new List<Hit>();
    Point mouse=new Point(-1,-1);
    void HitBox(Rectangle r,Action click,string tip="",Action other=null,Action middle=null) {
        hits.Add(new Hit{Box=r,Click=click,Other=other,Middle=middle,Tip=tip});
    }
    Hit At(Point pt)=>hits.LastOrDefault(a=>a.Box.Contains(pt));
    Point Pt(MouseEventArgs e)=>new Point((int)(e.X/scale),(int)(e.Y/scale));
    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        mouse=Pt(e);
        HoverKey(CaptionKey(mouse));
        var hit=At(mouse);
        Cursor=hit==null?Cursors.Default:Cursors.Hand;
        string tip=hit?.Tip??"";
        if(hint.GetToolTip(this)!=tip)hint.SetToolTip(this,tip);
        var next=hit?.Box??Rectangle.Empty;
        if(lastOver!=next){lastOver=next;Invalidate();}
    }
    Rectangle lastOver;
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);mouse=new Point(-1,-1);lastOver=Rectangle.Empty;if(windowHover!=1)HoverKey(-1);Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        if(ending || current==null)return;
        int key=CaptionKey(Pt(e));
        if(key>=0){
            if(e.Button==MouseButtons.Left){windowPress=key;Capture=true;HoverKey(key);}
            return;
        }
        if(e.Button==MouseButtons.XButton1){Back();return;}
        if(e.Button==MouseButtons.XButton2){Forward();return;}
        var hit=At(Pt(e));
        if(hit==null){FocusPage();return;}
        if(e.Button==MouseButtons.Left)hit.Click?.Invoke();
        if(e.Button==MouseButtons.Right)hit.Other?.Invoke();
        if(e.Button==MouseButtons.Middle)hit.Middle?.Invoke();
        if(!ending)Invalidate();
    }
    int rowsCount,rowsVisible;
    void ScrollList(int lines) {offset=Math.Max(0,Math.Min(offset+lines,rowsCount-rowsVisible));Invalidate();}
    protected override void OnMouseWheel(MouseEventArgs e) {
        base.OnMouseWheel(e);
        if(e.Y<=D(43)) {
            first=Math.Max(0,Math.Min(first-Math.Sign(e.Delta),pages.Count-Capacity));Invalidate();
        } else if(mode!=ScreenKind.Web)ScrollList(-Math.Sign(e.Delta)*3);
    }
    // Reserve fixed areas for the window controls, new tab button and a draggable gap.
    int StripWidth=>W-WindowKeys-48-36-54-(isPrivate?108:0);
    int Capacity=>Math.Max(1,(StripWidth-(pages.Count*134>StripWidth?68:0))/134);
    void EnsureTab() {
        first=Math.Max(0,Math.Min(first,pages.Count-Capacity));int i=pages.IndexOf(current);
        if(i<first)first=Math.Max(0,i);
        if(i>=first+Capacity)first=i-Capacity+1;
    }
    Rectangle SearchBox {
        get {int w=Math.Min(W-108,586);return new Rectangle((W-w)/2,TopBar+(state.Bookmarks.Count>0 && !isPrivate?Math.Max(95,(int)((H-TopBar)*.29)): (int)((H-TopBar)*.404)-12),w,58);}
    }
    void IconButton(Graphics g,int x,int y,string icon,string text,Action act,bool selected=false,bool enabled=true,Action other=null) {
        var box=new Rectangle(x-16,y-16,32,32);
        if(enabled)HitBox(box,act,text,other);
        if(selected || (enabled&&box.Contains(mouse))) Round(g,box,8,selected?(box.Contains(mouse)?Ink:Accent):Hover);
        Glyph(g,icon,x,y,selected?Bg:enabled?Ink:C("656565"));
    }
    void Button(Graphics g,Rectangle box,string caption,Action act,bool active=false,string icon=null) {
        bool over=box.Contains(mouse);
        Round(g,box,9,active?(over?Ink:Accent):over?Hover:PanelBg,active?Accent:over?Mute:Line);
        if(icon!=null)Glyph(g,icon,box.Left+21,box.Top+box.Height/2,active?Bg:Accent,.94f);
        int shift=icon==null?0:22;
        Label(g,caption,box.Left+shift,box.Top,box.Width-shift,box.Height,14,active?Bg:Ink,true,1);
        HitBox(box,act);
    }
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics;g.Clear(Bg);hits.Clear();
        if(fullPage!=null||ending||current==null||W<100||H<100)return;
        g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        PaintBar(g);
        if(mode!=ScreenKind.Web)PaintList(g);
        else if(current.Home)PaintHome(g);
        else if(current.View==null) {
            var cy=(H+TopBar)/2;
            Label(g,current.Error==""?"Загрузка…":current.Error,30,cy-50,W-60,40,19,Ink,true,1);
            if(current.Error!="")Button(g,new Rectangle(W/2-85,cy+5,170,38),"Повторить",Reload,true,"reload");
        }
        if(toast!="") {
            var r=new Rectangle(Math.Max(48,W-WindowKeys-428),6,410,32);Round(g,r,9,Sel,C("858585"));Label(g,toast,r.X+8,6,r.Width-16,32,14,Accent,true,1);
        }
    }
    void PaintBar(Graphics g) {
        Fill(g,Bar,0,42,W+1,56);
        Sail(g,14,11,22);
        HitBox(new Rectangle(4,4,36,36),()=>Add(),"Новая вкладка  ·  Ctrl+T");
        int x=48;
        if(pages.Count>Capacity) {
            IconButton(g,x+14,21,"back","Вкладки левее",()=>{first--;},false,first>0);x+=34;
        }
        int end=Math.Min(pages.Count,first+Capacity);
        int width=Math.Min(240,(StripWidth-(pages.Count>Capacity?68:0))/Math.Max(1,end-first));
        for(int i=first;i<end;i++) {
            Page t=pages[i];bool active=t==current;
            var r=new Rectangle(x,6,width-4,34);bool hot=r.Contains(mouse);
            if(hot||active)Round(g,r,9,active?Hover:Bar);
            if(active)Round(g,new Rectangle(x+10,38,width-24,2),1,Accent);
            HitBox(r,()=>SelectTab(t),t.Title+(t.Home?"":"\n"+t.Caption)+"\nПКМ — оставить в памяти",()=>{if(!t.Home){t.Keep=!t.Keep;Info(t.Keep?(t.Sleeping?"Не выгружать после открытия":"Вкладка останется в памяти"):"Автовыгрузка включена");Trim();}},()=>ClosePage(t));
            if(t.Home)Sail(g,x+11,15,15);
            else if(t.SiteIcon!=null) {
                g.DrawImage(t.SiteIcon,x+11,15,16,16);
                if(t.Keep||t.Audio) {
                    Ball(g,Bar,x+27,29,7);
                    Glyph(g,t.Audio?"audio":"pin",x+27,29,Accent,.6f);
                }
            } else Glyph(g,t.Sleeping?"sleep":t.Audio?"audio":t.Keep?"pin":"globe",x+19,23,active?Accent:Mute,.85f);
            if(!t.Home && width<185) {
                Label(g,t.Title,x+33,7,width-65,16,12,active?Ink:Mute,true);
                Label(g,t.Caption,x+33,22,width-65,14,10,t.Sleeping?Mute:Accent);
            } else {
                int mem=t.Home?0:54;
                Label(g,t.Title,x+34,6,width-68-mem,33,13,active?Ink:Mute,true);
                if(!t.Home)Label(g,t.Caption,x+width-89,6,53,33,11,t.Sleeping?Mute:Accent,false,2);
            }
            var exit=new Rectangle(x+width-31,10,24,24);
            if(exit.Contains(mouse))Round(g,exit,7,C("555555"));
            Glyph(g,"close",exit.X+12,22,active?Ink:Mute,.83f);
            HitBox(exit,()=>ClosePage(t),"Закрыть  ·  Ctrl+W",null,()=>ClosePage(t));
            x+=width;
        }
        if(pages.Count>Capacity){IconButton(g,x+13,21,"next","Вкладки правее",()=>first++,false,end<pages.Count);x+=34;}
        IconButton(g,x+16,22,"add","Новая вкладка  ·  Ctrl+T",()=>Add());
        if(isPrivate){
            var badge=new Rectangle(W-WindowKeys-119,7,109,29);
            Round(g,badge,10,Accent);
            Label(g,"Приватно",badge.X,badge.Y,badge.Width,badge.Height,14,Bg,true,1);
            HitBox(badge,OpenOther,"Вернуться в обычное окно");
        }
        DrawWindowKeys(g);
        IconButton(g,24,69,"back","Назад  ·  Alt+←",Back,false,mode!=ScreenKind.Web||current.Web?.CanGoBack==true);
        IconButton(g,60,69,"next","Вперёд  ·  Alt+→",Forward,false,mode==ScreenKind.Web&&current.Web?.CanGoForward==true);
        IconButton(g,96,69,current.Loading?"close":"reload","Обновить / остановить",Reload,false,!current.Home||mode!=ScreenKind.Web);
        var box=new Rectangle(118,50,W-318,38);
        Round(g,box,12,Field,address.Focused?Accent:Line);
        Glyph(g,current.Home?"search":"globe",139,69,Mute,.85f);
        if(!editing) {
            bool empty=current.Url=="";
            Label(g,empty?address.Hint:current.Url,157,50,(int)(address.Width/scale),38,14,empty?Mute:Ink);
        }
        HitBox(box,BeginAddress,"Нажмите, чтобы изменить адрес");
        bool mark=state.Bookmarks.Any(a=>a.Url==current.Url);
        if(StorePage!=null)Button(g,new Rectangle(W-406,54,126,30),storeBusy?"Загрузка…":"Установить",InstallFromStore,true);
        IconButton(g,W-258,69,"pip",(pip!=null?"Вернуть видео во вкладку":"Картинка в картинке")+"  ·  Ctrl+Shift+P",ToggleVideo,pip!=null,pip!=null || (current.View!=null && !current.Opening && mode==ScreenKind.Web));
        IconButton(g,W-221,69,mark?"starred":"star","Закладка  ·  Ctrl+D",Mark,mark,!current.Home);
        string proxyTip=isPrivate?"Подключение — "+RouteName+"  ·  Изменить в обычном окне":
            "Прокси — "+RouteName+"\nНажмите, чтобы "+(DirectConnection?(String.IsNullOrEmpty(state.Proxy)?"включить системный режим":"включить прокси"):"подключаться напрямую")+
            "\nПравая кнопка — настройки прокси";
        IconButton(g,W-177,69,DirectConnection?"direct":"proxy",networkBusy?"Переключаем подключение…":proxyTip,
            ToggleProxy,!DirectConnection && activeProxy!="",!networkBusy,()=>Toggle(ScreenKind.Network));
        IconButton(g,W-139,69,"shield","Реклама и трекеры  ·  "+(state.Block?current.Blocked+" запросов в фильтре":"выключено"),()=>UpdateProfile(!state.Block,state.SavePasswords),state.Block);
        IconButton(g,W-101,69,"book","Закладки  ·  Ctrl+Shift+O",()=>Toggle(ScreenKind.Favorites),mode==ScreenKind.Favorites);
        IconButton(g,W-63,69,"ram","Память  ·  "+Meter.Format(total)+"  ·  Shift+Esc",()=>Toggle(ScreenKind.Memory),mode==ScreenKind.Memory);
        IconButton(g,W-25,69,"settings","Настройки  ·  Ctrl+,",()=>Toggle(ScreenKind.Settings),mode>=ScreenKind.Settings);
        Fill(g,Line,0,97,W+1,1);
    }
    int homePage;
    void PaintBookmarks(Graphics g,Rectangle box) {
        int columns=3, width=Math.Min(740,W-80),left=(W-width)/2;
        int y=box.Bottom+12, count=state.Bookmarks.Count;
        int rows=Math.Min(3,Math.Max(1,(H-55-y-42)/60));
        int size=columns*rows, last=(count-1)/size;
        homePage=Math.Min(homePage,last);
        Button(g,new Rectangle(left,y,144,32),"Все закладки",()=>Toggle(ScreenKind.Favorites),false,"book");
        Button(g,new Rectangle(left+151,y,115,32),"История",()=>Toggle(ScreenKind.History),false,"history");
        if(last>0) {
            Label(g,(homePage+1)+" / "+(last+1),left+width-165,y,88,32,13,Mute,false,2);
            IconButton(g,left+width-53,y+16,"back","Предыдущие закладки",()=>homePage--,false,homePage>0);
            IconButton(g,left+width-16,y+16,"next","Следующие закладки",()=>homePage++,false,homePage<last);
        }
        y+=41;
        int step=(width+9)/columns;
        for(int i=0;i<size && homePage*size+i<count;i++) {
            var a=state.Bookmarks[homePage*size+i];
            var r=new Rectangle(left+i%columns*step,y+i/columns*60,step-9,52);
            var host=new Uri(a.Url).IdnHost;
            if(host.StartsWith("www."))host=host.Substring(4);
            bool over=r.Contains(mouse);
            Round(g,r,11,over?Hover:PanelBg,over?Mute:Line);
            using(var icon=UnpackIcon(a.Icon)) {
                if(icon!=null)g.DrawImage(icon,r.X+13,r.Y+17,18,18);
                else {
                    Round(g,new Rectangle(r.X+10,r.Y+14,24,24),7,C("414449"));
                    Label(g,host.Substring(0,1).ToUpperInvariant(),r.X+10,r.Y+13,24,25,14,Ink,true,1);
                }
            }
            Label(g,String.IsNullOrEmpty(a.Title)?host:a.Title,r.X+43,r.Y+5,r.Width-51,22,14,Ink,true);
            Label(g,host,r.X+43,r.Y+26,r.Width-51,20,12,Mute);
            HitBox(r,()=>Go(a.Url),a.Title+"\n"+a.Url,null,()=>Add(a.Url));
        }
    }
    void PaintHome(Graphics g) {
        Landscape(g);
        Rectangle b=SearchBox;
        int y=b.Top;
        Sail(g,W/2-84,y-80,48);Label(g,"Vela",W/2-25,y-99,150,78,54,Ink,true);
        Round(g,b,18,SearchBg,search.Focused?C("A4A4A4"):C("525252"));
        Glyph(g,"search",b.Left+25,y+29,Mute,1.08f);
        HitBox(b,()=>search.Focus());
        var jump=new Rectangle(b.Right-46,y+11,36,36);
        Round(g,jump,11,jump.Contains(mouse)?Ink:Accent);Glyph(g,"next",jump.Left+18,y+29,Field);
        HitBox(jump,()=>Submit(search),"Перейти  ·  Enter");
        if(state.Bookmarks.Count>0 && !isPrivate)PaintBookmarks(g,b);
        else {
        int cx=W/2;
        Button(g,new Rectangle(cx-139,y+76,133,36),"Закладки",()=>Toggle(ScreenKind.Favorites),false,"book");
        Button(g,new Rectangle(cx+6,y+76,133,36),"История",()=>Toggle(ScreenKind.History),false,"history");
        if(isPrivate && H-y>185)Label(g,"История и вкладки не сохраняются. Загруженные файлы останутся на диске.",0,y+124,W,28,13,Ink,false,1);
        }
        var mem=new Rectangle(20,H-48,119,32); Round(g,mem,12,mem.Contains(mouse)?Hover:C("1B1B1B"));
        Glyph(g,"ram",mem.X+21,H-32,Accent,.88f);
        Label(g,Meter.Format(total),mem.X+39,H-48,78,32,14,Ink,true);
        HitBox(mem,()=>Toggle(ScreenKind.Memory),"Общая память Vela");
        Label(g,"Поиск  ·  "+state.Engine,W-220,H-48,195,32,13,Mute,false,2);
        HitBox(new Rectangle(W-220,H-48,195,32),()=>Toggle(ScreenKind.Settings),"Выбрать поисковую систему");
    }
    void PaintList(Graphics g) {
        int w=Math.Min(850,W-78),x=(W-w)/2,top=TopBar+23;
        bool mem=mode==ScreenKind.Memory, hist=mode==ScreenKind.History;
        string title=mem?"Память":hist?"История":mode==ScreenKind.Favorites?"Закладки":"Настройки";
        bool compact=w<730;
        int tools=isPrivate?242:compact?376:538;
        Label(g,title,x,top,mode>=ScreenKind.Settings?w-tools:w-240,48,w<610?24:30,Ink,true);
        IconButton(g,x+w-15,top+22,"close","Закрыть  ·  Esc",()=>Toggle(mode));
        if(mode>=ScreenKind.Settings){
            int privateWidth=compact?152:176, edge=x+w-48-privateWidth;
            Button(g,new Rectangle(edge,top+5,privateWidth,36),isPrivate?"Обычное окно":"Приватное окно",OpenOther,false,compact?null:"shield");
            if(!isPrivate) {
                int updateWidth=compact?117:145;
                edge-=updateWidth+8;
                Button(g,new Rectangle(edge,top+5,updateWidth,36),checkingUpdate?"Проверяем…":"Обновления",CheckForUpdate);
                if(compact)IconButton(g,edge-25,top+23,"history","История  ·  Ctrl+H",()=>Toggle(ScreenKind.History));
                else Button(g,new Rectangle(edge-140,top+5,132,36),"История",()=>Toggle(ScreenKind.History),false,"history");
            }
            Settings(g,x,top+57,w);return;
        }
        if(hist&&state.History.Count>0)Button(g,new Rectangle(x+w-214,top+6,163,34),"Очистить историю",ClearHistory);
        var list=hist?state.History:state.Bookmarks;
        if(mem) {
            Label(g,Meter.Format(total)+" всего",x+w-280,top+1,220,43,20,Accent,true,2);
            Label(g,"Оценка по процессам страниц. Графика и службы входят только в общий расход.",x,top+48,w,29,13,Mute);
        }
        int y=top+(mem?90:64);
        rowsCount=mem?pages.Count:list.Count;
        rowsVisible=Math.Max(1,(H-y-26)/61);
        offset=Math.Max(0,Math.Min(offset,rowsCount-rowsVisible));
        if(rowsCount==0){
            Glyph(g,hist?"history":"book",W/2,(H+top)/2-34,Accent,1.8f);
            Label(g,hist&&isPrivate?"Приватная история не сохраняется":hist?"Здесь появятся посещённые страницы":"Нажмите звезду в адресной строке, чтобы создать закладку",x,(H+top)/2-10,w,52,16,Mute,false,1);
        }
        for(int i=offset;i<Math.Min(offset+rowsVisible,rowsCount);i++,y+=61){
            Page p=mem?pages[i]:null; Item a=mem?null:list[i];
            var r=new Rectangle(x,y,w,56);
            Round(g,r,11,r.Contains(mouse)?Hover:PanelBg);
            string sub=mem?(p.Home?"Стартовая страница":p.Sleeping?"Выгружена":p==pip?"Картинка в картинке":p.Audio?"Воспроизведение":p.Protected?"Ввод или медиаплеер":p.Downloads>0?"Скачивание":p==current?"Выбрана":p.Low?(p.Keep?"Закреплена · экономия памяти":"В фоне · экономия памяти"):p.Keep?"Всегда в памяти":"В фоне"):a.Url;
            if(mem && p.SiteIcon!=null)g.DrawImage(p.SiteIcon,x+17,y+20,16,16);
            else Glyph(g,mem?(p.Sleeping?"sleep":"globe"):hist?"history":"book",x+25,y+28,Accent,.95f);
            Label(g,mem?p.Title:a.Title,x+49,y+4,w-272,24,15,Ink,true);
            Label(g,sub,x+49,y+27,w-272,22,12,Mute);
            if(mem) {
                HitBox(r,()=>SelectTab(p),p.Title);
                Label(g,p.Home||p.Sleeping?"—":p.Caption,x+w-227,y,96,56,15,Accent,true,2);
                IconButton(g,x+w-96,y+28,"pin",p.Keep?"Разрешить выгрузку":"Не выгружать",()=>{p.Keep=!p.Keep;Trim();},p.Keep,!p.Home);
                IconButton(g,x+w-60,y+28,"sleep","Выгрузить из памяти",()=>_=TrySleep(p,true),false,Candidate(p));
                IconButton(g,x+w-24,y+28,"close","Закрыть вкладку",()=>ClosePage(p));
            } else {
                HitBox(r,()=>{if(current.Home) Go(a.Url);else Add(a.Url);},a.Url,null,()=>Add(a.Url));
                Label(g,a.Time.ToString(hist?"dd.MM.yyyy   HH:mm":"dd.MM.yyyy"),x+w-207,y,147,56,13,Mute,false,2);
                IconButton(g,x+w-24,y+28,"close","Убрать из списка",()=>{list.Remove(a);Save();});
            }
        }
        if(rowsCount>rowsVisible){
            int span=rowsVisible*61-4,h=Math.Max(14,span*rowsVisible/rowsCount);
            Round(g,new Rectangle(x+w+12,top+(mem?90:64)+(span-h)*offset/(rowsCount-rowsVisible),4,h),2,Mute);
        }
    }
}
}
