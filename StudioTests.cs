using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

static class StudioTests
{
    internal sealed class MemoryTransport : IPacketTransport
    {
        BlockingCollection<(byte[] data,Addr address)> input;
        public bool FailSend, ShortSend;
        public int CloseCount, Received, Sent, OpenCount, FailOpenNumber;
        public byte[] FirstPacket;
        public int ReceiveError=>995;
        public int Open(string filter)
        {
            if (++OpenCount == FailOpenNumber) return 87;
            input = new(256);
            if (FirstPacket != null) Inject(FirstPacket);
            return 0;
        }
        public void Inject(byte[] data,bool outbound=true)=>input.Add((data,new Addr{Flags=outbound?0x20000u:0}));
        public bool Receive(byte[] buffer,out uint length,ref Addr address){try{var item=input.Take();item.data.CopyTo(buffer,0);length=(uint)item.data.Length;address=item.address;Interlocked.Increment(ref Received);return true;}catch(InvalidOperationException){length=0;return false;}}
        public (bool ok,uint sent,int error) Send(byte[] buffer,int length,Addr address){Interlocked.Increment(ref Sent);return FailSend?(false,0,1234):(true,(uint)(ShortSend?length-1:length),0);}
        public bool Shutdown(){input.CompleteAdding();return true;}
        public void Close(){Interlocked.Increment(ref CloseCount);input.Dispose();}
    }
    internal static byte[] Udp(byte[] payload,int source=24001,int destination=24002,bool ipv6=false)
    {
        int ip=ipv6?40:20;byte[] p=new byte[ip+8+payload.Length];p[0]=ipv6?(byte)0x60:(byte)0x45;
        if(ipv6){BinaryPrimitives.WriteUInt16BigEndian(p.AsSpan(4),(ushort)(8+payload.Length));p[6]=17;p[7]=64;p[23]=p[39]=1;}
        else{BinaryPrimitives.WriteUInt16BigEndian(p.AsSpan(2),(ushort)p.Length);p[8]=64;p[9]=17;p[12]=p[16]=127;p[15]=p[19]=1;}
        BinaryPrimitives.WriteUInt16BigEndian(p.AsSpan(ip),(ushort)source);BinaryPrimitives.WriteUInt16BigEndian(p.AsSpan(ip+2),(ushort)destination);BinaryPrimitives.WriteUInt16BigEndian(p.AsSpan(ip+4),(ushort)(8+payload.Length));payload.CopyTo(p,ip+8);
        PacketCodec.TryParse(p,out var header);PacketCodec.Recalculate(p,header);return p;
    }
    static async Task Wait(Func<bool> condition,string label,int timeout=4000)
    {
        var start=Environment.TickCount64;while(!condition()){if(Environment.TickCount64-start>timeout)throw new Exception("Timeout: "+label);await Task.Delay(5);}
    }
    public static async Task<int> Run()
    {
        int count=0;void Check(bool ok,string name){if(!ok)throw new Exception("FAIL: "+name);count++;Console.WriteLine("PASS "+name);}
        byte[] original=Udp(new byte[]{0,255,17,0,65});Check(PacketCodec.TryParse(original,out var header)&&header.Protocol==17&&header.PayloadOffset==28,"IPv4 UDP metadata and binary payload parsed");
        var flow = new FlowView(header.Flow(true), 123, "test", "Observed", "", 0, 0, 0, 0, 0, 0, false);
        var originalRow = new ConnectionDisplay(flow, true, null);
        var updatedFlow = flow with { Packets = 3, UploadBytes = 120, UploadBps = 120, Measured = true, RatesAvailable = true };
        var updatedRow = new ConnectionDisplay(updatedFlow, true, null);
        var changedColumns = new System.Collections.Generic.HashSet<string>();
        originalRow.PropertyChanged += (_, args) => changedColumns.Add(args.PropertyName);
        Check(Win.SameConnectionRows(new[] { originalRow }, new[] { updatedRow }) &&
            originalRow.UpdateCounters(updatedFlow) && originalRow.PacketCount == 3 && changedColumns.Contains(nameof(ConnectionDisplay.Upload)),
            "counter changes can update the existing connection row");
        Check(!originalRow.UpdateCounters(updatedFlow with { ObservedSeconds = 1 }) &&
            !originalRow.SameEndpoint(new ConnectionDisplay(updatedFlow with { Pid = 124 }, true, null)),
            "elapsed time does not churn row bindings and owner changes replace rows");
        var edited=PacketCodec.EditUdp(original,25001,25002,32,new byte[]{1,0,254,13,10});Check(PacketCodec.TryParse(edited,out var ep)&&ep.SourcePort==25001&&ep.DestinationPort==25002&&ep.HopLimit==32,"UDP field edits validated");
        byte[] question = Convert.FromHexString("000101000001000000000000036C616204746573740000010001");
        Check(DnsQuestion.ReadHost(question) == "lab.test" && DnsQuestion.ReadHost(question.AsSpan(0, question.Length - 1)) == null,
            "DNS question label and truncation");
        question[2] |= 0x80;
        Check(DnsQuestion.ReadHost(question) == null, "DNS response is not shown as a question");
        CheckPacketInspection(Check);
        Check(PacketCodec.Checksum(edited.AsSpan(0,20))==0,"IPv4 header checksum valid");
        var copy=(byte[])edited.Clone();var address=new Addr();Check(N.WinDivertHelperCalcChecksums(copy,(uint)copy.Length,ref address,0)&&copy.SequenceEqual(edited),"managed UDP checksum agrees with upstream WinDivert helper (no driver)");
        var ip6=Udp(new byte[]{255,0,1},ipv6:true);copy=(byte[])ip6.Clone();Check(N.WinDivertHelperCalcChecksums(copy,(uint)copy.Length,ref address,0)&&copy.SequenceEqual(ip6),"IPv6 odd binary payload pseudoheader checksum");
        byte[] tcp=new byte[43];original.AsSpan(0,20).CopyTo(tcp);BinaryPrimitives.WriteUInt16BigEndian(tcp.AsSpan(2),43);tcp[9]=6;BinaryPrimitives.WriteUInt16BigEndian(tcp.AsSpan(20),24001);BinaryPrimitives.WriteUInt16BigEndian(tcp.AsSpan(22),24002);BinaryPrimitives.WriteUInt32BigEndian(tcp.AsSpan(24),0xfffffff0);tcp[32]=0x50;tcp[33]=0x18;tcp[40]=255;tcp[42]=1;
        Check(PacketCodec.TryParse(tcp,out var th)&&th.Sequence==0xfffffff0&&th.Flags==0x18&&th.PayloadOffset==40,"TCP sequence, flags and payload metadata");PacketCodec.Recalculate(tcp,th);copy=(byte[])tcp.Clone();Check(N.WinDivertHelperCalcChecksums(copy,(uint)copy.Length,ref address,0)&&copy.SequenceEqual(tcp),"TCP checksum agrees with upstream helper");
        CheckCaptureTimeline(tcp, Check);
        byte[] ackOnly = tcp[..40];
        BinaryPrimitives.WriteUInt16BigEndian(ackOnly.AsSpan(2), 40);
        ackOnly[33] = 0x10;
        byte[] untouchedAck = (byte[])ackOnly.Clone();
        byte[] ackDraft = PacketCodec.EditTcpCopy(ackOnly, 24001, 24002, 32, uint.MaxValue, 70000, 0x10, 4096, Array.Empty<byte>());
        Check(ackOnly.SequenceEqual(untouchedAck) && PacketCodec.TryParse(ackDraft, out var ackHeader) &&
            ackHeader.Sequence == uint.MaxValue && ackHeader.Ack == 70000 && ackHeader.HopLimit == 32 &&
            ackHeader.PayloadOffset == ackDraft.Length && BinaryPrimitives.ReadUInt16BigEndian(ackDraft.AsSpan(34)) == 4096,
            "TCP ACK with zero application bytes is editable without mutating the capture");
        copy = (byte[])ackDraft.Clone();
        Check(N.WinDivertHelperCalcChecksums(copy, (uint)copy.Length, ref address, 0) && copy.SequenceEqual(ackDraft),
            "TCP ACK draft checksum agrees with upstream helper (no driver)");
        bool rejected=false;try{PacketCodec.EditUdp(original,1,2,32,new byte[2]);}catch(ArgumentException){rejected=true;}Check(rejected,"raw packet resizing rejected");
        original[6]=0x20;Check(!PacketCodec.TryParse(original,out _),"fragment metadata not guessed");original=Udp(new byte[]{0,1,2});
        var reassembly=new TcpReassembler(100,64);Check(reassembly.Push(103,new byte[]{4,5}).Length==0,"out-of-order TCP segment buffered");
        reassembly.Push(103,new byte[]{4,9});Check(reassembly.ConflictingBytes==1,"overlapping TCP conflict counted (first-wins)");
        Check(reassembly.Push(100,new byte[]{1,2,3}).SequenceEqual(new byte[]{1,2,3,4,5}),"TCP gaps reassembled in order");Check(reassembly.Push(100,new byte[]{1,2,3}).Length==0&&reassembly.RetransmittedBytes>=3,"delivered retransmission not emitted twice");
        var wrap=new TcpReassembler(uint.MaxValue-1,16);Check(wrap.Push(uint.MaxValue-1,new byte[]{0,255,1,2}).Length==4&&wrap.Next==2,"TCP sequence wrap-around");
        rejected=false;try{wrap.Push(100,new byte[]{1});}catch(InvalidOperationException){rejected=true;}Check(rejected,"reassembly window bounded");
        foreach(var replacement in new[]{new byte[]{9,8,7,6,5},new byte[]{42},Array.Empty<byte>()}){
            var rewrite=new BinaryStreamRewriter(new byte[]{0,255,0},replacement);using var result=new MemoryStream();foreach(byte b in new byte[]{1,0,255,0,2,0,255,0,3})result.Write(rewrite.Transform(new[]{b}));result.Write(rewrite.Transform(Array.Empty<byte>(),true));
            Check(result.ToArray().SequenceEqual(new byte[]{1}.Concat(replacement).Concat(new byte[]{2}).Concat(replacement).Concat(new byte[]{3})),"binary stream boundary replacement length "+replacement.Length);
        }
        Check(new BinaryStreamRewriter(new byte[]{255,254},new byte[]{1}).Transform(new byte[]{2,3,4}).SequenceEqual(new byte[]{2,3,4}),"unrelated stream bytes forwarded without waiting for EOF");
        var q=new PacketSchedule<string>((_,_)=>{}){MaxBytes=10,MaxPackets=4};q.Add("one",1,0,0,true,false,"A");q.Add("two",1,0,0,true,false,"B");q.Release(false,1,"A");Check(q.Take(1,out var item,out _)&&item=="one"&&!q.Take(1,out _,out _),"Freeze release isolated by rule");q.Clear(DropReason.Stop);
        var settings=new Settings{Udp=true,All=true,DelayOn=false,FreezeOn=true,FreezeMs=0,QueuePackets=16,QueueMegabytes=1};var memory=new MemoryTransport();var engine=new Engine(settings,memory);
        Check(await engine.StartAsync()==null,"engine runs with injectable transport without a driver");
        try{for(int i=0;i<40;i++)memory.Inject(original);await Wait(()=>engine.OverflowDropped==24 && engine.Qn==16,"capture and final accounting complete");Check(engine.Qn==16&&engine.OverflowDropped==24,"real engine packet-cap overflow accounting");}
        finally{await engine.StopAsync();}
        Check(engine.Qn==0&&engine.QueueBytes==0&&engine.StopDropped==16&&memory.CloseCount==1,"pending ownership drained and transport closed once on shutdown");
        var failure=new MemoryTransport{FailSend=true};var errors=new Engine(new Settings{Udp=true,All=true},failure);Check(await errors.StartAsync()==null,"send-failure fixture starts");try{failure.Inject(original);await Wait(()=>errors.SendErrors==1,"failed send");Check(errors.Reinjected==0&&errors.LastSendError==1234,"send failures separate from reinjection and intentional drops");}finally{await errors.StopAsync();}
        var shortSend=new MemoryTransport{ShortSend=true};errors=new(new Settings{Udp=true,All=true},shortSend);await errors.StartAsync();try{shortSend.Inject(original);await Wait(()=>errors.SendErrors==1,"short send");Check(errors.Reinjected==0,"partial native send not counted as reinjected");}finally{await errors.StopAsync();}
        var ruleMemory=new MemoryTransport();var ruleEngine=new Engine(new Settings(),ruleMemory);PacketCodec.TryParse(original,out header);var rule=new TrafficRule{Enabled=true,Flow=header.Flow(true),Effects=new(){Inbound=new(){FreezeOn=true},Outbound=new(){FreezeOn=true}}};ruleEngine.SetTrafficRules(new[]{rule});Check(await ruleEngine.StartAsync()==null,"exact-flow rules do not require a broad global target");
        try{ruleMemory.Inject(original);await Wait(()=>ruleEngine.Qn==1,"rule Freeze holds");rule.Enabled=false;ruleEngine.SetTrafficRules(new[]{rule});await Wait(()=>ruleEngine.Qn==0&&ruleEngine.Reinjected==1,"disable releases pending held packet");Check(ruleEngine.RuleStatistics[0].Matched==1,"per-rule captured statistics retained across changes");}
        finally{await ruleEngine.StopAsync();}
        var isolatedMemory=new MemoryTransport();var isolatedEngine=new Engine(new Settings(),isolatedMemory);var first=new TrafficRule{Enabled=true,Flow=header.Flow(true),Effects=new(){Outbound=new(){FreezeOn=true}}};var second=new TrafficRule{Enabled=true,Flow=new(17,"127.0.0.1",24003,"127.0.0.1",24004),Effects=new(){Outbound=new(){FreezeOn=true}}};isolatedEngine.SetTrafficRules(new[]{first,second});await isolatedEngine.StartAsync();
        try{isolatedMemory.Inject(original);isolatedMemory.Inject(Udp(new byte[]{1},24003,24004));await Wait(()=>isolatedEngine.Qn==2,"two independently frozen flows");first.Enabled=false;isolatedEngine.SetTrafficRules(new[]{first,second});await Wait(()=>isolatedEngine.Reinjected==1,"one changed rule released");Check(isolatedEngine.Qn==1,"editing one rule preserves another rule's Freeze lifecycle");}finally{await isolatedEngine.StopAsync();}
        var lateMemory=new MemoryTransport();var lateSettings=new Settings{Udp=true,All=true};var late=new Engine(lateSettings,lateMemory);await late.StartAsync();
        try{await Task.Delay(150);late.Override(new(){Inbound=new(){FreezeOn=true,FreezeMs=100,FreezeToken="step"},Outbound=new(){FreezeOn=true,FreezeMs=100,FreezeToken="step"}});lateMemory.Inject(original);await Wait(()=>late.Qn==1,"late freeze");Check(late.Reinjected==0,"late Freeze does not expire at engine start offset");await Wait(()=>late.Reinjected==1,"finite late freeze released");}finally{await late.StopAsync();}
        // A release between the receiver's scheduling decision and queue
        // insertion must not strand the late packet in a completed Freeze.
        var raceMemory = new MemoryTransport();
        var race = new Engine(new Settings { Udp = true, All = true, FreezeOn = true, FreezeMs = 0 }, raceMemory);
        using (var entered = new ManualResetEventSlim())
        using (var resume = new ManualResetEventSlim())
        {
            await race.StartAsync();
            try {
                raceMemory.Inject(original); await Wait(() => race.Qn == 1, "first held packet");
                race.BeforeEnqueue = () => { entered.Set(); if (!resume.Wait(4000)) throw new TimeoutException("enqueue gate"); };
                raceMemory.Inject(original);
                Check(entered.Wait(4000), "second packet paused before queue insertion");
                race.Override(new NetworkConfig());
                await Wait(() => race.Reinjected == 1, "release first packet while receiver paused");
                race.BeforeEnqueue = null; resume.Set();
                await Wait(() => race.Reinjected == 2, "late packet follows released Freeze");
                Check(race.Qn == 0 && race.ExpiredDropped == 0, "release/enqueue interleave never strands a packet");
            } finally { resume.Set(); await race.StopAsync(); }
        }
        var owned = new System.Collections.Generic.HashSet<int> { 42 };
        var endpoint = new FlowKey(17, "127.0.0.1", 24001, "", 0);
        var owner = new ConnectionRow(endpoint, 42, "fixture", "Bound", "");
        Check(Procs.ExclusivePorts(owned, new[] { owner }).Contains((17 << 16) | 24001) &&
              Procs.ExclusivePorts(owned, new[] { owner, owner with { Pid = 43 } }).Count == 0 &&
              Procs.ExclusivePorts(owned, new[] { owner, owner with { Pid = 0 } }).Count == 0,
              "process estimate passes through ambiguous and unknown ownership");
        var fragmented = (byte[])original.Clone(); fragmented[6] |= 0x20;
        Check(Engine.TryUnfragmentedPort(original, original.Length, true, out _) &&
              !Engine.TryUnfragmentedPort(fragmented, fragmented.Length, true, out _) &&
              !Engine.TryUnfragmentedPort(original, 24, true, out _),
              "fragmented and incomplete packets are not attributed by guessed ports");
        var bytesMemory=new MemoryTransport();var bytesEngine=new Engine(new Settings{Udp=true,All=true,FreezeOn=true,FreezeMs=0,QueuePackets=1000,QueueMegabytes=1},bytesMemory);await bytesEngine.StartAsync();
        try{var large=Udp(new byte[60000]);for(int i=0;i<24;i++)bytesMemory.Inject(large);await Wait(()=>bytesEngine.OverflowDropped==8,"byte limit overflow");Check(bytesEngine.Qn==16&&bytesEngine.QueueBytes==1048576,"engine byte budget counts allocated pool buffers");}finally{await bytesEngine.StopAsync();}
        var scenarioMemory=new MemoryTransport();var scenarioSettings=new Settings{Udp=true,All=true};scenarioSettings.TrafficRules.Add(new(){Enabled=true,Flow=header.Flow(true),FollowScenario=true});var scenarioEngine=new Engine(scenarioSettings,scenarioMemory);scenarioEngine.SetTrafficRules(scenarioSettings.TrafficRules);
        using(var runner=new ScenarioRunner(scenarioEngine,scenarioSettings)){
            var plan=new Scenario{Name="Offline transition fixture",ReplayMeasurements=true,Clips=new(){new(){Name="Freeze",Duration=.12,Effects=new(){Inbound=new(){FreezeOn=true},Outbound=new(){FreezeOn=true}}},new(){Name="Clean",Start=.12,Duration=.12}}};
            await runner.StartAsync(plan);try{scenarioMemory.Inject(original);await Wait(()=>scenarioEngine.Qn==1,"scenario-step Freeze");await Wait(()=>!runner.Running,"scenario completes");Check(runner.Report.Events.Any(e=>e.Kind=="step"&&e.Message.Contains("Clean"))&&scenarioEngine.Reinjected==1,"selected-flow scenario transition releases step-held packets");Check(runner.CompletedSummary()?.Result=="completed"&&runner.Report.TargetConfig.FlowRules.Count==1,"completed scenario history and frozen flow target available");}finally{await scenarioEngine.StopAsync();}
        }
        await CheckScenarioLifecycle(original, Check);
        var loopMemory=new MemoryTransport();var loopEngine=new Engine(new Settings(),loopMemory);var directional=new TrafficRule{Enabled=true,Flow=header.Flow(true),Effects=new(){Inbound=new(){LossOn=true,Loss=100},Outbound=new()}};loopEngine.SetTrafficRules(new[]{directional});await loopEngine.StartAsync();
        try{loopMemory.Inject(Udp(new byte[]{1},header.DestinationPort,header.SourcePort));await Wait(()=>loopEngine.LossDropped==1,"loopback reply rule");Check(loopEngine.RuleStatistics[0].IntentionalDrop==1,"loopback reverse traffic uses logical inbound profile");}finally{await loopEngine.StopAsync();}
        await ProxyCheck(Check,new byte[]{0,255,1},new byte[]{9,0,8,7,6});await ProxyCheck(Check,new byte[]{0,255,1},Array.Empty<byte>());
        using(var studio=new TrafficStudio()){
            for(int i=0;i<20000;i++)studio.Record(original,original.Length,new Addr{Flags=0x20000});
            await Wait(()=>studio.Packets().Length>0,"inspection consumer");await Task.Delay(100);
            Check(studio.Packets().Length<=512&&studio.RetainedBytes<=16*1024*1024,"20,000-packet sustained inspection uses bounded retention");
            Check(studio.CapturePackets==20000&&studio.BufferDrops+studio.EvictedPackets>0,"inspection overload/retention loss exposed");
        }
        var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;
        try{using var udp=new UdpClient(new IPEndPoint(IPAddress.Loopback,0));var inventory=ConnectionInventory.Read();Check(inventory.Any(r=>r.Key.Protocol==6&&r.Key.LocalPort==port&&r.Pid==Environment.ProcessId),"real TCP listener owner/PID discovered by IP Helper");Check(inventory.Any(r=>r.Key.Protocol==17&&r.Key.LocalPort==((IPEndPoint)udp.Client.LocalEndPoint).Port&&r.Pid==Environment.ProcessId),"real UDP endpoint owner discovered by IP Helper");}
        finally{listener.Stop();}
        await TrafficStudioTests.Run(Check);
        Console.WriteLine($"{count} studio checks passed. No WinDivert handle opened; socket fixtures used loopback only.");return 0;
    }
    static void CheckCaptureTimeline(byte[] tcp, Action<bool, string> check)
    {
        PacketCodec.TryParse(tcp, out var header);
        var time = DateTime.UnixEpoch.AddSeconds(2);
        var flow = header.Flow(true);
        var packet = new PacketSample(10, time, tcp, default, header, flow);
        var reversed = header with {
            Source = header.Destination, Destination = header.Source,
            SourcePort = header.DestinationPort, DestinationPort = header.SourcePort
        };
        var later = packet with { Id = 11, Time = time.AddMilliseconds(10) };
        var reverse = packet with { Id = 12, Time = time.AddMilliseconds(20), Header = reversed, Flow = flow.Reverse };
        var items = CaptureTimeline.Build(new[] { later, reverse, packet }, new[] { new EffectMark(time.AddMilliseconds(5), true) }, flow);
        check(CaptureTimeline.Matches(flow, reverse.Flow) && items[1].Mark?.Enabled == true &&
            items[2].Repeated && items[2].GapMs == 10 && !items[3].Repeated && !items[3].TowardRemote,
            "capture timeline keeps direction, repeat candidates, packet gaps, and effect markers distinct");

        using var stream = new MemoryStream();
        PcapNg.Write(stream, new[] { later, packet });
        using var reader = new BinaryReader(stream);
        stream.Position = 28;
        bool raw = reader.ReadUInt32() == 1 && reader.ReadUInt32() == 20 && reader.ReadUInt16() == 101;
        stream.Position = 48;
        bool block = reader.ReadUInt32() == 6 && reader.ReadUInt32() == 76 && reader.ReadUInt32() == 0 &&
            reader.ReadUInt32() == 0 && reader.ReadUInt32() == 2000000 &&
            reader.ReadUInt32() == tcp.Length && reader.ReadUInt32() == tcp.Length &&
            reader.ReadBytes(tcp.Length).SequenceEqual(tcp) && reader.ReadByte() == 0 && reader.ReadUInt32() == 76;
        check(raw && block && stream.Length == 200, "PCAPNG exports original IP bytes with ordered UTC timestamps and aligned blocks");
    }
    static void CheckPacketInspection(Action<bool, string> check)
    {
        byte[] response = Convert.FromHexString("000181800001000100000000036C616204746573740000010001C00C000100010000003C00047F000001");
        string decoded = PacketInspection.DecodeDns(response, "DNS", true);
        check(decoded.Contains("Response") && decoded.Contains("lab.test") && decoded.Contains("127.0.0.1"), "DNS response decodes compressed name and A record");
        check(PacketInspection.DecodeDns(response.AsSpan(0, response.Length - 1), "DNS", true).Contains("Truncated"), "short DNS RDATA is reported");
        byte[] cyclic = Convert.FromHexString("000000000001000000000000C00C00010001");
        check(PacketInspection.DecodeDns(cyclic, "mDNS", true).Contains("malformed"), "cyclic DNS compression is rejected");
        byte[] mdns = Udp(response, 5353, 5353);
        check(PacketCodec.TryParse(mdns, out var parsed) &&
            PacketInspection.Decode(new PacketSample(1, DateTime.UtcNow, mdns, new(), parsed, parsed.Flow(true)), true).StartsWith("mDNS"),
            "UDP 5353 is decoded as mDNS");
        byte[] tcp = new byte[42 + response.Length];
        tcp[0] = 0x45; tcp[8] = 64; tcp[9] = 6; tcp[20] = 0; tcp[21] = 53; tcp[32] = 0x50;
        BinaryPrimitives.WriteUInt16BigEndian(tcp.AsSpan(2), (ushort)tcp.Length);
        BinaryPrimitives.WriteUInt16BigEndian(tcp.AsSpan(40), (ushort)response.Length);
        response.CopyTo(tcp, 42);
        PacketCodec.TryParse(tcp, out parsed);
        check(PacketInspection.Decode(new PacketSample(1, DateTime.UtcNow, tcp, new(), parsed, parsed.Flow(true)), true).StartsWith("DNS / TCP"), "complete framed TCP DNS is recognized");
        tcp[41]++;
        check(PacketInspection.Decode(new PacketSample(1, DateTime.UtcNow, tcp, new(), parsed, parsed.Flow(true)), true).Contains("no complete DNS message"), "partial TCP DNS is unconfirmed");

        var echo = new byte[48];
        echo[0] = 0x60; echo[5] = 8; echo[6] = 58; echo[7] = 64; echo[23] = echo[39] = 1;
        echo[40] = 128; echo[45] = 67; echo[47] = 9;
        check(PacketCodec.TryParse(echo, out parsed) && parsed.Flow(true) == null &&
            PacketInspection.Decode(new PacketSample(1, DateTime.UtcNow, echo, new(), parsed, null), true).Contains("Echo Request · ID 67 · seq 9"),
            "ICMPv6 echo exposes identifier and sequence without inventing ports");
        byte[] udp = Udp(new byte[] { 1, 2, 3, 4 });
        byte[] icmp = new byte[56];
        udp.AsSpan(0, 20).CopyTo(icmp);
        icmp[3] = 56; icmp[9] = 1; icmp[20] = 3; icmp[21] = 3;
        udp.AsSpan(0, 28).CopyTo(icmp.AsSpan(28));
        check(PacketCodec.TryParse(icmp, out parsed) &&
            PacketInspection.Decode(new PacketSample(1, DateTime.UtcNow, icmp, new(), parsed, null), true).Contains("24002"),
            "ICMP error decodes ports from the quoted partial UDP packet");
        check(!PacketCodec.TryParse(icmp.AsSpan(0, 26), out _) &&
            DriverChecks.Compile("icmp or icmpv6", out _), "short ICMP rejected and both ICMP protocols compile");
    }
    static async Task CheckScenarioLifecycle(byte[] packet, Action<bool, string> check)
    {
        Scenario Plan(StopBehavior behavior, bool enabled = true, double duration = 3) => new()
        {
            Name = "Loopback lifecycle", Seed = 416, ReplayMeasurements = true, Stop = behavior,
            Clips = new() { new() { Duration = duration, Effects = new()
                { Enabled = enabled, Inbound = new() { LossOn = true, Loss = 100 }, Outbound = new() { LossOn = true, Loss = 100 } } } }
        };
        var settings = new Settings { Udp = true, Ip = "127.0.0.1", Loop = true, DelayOn = true, Delay = 27 };
        var transport = new MemoryTransport { FirstPacket = packet };
        var engine = new Engine(settings, transport);
        using var runner = new ScenarioRunner(engine, settings);
        // Process the first packet before StartCore returns to the scenario runner.
        engine.Event += message =>
        {
            if (message.StartsWith("engine.start") &&
                !SpinWait.SpinUntil(() => engine.Reinjected + engine.LossDropped > 0, TimeSpan.FromSeconds(2)))
                throw new InvalidOperationException("First packet not processed");
        };
        try
        {
            await runner.StartAsync(Plan(StopBehavior.Restore));
            check(engine.LossDropped == 1 && engine.Reinjected == 0 && engine.Seed == 416, "packet present at transport open uses first-step profile and seed");
            await runner.StopAsync();
            check(!runner.Running && engine.On && engine.Current.Outbound.DelayOn && !engine.Current.Outbound.LossOn &&
                runner.CompletedSummary()?.Result == "stopped", "manual Restore ends the scenario and leaves the engine on the manual profile");
            var restored = runner.Report;

            transport.FailOpenNumber = transport.OpenCount + 1;
            try
            {
                await runner.StartAsync(Plan(StopBehavior.Keep));
                throw new Exception("Unexpected successful replacement");
            }
            catch (InvalidOperationException error) when (error.Message == "err.code|87") { }
            check(!engine.On && !runner.Running && transport.CloseCount == 1 && engine.ActiveTarget == null &&
                engine.Current.Outbound.DelayOn && ReferenceEquals(runner.Report, restored), "failed replacement closes previous session, clears override and preserves its report");
            var retry = Plan(StopBehavior.Keep, duration: .15);
            int finalNotices = 0; bool finalReady = false;
            runner.Notice += message => { if (message == "run.completed") throw new InvalidOperationException("synthetic notice failure"); };
            runner.Notice += message => { if (message == "run.completed") { finalReady = !runner.Running && runner.Report.Result == "completed" &&
                runner.Report.Samples.Count > 0 && engine.Current.Outbound.LossOn; Interlocked.Increment(ref finalNotices); } };
            await runner.StartAsync(retry);
            await Wait(() => Volatile.Read(ref finalNotices) > 0, "natural completion notice");
            check(finalReady && finalNotices == 1, "completion notice follows final report and restored/kept engine state exactly once");
            check(engine.On && engine.Current.Outbound.LossOn && !engine.Current.Outbound.DelayOn, "natural Keep leaves final effects active");

            await runner.StartAsync(Plan(StopBehavior.Keep, enabled: false));
            await runner.StopAsync();
            check(engine.On && !engine.Current.Outbound.LossOn, "Keep preserves a disabled final profile as clean");

            await runner.StartAsync(Plan(StopBehavior.Disable));
            await runner.StopAsync();
            check(engine.On && !engine.Current.Outbound.LossOn && !engine.Current.Inbound.DelayOn, "Disable clears scenario-controlled effects while engine stays open");

            var freeze = Plan(StopBehavior.Keep);
            freeze.Clips[0].Effects = new() { Outbound = new() { FreezeOn = true, FreezeMs = 0 } };
            // The next open begins with a held packet; the first-packet drop callback is only needed above.
            transport.FirstPacket = null;
            var emergencyTransport = new MemoryTransport();
            var emergencyEngine = new Engine(new Settings { Udp = true, Ip = "127.0.0.1", Loop = true }, emergencyTransport);
            using var emergencyRunner = new ScenarioRunner(emergencyEngine, new Settings { Udp = true, Ip = "127.0.0.1", Loop = true });
            try
            {
                await emergencyRunner.StartAsync(freeze);
                emergencyTransport.Inject(packet);
                await Wait(() => emergencyEngine.Qn == 1, "emergency queue");
                await emergencyRunner.StopAsync(true);
                check(!emergencyEngine.On && !emergencyRunner.Running && emergencyEngine.Qn == 0 && emergencyTransport.CloseCount == 1 &&
                    emergencyRunner.CompletedSummary()?.Result == "emergency", "emergency stops scenario and transport with a held packet");
            }
            finally { await emergencyEngine.StopAsync(); }

            var disposeTransport = new MemoryTransport();
            var disposeSettings = new Settings { Udp = true, Ip = "127.0.0.1", Loop = true };
            var disposeEngine = new Engine(disposeSettings, disposeTransport);
            using var disposeRunner = new ScenarioRunner(disposeEngine, disposeSettings);
            try
            {
                await disposeRunner.StartAsync(freeze);
                disposeTransport.Inject(packet);
                await Wait(() => disposeEngine.Qn == 1, "dispose held queue");
                disposeRunner.Dispose();
                check(!disposeRunner.Running && !disposeEngine.On && disposeEngine.Qn == 0 &&
                    disposeTransport.CloseCount == 1 && disposeRunner.Report.Result == "disposed",
                    "disposing an active scenario owns shutdown and final clean report");
                int samples = disposeRunner.Report.Samples.Count;
                disposeRunner.CaptureFinalStats(); disposeRunner.CaptureFinalStats();
                check(disposeRunner.Report.Samples.Count == samples && disposeRunner.Report.Samples[^1].QueuePackets == 0,
                    "final report samples are idempotent and reflect the drained queue");
                string path = Path.Combine(Path.GetTempPath(), "laglab-report-" + Guid.NewGuid().ToString("N") + ".json");
                try {
                    disposeRunner.Export(path);
                    var saved = System.Text.Json.JsonSerializer.Deserialize<RunReport>(File.ReadAllText(path), ModelJson.Options);
                    check(saved.Result == "disposed" && saved.Samples[^1].QueuePackets == 0 &&
                        saved.Samples[^1].Stopped == 1 && saved.Samples.Count == samples,
                        "serialized completed report retains final stop accounting");
                } finally { File.Delete(path); }
            }
            finally { await disposeEngine.StopAsync(); }
        }
        finally { await engine.StopAsync(); }
    }
    public static async Task<int> Soak()
    {
        byte[] data=Udp(new byte[1200]);using var studio=new TrafficStudio();long before=GC.GetTotalMemory(true),peak=before;long start=Environment.TickCount64;
        while(Environment.TickCount64-start<30000){for(int i=0;i<100;i++)studio.Record(data,data.Length,new Addr{Flags=0x20000});peak=Math.Max(peak,GC.GetTotalMemory(false));if(studio.Packets().Length>512||studio.RetainedBytes>16*1024*1024)throw new Exception("Unbounded packet retention");await Task.Delay(10);}
        long after=GC.GetTotalMemory(true);if(after-before>64*1024*1024)throw new Exception("Retained managed memory exceeded soak allowance");
        Console.WriteLine($"PASS 30s synthetic capture soak: captured={studio.CapturePackets}, bufferDrops={studio.BufferDrops}, retainedBytes={studio.RetainedBytes}, managedBefore={before}, managedPeak={peak}, managedAfter={after}. No native capture or interception.");return 0;
    }
    public static async Task<int> NativeCapture()
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
        {
            Console.WriteLine("BLOCKED: native capture requires an elevated Windows terminal. Codex Full Access does not elevate Windows privileges.");
            return 3;
        }

        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var destination = (IPEndPoint)server.Client.LocalEndPoint;
        var source = (IPEndPoint)client.Client.LocalEndPoint;
        using var studio = new TrafficStudio(false);
        string filter = $"loopback and udp and ip.SrcAddr == 127.0.0.1 and ip.DstAddr == 127.0.0.1 " +
            $"and udp.SrcPort == {source.Port} and udp.DstPort == {destination.Port}";
        Console.WriteLine("Passive SNIFF/RECV_ONLY/NO_INSTALL capture of a single loopback flow.");
        if (studio.StartCapture(filter) is string error)
        {
            Console.WriteLine(error);
            Console.WriteLine("If the error is 1060, start WinDivert with explicit consent before retrying. This diagnostic never loads the driver.");
            return 1;
        }

