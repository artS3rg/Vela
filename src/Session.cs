using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace Vela {
public sealed class SavedTab {
    public string Url {get;set;}
    public string Title {get;set;}
    public bool Keep {get;set;}
    public string Icon {get;set;}
}
public sealed class SavedSession {
    public int Version {get;set;}=1;
    public int Active {get;set;}
    public List<SavedTab> Tabs {get;set;}=new List<SavedTab>();
}
partial class Shell {
    static string SessionPath=>Path.Combine(Start.Folder,"session.json");
    const int SessionLimit=16*1024*1024;
    static JavaScriptSerializer SessionJson()=>new JavaScriptSerializer{MaxJsonLength=SessionLimit,RecursionLimit=10};
    // Store bounded raw ARGB pixels at their original DPI. Do not resample on every restart.
    const int MaxIconSide=64;
    static string PackIcon(Bitmap source) {
        if(source==null || source.Width!=source.Height || source.Width>MaxIconSide)return null;
        try {
            int side=source.Width;
            var bits=source.LockBits(new Rectangle(0,0,side,side),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try {
                var bytes=new byte[side*side*4];
                for(int y=0;y<side;y++)Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),bytes,y*side*4,side*4);
                return Convert.ToBase64String(bytes);
            } finally {source.UnlockBits(bits);}
        } catch {return null;}
    }
    Bitmap UnpackIcon(string data) {
        if(String.IsNullOrEmpty(data)||data.Length>((MaxIconSide*MaxIconSide*4+2)/3)*4)return null;
        Bitmap small=null;
        try {
            var bytes=Convert.FromBase64String(data);
            int side=(int)Math.Sqrt(bytes.Length/4d);
            if(side<1 || side>MaxIconSide || bytes.Length!=side*side*4)return null;
            small=new Bitmap(side,side,PixelFormat.Format32bppArgb);
            var bits=small.LockBits(new Rectangle(0,0,side,side),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            try {
                for(int y=0;y<side;y++)Marshal.Copy(bytes,y*side*4,IntPtr.Add(bits.Scan0,y*bits.Stride),side*4);
            } finally {small.UnlockBits(bits);}
            return small;
        } catch {small?.Dispose();return null;}
    }
    bool SaveSession() {
        if(isPrivate || !started || current==null)return true;
        try {
            var snapshot=new SavedSession();
            var active=current;
            while(active.Auxiliary && active.Opener!=null)active=active.Opener;
            foreach(var tab in pages) {
                if(tab.Auxiliary)continue;
                if(!tab.Home&&!Nav.Valid(tab.Url))continue;
                if(tab==active)snapshot.Active=snapshot.Tabs.Count;
                snapshot.Tabs.Add(new SavedTab{Url=tab.Url,Title=Nav.Label(tab.Title),Keep=tab.Keep,
                    Icon=tab.Home?null:PackIcon(tab.SiteIcon)});
            }
            string text=SessionJson().Serialize(snapshot);
            if(Encoding.UTF8.GetByteCount(text)>SessionLimit)return false;
            string file=SessionPath, temp=file+".tmp";
            using(var output=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None)) {
                var data=Encoding.UTF8.GetBytes(text);
                output.Write(data,0,data.Length);output.Flush(true);
            }
            if(File.Exists(file))File.Replace(temp,file,null);
            else File.Move(temp,file);
            return true;
        } catch(Exception e) {System.Diagnostics.Debug.WriteLine(e);return false;}
    }
    Page ReadSession() {
        if(isPrivate)return null;
        var file=new FileInfo(SessionPath);
        var tabs=new List<Page>();
        Page selected=null;
        try {
            if(!file.Exists || file.Length==0 || file.Length>SessionLimit)return null;
            var saved=SessionJson().Deserialize<SavedSession>(File.ReadAllText(file.FullName,Encoding.UTF8));
            if(saved?.Version!=1 || saved.Tabs==null)return null;
            for(int i=0;i<saved.Tabs.Count;i++) {
                var entry=saved.Tabs[i];
                if(entry==null || (entry.Url!=""&&!Nav.Valid(entry.Url)))continue;
                var tab=new Page();
                if(entry.Url!="") {
                    var uri=new Uri(entry.Url);
                    tab.Url=uri.AbsoluteUri;
                    tab.Keep=entry.Keep;
                    var title=Nav.Label(entry.Title);
                    tab.Title=title.Length>0?title:uri.Host;
                    tab.SiteIcon=UnpackIcon(entry.Icon);
                    if(tab.SiteIcon!=null)tab.IconHost=uri.IdnHost;
                }
                if(saved.Active==i)selected=tab;
                tabs.Add(tab);
            }
        } catch(Exception e) {
            System.Diagnostics.Debug.WriteLine(e);
            foreach(var tab in tabs)tab.ClearIcon();
            return null;
        }
        if(tabs.Count==0)return null;
        pages.AddRange(tabs);
        // Never silently navigate a different entry if the active item was invalid.
        return selected??Add("",false);
    }
}
}
