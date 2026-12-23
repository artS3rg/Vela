using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace Vela {
partial class Shell {
    sealed class ExtensionRow {
        public string Id,Name;
        public bool Enabled;
    }
    readonly List<ExtensionRow> extensions=new List<ExtensionRow>();
    bool extensionsBusy;
    string extensionError="";

    // WebView2 also enumerates the runtime's clipboard and PDF components.
    static bool BuiltIn(string id) =>
        id==ProxyExtension || id=="dgiklkfkllikcanfonkcabmbdfmgleag" || id=="mhjfbmdgcfjbbpaeojofohoefgiehjai";

    void ReadExtensions() { _=ManageExtensions(); }

    // Do not retain native extension objects after the last tab has gone to sleep.
    // The WebView2 profile is the source of truth, including after a restart.
    async Task ManageExtensions(string folder=null, ExtensionRow item=null, bool remove=false,string storeId=null) {
        if(ending || extensionsBusy || isPrivate || (item!=null && BuiltIn(item.Id)))return;
        extensionsBusy=true;
        extensionError="";
        Invalidate();
        try {
            string selected=null;
            await WithProfile(async profile=>{
                if(profile.IsInPrivateModeEnabled || ending)return;
                if(folder!=null) {
                    if(storeId==ProxyExtension)throw new InvalidDataException();
                    var added=await profile.AddBrowserExtensionAsync(folder);
                    selected=added.Id;
                    if(storeId!=null && selected!=storeId) {
                        await added.RemoveAsync();
                        throw new InvalidDataException();
                    }
                } else if(item!=null) {
                    var list=await profile.GetBrowserExtensionsAsync();
                    var native=list.FirstOrDefault(e=>e.Id==item.Id);
                    if(native!=null && !ending) {
                        if(remove)await native.RemoveAsync();
                        else await native.EnableAsync(!item.Enabled);
                    }
                }
                var installed=await profile.GetBrowserExtensionsAsync();
                var rows=installed.Where(e=>!BuiltIn(e.Id)).Select(e=>new ExtensionRow {
                    Id=e.Id,Name=Nav.Label(e.Name),Enabled=e.IsEnabled
                }).OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
                extensions.Clear();
                extensions.AddRange(rows);
                if(selected!=null)offset=Math.Max(0,extensions.FindIndex(e=>e.Id==selected));
            });
            if(!ending && (folder!=null || item!=null))Info((folder!=null?"Расширение добавлено":remove?"Расширение удалено":"Состояние изменено")+" · обновите страницы");
        } catch(Exception ex) {
            System.Diagnostics.Debug.WriteLine(ex);
            extensionError=folder!=null?"Не удалось установить. Проверьте файлы и версию манифеста.":
                "Не удалось обновить расширения. Проверьте WebView2.";
#if CHECKS
            File.AppendAllText(report,"Extension error "+ex.GetType().Name+" "+ex.HResult.ToString("X")+"\n");
#endif
        } finally {
            extensionsBusy=false;
            if(!ending)Invalidate();
        }
    }

    static string DescribeExtension(string file) {
        if(!Path.GetFileName(file).Equals("manifest.json",StringComparison.OrdinalIgnoreCase) ||
            new Uri(Path.GetFullPath(file)).IsUnc || !File.Exists(file) || new FileInfo(file).Length>2097152)
            throw new InvalidDataException();
        var data=new JavaScriptSerializer().DeserializeObject(File.ReadAllText(file,Encoding.UTF8)) as Dictionary<string,object>;
        if(data==null || !data.TryGetValue("name",out var name) || !(name is string) ||
            !data.TryGetValue("version",out var version) || !(version is string) || !data.ContainsKey("manifest_version"))
            throw new InvalidDataException();
        var preview=new StringBuilder();
        if(data.TryGetValue("key",out var key) && key is string publicKey &&
            Convert.ToBase64String(Convert.FromBase64String(publicKey))==ProxyKey)throw new InvalidDataException();
        string display=(string)name;
        if(display.StartsWith("__MSG_") && display.EndsWith("__") && display.Length>8 &&
            data.TryGetValue("default_locale",out var code) && code is string &&
            System.Text.RegularExpressions.Regex.IsMatch((string)code,@"\A[a-zA-Z0-9_-]{1,24}\z")) {
            try {
                string localized=Path.Combine(Path.GetDirectoryName(file),"_locales",(string)code,"messages.json");
                if(new FileInfo(localized).Length<2097152) {
                    var all=new JavaScriptSerializer().DeserializeObject(File.ReadAllText(localized)) as Dictionary<string,object>;
                    var entry=all.First(k=>k.Key.Equals(display.Substring(6,display.Length-8),StringComparison.OrdinalIgnoreCase)).Value as Dictionary<string,object>;
                    if(entry["message"] is string translated)display=translated;
                }
            } catch { /* Show the manifest name if there is no local translation. */ }
        }
        preview.AppendLine(Nav.Label(display)+"   ·   "+Nav.Label((string)version));
        preview.AppendLine(Path.GetDirectoryName(file)).AppendLine();
        void Summary(Dictionary<string,object> entry,string key,string title) {
            if(!entry.TryGetValue(key,out var value) || !(value is object[] values))return;
            foreach(string text in values.OfType<string>())preview.AppendLine(title+"   "+Nav.Label(text));
        }
        Summary(data,"permissions","Право");
        Summary(data,"host_permissions","Сайт");
        Summary(data,"optional_permissions","По запросу");
        Summary(data,"optional_host_permissions","По запросу");
        if(data.TryGetValue("content_scripts",out var scripts) && scripts is object[] entries)
            foreach(var script in entries.OfType<Dictionary<string,object>>())Summary(script,"matches","Сценарий");
        return preview.ToString();
    }

    bool ConfirmExtension(string text,bool store=false) {
        using(var dialog=new Form { Text="Добавить расширение в Vela?",StartPosition=FormStartPosition.CenterParent,
            ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog,
            BackColor=Bg,ForeColor=Ink,AutoScaleMode=AutoScaleMode.None,ClientSize=new Size(D(562),D(406)) }) {
            dialog.Controls.Add(new Label { Bounds=new Rectangle(D(20),D(12),D(522),D(74)),Font=Face(D(15),true),
                Text="Устанавливайте только проверенные расширения. Они могут читать и менять данные сайтов. После подтверждения расширение сразу начнёт работать." });
            dialog.Controls.Add(new TextBox { Bounds=new Rectangle(D(20),D(92),D(522),D(190)),Multiline=true,ReadOnly=true,
                ScrollBars=ScrollBars.Vertical,BackColor=PanelBg,ForeColor=Ink,Font=Face(D(14),false),Text=text,BorderStyle=BorderStyle.FixedSingle });
            dialog.Controls.Add(new Label { Bounds=new Rectangle(D(20),D(294),D(522),D(48)),Font=Face(D(13),false),ForeColor=Mute,
                Text=store?"Проверены подписи пакета и ID из магазина. Расширение с тем же ID будет заменено.":"Сводка по manifest.json. Файлы останутся в выбранной папке. Установка с тем же ID заменит предыдущее расширение." });
            var add=new Button { Text="Добавить",DialogResult=DialogResult.OK,Bounds=new Rectangle(D(402),D(350),D(140),D(36)),
                FlatStyle=FlatStyle.Flat,BackColor=Accent,ForeColor=Bg,Font=Face(D(14),true) };
            var cancel=new Button { Text="Отмена",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(D(250),D(350),D(140),D(36)),
                FlatStyle=FlatStyle.Flat,BackColor=PanelBg,ForeColor=Ink,Font=Face(D(14),true) };
            dialog.Controls.Add(cancel); dialog.Controls.Add(add);
            dialog.CancelButton=cancel; dialog.ActiveControl=cancel;
            return dialog.ShowDialog(this)==DialogResult.OK;
        }
    }

    void PickExtension() {
        if(extensionsBusy || isPrivate)return;
        try {
            using(var picker=new OpenFileDialog {
                Title="Выберите manifest.json в папке распакованного расширения",Filter="Манифест расширения|manifest.json",
                FileName="manifest.json",CheckFileExists=true,RestoreDirectory=true,Multiselect=false }) {
                if(picker.ShowDialog(this)!=DialogResult.OK)return;
                string file=picker.FileName;
                if(ConfirmExtension(DescribeExtension(file))) _=ManageExtensions(Path.GetDirectoryName(file));
            }
        } catch(Exception) {
            extensionError="Выберите корректный manifest.json в локальной папке расширения.";
            Invalidate();
        }
    }
    void RemoveExtension(ExtensionRow row) {
        if(extensionsBusy || isPrivate)return;
        if(MessageBox.Show(this,"Удалить расширение «"+row.Name+"» из Vela?\nФайлы в исходной папке сохранятся.",
            "Расширения",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
            _=ManageExtensions(item:row,remove:true);
    }

    void PaintExtensions(Graphics g,int x,int y,int w) {
        rowsCount=0;rowsVisible=1;
        if(isPrivate) {
            Label(g,"Расширения обычного профиля недоступны в приватном окне.",x,y,w,34,15,Ink,true);
            return;
        }
        if(extensionsBusy) {
            Label(g,"Обновляем список расширений…",x,y,w,34,15,Mute);
            return;
        }
        Button(g,new Rectangle(x,y,190,37),"Добавить из папки",PickExtension,true);
        Button(g,new Rectangle(x+202,y,181,37),"Магазин Chrome",()=>Add("https://chromewebstore.google.com/category/extensions"),false,"globe");
        if(w>=755)Label(g,"На странице расширения нажмите «Установить».",x+398,y,w-398,37,13,Ink);
        y+=43;
        if(extensionError!="") {
            Label(g,extensionError,x,y,w-130,32,13,C("FFB495"));
            Button(g,new Rectangle(x+w-120,y,120,31),"Обновить",ReadExtensions);
            y+=38;
        } else {
            Label(g,"Оставьте папку на месте. После изменений обновите страницы клавишей F5.",x,y,w,24,13,Mute);
            y+=35;
        }
        if(extensions.Count==0) {
            Round(g,new Rectangle(x,y,w,75),12,PanelBg);
            Label(g,"Нет установленных расширений",x+16,y+5,w-32,32,16,Ink,true);
            Label(g,"Откройте магазин или выберите manifest.json. Совместимость зависит от WebView2.",x+16,y+35,w-32,29,13,Mute);
            return;
        }
        rowsCount=extensions.Count;
        rowsVisible=Math.Max(1,(H-y-12)/67);
        offset=Math.Max(0,Math.Min(offset,rowsCount-rowsVisible));
        int top=y;
        for(int i=offset;i<Math.Min(rowsCount,offset+rowsVisible);i++,y+=67) {
            var row=extensions[i];
            Round(g,new Rectangle(x,y,w,61),11,PanelBg);
            Label(g,row.Name,x+16,y+3,w-270,29,15,Ink,true);
            Label(g,row.Enabled?"Включено":"Выключено",x+16,y+30,91,23,12,row.Enabled?Accent:Mute,true);
            Label(g,row.Id,x+110,y+30,w-359,23,12,Mute);
            Button(g,new Rectangle(x+w-240,y+12,117,37),row.Enabled?"Отключить":"Включить",()=>_=ManageExtensions(item:row));
            Button(g,new Rectangle(x+w-113,y+12,100,37),"Удалить",()=>RemoveExtension(row));
        }
        if(rowsCount>rowsVisible) {
            int span=rowsVisible*67-6,h=Math.Max(14,span*rowsVisible/rowsCount);
            Round(g,new Rectangle(x+w+12,top+(span-h)*offset/(rowsCount-rowsVisible),4,h),2,Mute);
        }
    }
}
}
