using System;
using System.IO;

// The Windows package is per user. Reusing the same version requires unregistering
// it first. Keep the original location in memory until the new binding is verified.
internal abstract class Registration {
    internal const int Ok=0, OtherFolder=2, Declined=3, Missing=4, Failed=5,
        CleanupFailed=6, Busy=7, Restored=8, RecoveryNeeded=9, Moved=10;

    internal static bool Same(string a,string b) =>
        String.Equals(a?.TrimEnd('\\'),b?.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);

    protected abstract string Current(); // null means absent. Unreadable state must throw.
    protected abstract void Add(string path);
    protected abstract void RemoveAt(string path);
    protected abstract void Mark();

    internal int Transfer(string previous,string destination) {
        if(!Same(Current(),previous))return Failed;
        if(Same(previous,destination)) {
            Mark();
            return Ok;
        }
        try {
            if(previous!=null)RemoveAt(previous);
            if(Current()!=null)throw new IOException();
            Add(destination);
            if(!Same(Current(),destination))throw new IOException();
            Mark();
            return previous==null?Ok:Moved;
        } catch {
            // A deployment may have committed even if the API returned an error.
            // Never undo a concurrent registration for a third directory.
            try {
                var location=Current();
                if(Same(location,destination)) {
                    RemoveAt(destination);
                    location=Current();
                }
                if(previous==null)return location==null?Failed:RecoveryNeeded;
                if(location==null)Add(previous);
                if(Same(Current(),previous))return Restored;
            } catch { }
            return RecoveryNeeded;
        }
    }
}
