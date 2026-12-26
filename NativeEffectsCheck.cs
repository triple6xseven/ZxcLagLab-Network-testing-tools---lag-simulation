using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

static class NativeEffectsCheck
{
    public static async Task<int> Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
        {
            Console.WriteLine("BLOCKED: run this diagnostic in an elevated Windows terminal.");
            return 3;
        }

        using var sender = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var receiver = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var source = (IPEndPoint)sender.Client.LocalEndPoint;
        var destination = (IPEndPoint)receiver.Client.LocalEndPoint;
        var flow = new FlowKey(17, "127.0.0.1", source.Port, "127.0.0.1", destination.Port);
        var engine = new Engine(new Settings()) { AllowDriverLoad = false };
        int serial = 0;

        async Task<double?> Sample(int timeoutMs)
        {
            var payload = BitConverter.GetBytes(++serial);
            using var timeout = new CancellationTokenSource(timeoutMs);
            var clock = Stopwatch.StartNew();
            await sender.SendAsync(payload, destination, timeout.Token);
            try
            {
                var result = await receiver.ReceiveAsync(timeout.Token);
                if (!result.RemoteEndPoint.Equals(source) || !result.Buffer.SequenceEqual(payload))
                    throw new InvalidOperationException("Unexpected UDP datagram at the test receiver.");
                return clock.Elapsed.TotalMilliseconds;
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested) { return null; }
        }

        async Task<double> DeliveryPhase(string phase)
        {
            var samples = new double[12];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = await Sample(1500) ?? throw new InvalidOperationException(phase + ": delivery timed out.");
            Array.Sort(samples);
            double median = (samples[5] + samples[6]) / 2;
            Console.WriteLine($"{phase}: {samples.Length}/{samples.Length} delivered, median={median:F2} ms, min={samples[0]:F2} ms, max={samples[^1]:F2} ms");
            return median;
        }

        async Task Start(EffectProfile effect)
        {
            engine.SetTrafficRules(new[] { new TrafficRule {
                Name = "Local UDP smoke test", Enabled = true, Flow = flow,
                Effects = new NetworkConfig { Inbound = effect.Copy(), Outbound = effect.Copy() }
            } });
            if (await engine.StartAsync() is string error)
                throw new InvalidOperationException("Native engine open failed: " + error + " (NO_INSTALL).");
        }

        Console.WriteLine($"WinDivert NO_INSTALL, loopback UDP only, ports {source.Port} and {destination.Port}.");
        double baseline = await DeliveryPhase("Baseline");
        double delayed;
        try
        {
            await Start(new EffectProfile { DelayOn = true, Delay = 120 });
            delayed = await DeliveryPhase("Configured delay 120 ms");
            if (engine.SendErrors != 0) throw new InvalidOperationException("Delayed phase reported send errors.");
        }
        finally { await engine.StopAsync(); }

        double recovered = await DeliveryPhase("After delay stop");
        if (delayed - baseline is < 95 or > 220 || recovered > baseline + 35)
            throw new InvalidOperationException("Delay or recovery is outside smoke-test tolerances.");

        try
        {
            await Start(new EffectProfile { LossOn = true, Loss = 100 });
            for (int i = 0; i < 8; i++)
                if (await Sample(250) != null) throw new InvalidOperationException("A datagram arrived with 100% loss configured.");
            if (engine.LossDropped != 8 || engine.SendErrors != 0)
                throw new InvalidOperationException("Loss counters do not match the eight missing datagrams.");
            Console.WriteLine("Configured loss 100%: 0/8 delivered, 8 intentional drops, 0 send errors.");
        }
        finally { await engine.StopAsync(); }

        double final = await DeliveryPhase("After loss stop");
        if (final > baseline + 35) throw new InvalidOperationException("Delivery did not return to baseline after loss.");
        Console.WriteLine("PASS native UDP delay, intentional loss and engine stop recovery.");
        return 0;
    }
}
