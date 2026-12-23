using System;
using System.IO;

// Tests the production state transitions without touching a Windows package or certificate.
internal sealed class RegistrationChecks : Registration {
    const string Old=@"C:\Прежняя Vela", Next=@"C:\Programs\Vela", Other=@"C:\Other";
    string current=Old;
    int adds,removals;
    bool marked;
    string fail;

    protected override string Current()=>current;
    protected override void Mark() {
        if(fail=="marker")throw new IOException();
        marked=true;
    }
    protected override void Add(string path) {
        adds++;
        if(current!=null)throw new InvalidOperationException();
        if(fail=="recovery" || (path==Next && fail=="add"))throw new IOException();
        if(path==Next && fail=="race") {current=Other;throw new IOException();}
        if(path==Next && fail=="not applied")return;
        current=path;
        if(path==Next && fail=="late add")throw new IOException();
    }
    protected override void RemoveAt(string path) {
        if(current!=path)throw new InvalidOperationException();
        removals++;
        if(fail=="remove")throw new IOException();
        current=null;
        if(fail=="late remove")throw new IOException();
    }
    static void Check(bool state,string text) {
        if(!state)throw new Exception(text);
        Console.WriteLine("PASS "+text);
    }
    static void Main() {
        var fresh=new RegistrationChecks{current=null};
        Check(fresh.Transfer(null,Next)==Ok && fresh.current==Next && fresh.marked && fresh.removals==0,"new registration");
        var already=new RegistrationChecks{current=Next};
        Check(already.Transfer(Next,Next.ToUpperInvariant()+@"\")==Ok && already.adds==0 && already.removals==0 && already.marked,"same directory repair");
        var move=new RegistrationChecks();
        Check(move.Transfer(Old,Next)==Moved && move.marked && move.current==Next && move.removals==1 && move.adds==1,"move to new folder");
        foreach(string error in new[]{"remove","late remove","add","late add","not applied","marker"}) {
            var rollback=new RegistrationChecks{fail=error};
            Check(rollback.Transfer(Old,Next)==Restored && rollback.current==Old && !rollback.marked,"original preserved on "+error);
        }
        var failed=new RegistrationChecks{fail="recovery"};
        Check(failed.Transfer(Old,Next)==RecoveryNeeded && failed.current==null && !failed.marked,"report rollback failure");
        var changed=new RegistrationChecks{current=Other};
        Check(changed.Transfer(Old,Next)==Failed && changed.current==Other && changed.removals==0,"location changed while waiting for consent");
        var race=new RegistrationChecks{fail="race"};
        Check(race.Transfer(Old,Next)==RecoveryNeeded && race.current==Other && race.removals==1,"never unregister a concurrent folder");
        var partial=new RegistrationChecks{current=null,fail="marker"};
        Check(partial.Transfer(null,Next)==Failed && partial.current==null && !partial.marked,"no unowned registration after marker failure");
    }
}
