using System;
using System.Threading;

class TrafficRule
{
    public string Id = Guid.NewGuid().ToString("N"), Name = "Flow rule";
    public bool Enabled;
    public bool FollowScenario;
    public FlowKey Flow;
    public NetworkConfig Effects = new();
}
class RuleCounters
{
    public RuleCounterSnapshot Snapshot()=>new(Id,Name,Interlocked.Read(ref Matched),Interlocked.Read(ref Reinjected),Interlocked.Read(ref IntentionalDrop),Interlocked.Read(ref Overflow),Interlocked.Read(ref Expired),Interlocked.Read(ref Stopped),Interlocked.Read(ref SendFailures));
    public string Id, Name;
    public long Matched, Reinjected, IntentionalDrop, Overflow, Expired, Stopped, SendFailures;
    public string Summary => $"{Name}: matched {Interlocked.Read(ref Matched)}, sent {Interlocked.Read(ref Reinjected)}, intentional {Interlocked.Read(ref IntentionalDrop)}, overflow {Interlocked.Read(ref Overflow)}, expired {Interlocked.Read(ref Expired)}, stopped {Interlocked.Read(ref Stopped)}, send errors {Interlocked.Read(ref SendFailures)}";
}
record RuleCounterSnapshot(string Id,string Name,long Matched,long Reinjected,long IntentionalDrop,long Overflow,long Expired,long Stopped,long SendFailures);
