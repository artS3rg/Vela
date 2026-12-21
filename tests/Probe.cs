using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Globalization;
class Probe {
 [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
 struct Entry {
    public uint size,cnt,pid;
    public IntPtr heap;
    public uint mod,threads,parent;
    public int priority;
    public uint flags;
    [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string name;
 }
 [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags,uint pid);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snap,ref Entry entry);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool Process32NextW(IntPtr snap,ref Entry entry);
 [StructLayout(LayoutKind.Sequential)] struct Counters {
    public uint Size,Faults;
    public ulong PeakWS,WS,PeakPP,PP,PeakNP,NP,Page,PeakPage,Commit,PrivateWS,Shared;
 }
 [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,uint id);
 [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
 [DllImport("psapi.dll")] static extern bool GetProcessMemoryInfo(IntPtr h,ref Counters c,int size);
 [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h,out long born,out long exit,out long kernel,out long user);
 // Retain CPU time for processes that terminate between samples.
 class Record {public IntPtr handle; public long born, ticks; }
 static void Monitor(uint root,string name,int seconds) {
    var history=new List<Record>();
    var live=new Dictionary<uint,Record>();
    var timer=Stopwatch.StartNew();
    int cpus=Environment.ProcessorCount;
    for(int i=0;i<=seconds*4;i++) {
        int wait=(int)(250L*i-timer.ElapsedMilliseconds);
        if(wait>0)Thread.Sleep(wait);
        var procs=Tree(root);
        if(!procs.Any(x=>x.pid==root&&x.name.Equals(name,StringComparison.OrdinalIgnoreCase))) break;
        var ids=new HashSet<uint>(procs.Select(x=>x.pid));
        long start,exit,k,u;
        foreach(var pid in live.Keys.Where(pid=>!ids.Contains(pid)).ToArray()) {
            var old=live[pid];
            if(GetProcessTimes(old.handle,out start,out exit,out k,out u))old.ticks=k+u;
            CloseHandle(old.handle);
            live.Remove(pid);
        }
        ulong bytes=0;
        int missed=0;
        foreach(var proc in procs) {
           Record r;
           if(!live.TryGetValue(proc.pid,out r)) {
              var h=OpenProcess(0x1000,false,proc.pid);
              if(h==IntPtr.Zero) {missed++;continue;}
              r=new Record{handle=h};
              history.Add(r);
              live.Add(proc.pid,r);
           }
           if(GetProcessTimes(r.handle,out start,out exit,out k,out u)){
             r.born=start;r.ticks=k+u;
           }else {missed++;continue;}
           var c=new Counters{Size=(uint)Marshal.SizeOf(typeof(Counters))};
           if(GetProcessMemoryInfo(r.handle,ref c,(int)c.Size)&&c.PrivateWS<=c.WS)bytes+=c.PrivateWS;else missed++;
        }
        Console.WriteLine("{0:F4},{1:F6},{2:F3},{3},{4},{5}",timer.Elapsed.TotalSeconds,history.Sum(a=>a.ticks)/10000000d,bytes/1048576d,ids.Count,missed,cpus);
    }
    foreach(var r in live.Values)CloseHandle(r.handle);
 }
 static List<Entry> Tree(uint root) {
    var all=new List<Entry>();
    var snap=CreateToolhelp32Snapshot(2,0);
    try {
        var e=new Entry{size=(uint)Marshal.SizeOf(typeof(Entry))};
        if(Process32FirstW(snap,ref e)) do {all.Add(e);} while(Process32NextW(snap,ref e));
    }finally{ CloseHandle(snap); }
    HashSet<uint> ids=new HashSet<uint>{root};
    bool added;
    do{
        added=false;
        foreach(var x in all)if(ids.Contains(x.parent)&&ids.Add(x.pid))added=true;
    }while(added);
    return all.Where(x=>ids.Contains(x.pid)).ToList();
 }
 static void Main(string[] args) {
    Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
    var id=uint.Parse(args[0]);
    string name=args[1];
    if(args.Length==4 && args[2]=="watch"){ Monitor(id,name,int.Parse(args[3]));return; }
    var group=Tree(id);
    if(!group.Any(x=>x.pid==id&&x.name.Equals(name,StringComparison.OrdinalIgnoreCase))) {Console.WriteLine("absent");return;}
    if(args.Length>2 && args[2]=="close"){
        using(var p=Process.GetProcessById((int)id)){
            Console.WriteLine(p.CloseMainWindow()?"closing":"no main window");
        }
        return;
    }
    int skipped=0;ulong total=0,commit=0;
    foreach(var proc in group){
        IntPtr h=OpenProcess(0x1000,false,proc.pid);
        try {
            var c=new Counters{Size=(uint)Marshal.SizeOf(typeof(Counters))};
            if(h==IntPtr.Zero||!GetProcessMemoryInfo(h,ref c,(int)c.Size)||c.PrivateWS>c.WS){skipped++;continue;}
            total+=c.PrivateWS;commit+=c.Commit;
        }finally{if(h!=IntPtr.Zero)CloseHandle(h);}
    }
    Console.WriteLine("{0:F2},{1:F2},{2},{3},{4}",total/1048576d,commit/1048576d,group.Count,skipped,string.Join(" ",group.Select(a=>a.pid)));
 }
}