        byte[] payload = { 0, 255, 1, 2, 3 };
        await client.SendAsync(payload, destination);
        var received = await server.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(2));
        if (!received.RemoteEndPoint.Equals(source) || !received.Buffer.SequenceEqual(payload))
            throw new Exception("Loopback datagram did not reach the expected receiver intact.");
        await Wait(() => studio.Packets().Any(packet =>
            packet.Header.SourcePort == source.Port && packet.Header.DestinationPort == destination.Port &&
            packet.Data.AsSpan(packet.Header.PayloadOffset).SequenceEqual(payload)),
            "capture of the same loopback UDP datagram");
        Console.WriteLine("PASS native passive capture: the same UDP datagram was captured and delivered intact.");
        return 0;
    }
    static async Task ProxyCheck(Action<bool,string> check,byte[] find,byte[] replacement)
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10));var ct=deadline.Token;
        var server=new TcpListener(IPAddress.Loopback,0);server.Start();int port=((IPEndPoint)server.LocalEndpoint).Port;
        Task serve=Task.Run(async()=>{using var peer=await server.AcceptTcpClientAsync(ct);var serverStream=peer.GetStream();using var bytes=new MemoryStream();await serverStream.CopyToAsync(bytes,ct);await serverStream.WriteAsync(bytes.ToArray(),ct);peer.Client.Shutdown(SocketShutdown.Send);});
        await using var proxy=new LocalStreamProxy();
        try{
            proxy.Start(0,port,find,replacement);using var client=new TcpClient();await client.ConnectAsync(IPAddress.Loopback,proxy.Port,ct);
            var clientStream=client.GetStream();byte[] input=new byte[]{4}.Concat(find).Concat(new byte[]{0,128}).Concat(find).Concat(new byte[]{5,0}).ToArray();
            foreach(byte b in input){await clientStream.WriteAsync(new[]{b},ct);await Task.Delay(1,ct);}client.Client.Shutdown(SocketShutdown.Send);
            using var received=new MemoryStream();await clientStream.CopyToAsync(received,ct);await serve;
            byte[] expected=new byte[]{4}.Concat(replacement).Concat(new byte[]{0,128}).Concat(replacement).Concat(new byte[]{5,0}).ToArray();
            check(received.ToArray().SequenceEqual(expected),"real loopback proxy binary variable-length rewrite "+replacement.Length);
            await Wait(()=>proxy.History.Length==1,"proxy history");check(proxy.History[0].Replacements==2&&proxy.History[0].Result=="Completed","proxy half-close and session accounting "+replacement.Length);
            using var pending=new TcpClient();await pending.ConnectAsync(IPAddress.Loopback,proxy.Port,ct);await proxy.StopAsync().WaitAsync(TimeSpan.FromSeconds(2));check(!proxy.Running,"proxy shutdown with pending sockets "+replacement.Length);
        }finally{server.Stop();}
    }
}
