#if CHECKS
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace Vela {
partial class Shell {
    async Task CheckSession(string step,string root) {
        string TabList()=>String.Join(",",pages.Select(t=>t.Home?"home":new Uri(t.Url).AbsolutePath.Substring(1)));
        async Task<Page> Visit(int id) {
            var t=Add(root+"/"+id);
            await WaitFor(()=>t.View!=null && t.Title=="Страница "+id && !t.Loading && t.SiteIcon!=null);
            return t;
        }
        if(step=="save") {
            Check(current.Home && pages.Count==1,"clean start");
            state.Limit=0;state.Minutes=0;
            var firstHome=current;
            var first=await Visit(1);first.Keep=true;
            ClosePage(firstHome);
            await Visit(2);
            var active=await Visit(3);
            await Visit(4);await Visit(5);
            await Visit(2);
            var removed=await Visit(6);ClosePage(removed);
            SelectTab(active);
            Check(TabList()=="1,2,3,4,5,2" && pages.IndexOf(current)==2,"six tabs, duplicate and active in middle");
            Check(pages.All(p=>p.View!=null && p.SiteIcon!=null),"six loaded icons before exit");
            Check(pages[0].Keep,"background tab pinned");
        } else if(step=="resume") {
            Check(TabList()=="1,2,3,4,5,2" && pages.IndexOf(current)==2,"order and selected tab restored");
            Check(pages[0].Keep && pages[0].Sleeping,"pinned tab stays asleep");
            Check(pages.Where(t=>t!=current).All(t=>t.SiteIcon!=null && t.Title.StartsWith("Страница ")),"offline icons and titles restored");
            await WaitFor(()=>current.View!=null && !current.Opening && !current.Loading && current.SiteIcon!=null && current.Web.Source==root+"/3" && current.Web.DocumentTitle=="Страница 3");
            await Task.Delay(3500);
            Check(pages.Count(t=>t.View!=null)==1 && pages.Count(t=>t.Sleeping)==5,"one webview, five sleeping after timer tick");
            Toggle(ScreenKind.Memory);await Task.Delay(350);Snapshot("resumed");Toggle(ScreenKind.Memory);
            File.WriteAllText(Path.Combine(Start.Folder,"before-click"),"1");
            Command(Keys.Control|Keys.D1);
            await WaitFor(()=>current==pages[0] && current.View!=null && !current.Opening && !current.Loading && current.Web.Source==root+"/1" && current.Web.DocumentTitle=="Страница 1" && current.SiteIcon!=null);
            Check(pages.Count(t=>t.View!=null)==2,"selecting a sleeping tab creates just one additional webview");
            ClosePage(pages[3]);Add();
            Check(TabList()=="1,2,3,5,2,home","removed a background tab and selected a blank one");
        } else if(step=="blank") {
            await Task.Delay(750);
            Check(current.Home && pages.IndexOf(current)==5 && TabList()=="1,2,3,5,2,home","blank tab active and closed page absent");
            Check(environment==null && pages.All(t=>t.View==null),"zero webviews on blank startup");
            Snapshot("blank");
            foreach(var t in pages.Where(t=>t!=current).ToArray())ClosePage(t);
            Check(pages.Count==1 && environment==null,"close sleeping tabs without navigation");
            ClosePage(current);
            Check(ending,"last tab closes window");
        } else if(step=="empty") {
            Check(pages.Count==1 && current.Home && environment==null,"no resurrection of explicitly closed tabs");
        } else if(step=="invalid") {
            Check(pages.Count==2 && current.Home && pages[0].Sleeping && !pages[0].Home && environment==null,"unsafe active URL skipped without opening another tab");
        } else if(step=="damaged") {
            Check(pages.Count==1 && current.Home && environment==null,"corrupted session fallback");
        } else throw new Exception("Unrecognized session check");
        if(!ending)PressWindowButton(2);
        Check(ending,"normal close");
        File.AppendAllText(report,"DONE\n");
    }
}
}
#endif
