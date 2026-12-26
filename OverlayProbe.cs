using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

record OverlayProbeSample(DateTimeOffset Time, double? Rtt, string Status);
record OverlayProbeView(string Target, string ResolvedTarget, OverlayProbeSample LastSample, OverlayProbeSample[] Samples)
{
    public double? LossPercent
    {
        get
        {
            int sent = Samples.Count(s => s.Status is "Success" or "NoReply");
            return sent == 0 ? null : 100.0 * Samples.Count(s => s.Status == "NoReply") / sent;
        }
    }
    public double? MeanJitter
    {
        get
        {
            double sum = 0;
            int pairs = 0;
            for (int i = 1; i < Samples.Length; i++)
            {
                if (Samples[i - 1].Rtt is not double before || Samples[i].Rtt is not double after) continue;
                sum += Math.Abs(after - before);
                pairs++;
            }
            return pairs == 0 ? null : sum / pairs;
        }
    }
}

sealed class OverlayProbe : IDisposable
{
    readonly object sync = new();
    readonly Queue<OverlayProbeSample> samples = new();
    Task worker = Task.CompletedTask;
    CancellationTokenSource current;
    string target = "", resolved = "";
    int interval;
    bool disposed;

    public void Configure(string host, int intervalMs)
    {
        host = (host ?? "").Trim();
        intervalMs = Math.Clamp(intervalMs, 500, 10000);
        lock (sync)
        {
            if (disposed || (host == target && (host.Length == 0 || intervalMs == interval))) return;
            current?.Cancel();
            current = null;
            target = host;
            interval = intervalMs;
            resolved = "";
            samples.Clear();
            if (target.Length == 0) return;
            var token = current = new CancellationTokenSource();
            var prior = worker;
            worker = Task.Run(async () =>
            {
                await prior.ConfigureAwait(false);
                try { await Run(host, intervalMs, token).ConfigureAwait(false); }
                finally { lock (sync) { if (current == token) current = null; token.Dispose(); } }
            });
        }
    }

    async Task Run(string host, int period, CancellationTokenSource cancellation)
    {
        CancellationToken ct = cancellation.Token;
        try
        {
            using var ping = new Ping();
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(period));
            int failures = 0;
            do
            {
                ct.ThrowIfCancellationRequested();
                double? rtt = null;
                string status = "NoTarget";
                string address = host.Equals("gateway", StringComparison.OrdinalIgnoreCase) ? FindGateway() : host;
                if (!string.IsNullOrEmpty(address))
                {
                    try
                    {
                        var reply = await ping.SendPingAsync(address, TimeSpan.FromMilliseconds(1500), new byte[32], null, ct).ConfigureAwait(false);
                        if (reply.Status == IPStatus.Success) { rtt = reply.RoundtripTime; status = "Success"; }
                        else status = "NoReply";
                    }
                    catch (PingException) { status = "Error"; }
                    catch (ArgumentException) { status = "Error"; }
                }
                lock (sync)
                {
                    if (current != cancellation || ct.IsCancellationRequested) return;
                    if (resolved != address) samples.Clear();
                    resolved = address;
                    samples.Enqueue(new(DateTimeOffset.UtcNow, rtt, status));
                    while (samples.Count > 180) samples.Dequeue();
                }
                if (status is "Error" or "NoTarget")
                {
                    if (++failures >= 3) return;
                    await Task.Delay(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
                }
                else failures = 0;
            } while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception)
        {
            lock (sync)
            {
                if (current == cancellation && !ct.IsCancellationRequested)
                    samples.Enqueue(new(DateTimeOffset.UtcNow, null, "Error"));
            }
        }
    }

    static string FindGateway()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            var gateway = nic.GetIPProperties().GatewayAddresses.FirstOrDefault(x => !x.Address.Equals(IPAddress.Any) && !x.Address.Equals(IPAddress.IPv6Any));
            if (gateway != null) return gateway.Address.ToString();
        }
        return null;
    }

    public OverlayProbeView Read()
    {
        lock (sync)
        {
            var start = DateTimeOffset.UtcNow.AddSeconds(-120);
            return new(target, resolved, samples.LastOrDefault(), samples.Where(s => s.Time >= start).ToArray());
        }
    }

    public void Dispose()
    {
        lock (sync)
        {
            if (disposed) return;
            current?.Cancel();
            disposed = true;
        }
    }
}
