using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

// Offline bounded sequence reassembly: first received byte wins on overlaps.
// This is not wired to arbitrary live TCP injection. The local proxy below
// terminates two independent TCP connections; Windows owns their seq/ack spaces.
sealed class TcpReassembler
{
    readonly byte[] bytes; readonly bool[] present; int head;
    public uint Next { get; private set; }
    public long RetransmittedBytes, ConflictingBytes;
    public TcpReassembler(uint initial, int window = 1024 * 1024) { if (window < 1) throw new ArgumentException(); Next = initial; bytes = new byte[window]; present = new bool[window]; }
    public byte[] Push(uint sequence, ReadOnlySpan<byte> payload)
    {
        int offset = unchecked((int)(sequence - Next));
        if ((long)offset + payload.Length > bytes.Length) throw new InvalidOperationException("Segment exceeds bounded reassembly window");
        for (int i = 0; i < payload.Length; i++) {
            long position = (long)offset + i; if (position < 0) { RetransmittedBytes++; continue; }
            int slot = (head + (int)position) % bytes.Length;
            if (present[slot]) { RetransmittedBytes++; if (bytes[slot] != payload[i]) ConflictingBytes++; }
            else { present[slot] = true; bytes[slot] = payload[i]; }
        }
        using var output = new MemoryStream();
        while (present[head]) { output.WriteByte(bytes[head]); present[head] = false; head = (head + 1) % bytes.Length; Next = unchecked(Next + 1); }
        return output.ToArray();
    }
}
sealed class BinaryStreamRewriter
{
    readonly byte[] match, replacement; byte[] tail = Array.Empty<byte>();
    readonly int[] prefix;
    public long Replacements { get; private set; }
    public BinaryStreamRewriter(byte[] match, byte[] replacement) { if (match.Length == 0 || match.Length > 4096 || replacement.Length > 65536) throw new ArgumentException("Match must be 1–4096 bytes; replacement at most 65536 bytes."); this.match = (byte[])match.Clone(); this.replacement = (byte[])replacement.Clone();prefix=new int[match.Length];for(int i=1,j=0;i<match.Length;i++){while(j>0&&match[i]!=match[j])j=prefix[j-1];if(match[i]==match[j])j++;prefix[i]=j;} }
    public byte[] Transform(ReadOnlySpan<byte> input, bool final = false)
    {
        if(input.Length>65536)throw new ArgumentException("Feed stream chunks up to 64 KiB.");
        byte[] data = new byte[tail.Length + input.Length]; tail.CopyTo(data, 0); input.CopyTo(data.AsSpan(tail.Length));
        using var output = new MemoryStream(); int position = 0, written = 0;
        while (position <= data.Length - match.Length) {
            if (data.AsSpan(position, match.Length).SequenceEqual(match)) { if(output.Length+position-written+replacement.Length>4*1024*1024)throw new InvalidOperationException("Replacement expansion exceeds the 4 MiB output-chunk resource budget.");output.Write(data.AsSpan(written, position - written)); output.Write(replacement); position += match.Length; written = position; Replacements++; }
            else position++;
        }
        // Retain only a suffix that can actually start a match. Keeping an
        // arbitrary m-1 bytes would stall unrelated request terminators.
        int pending=0;
        if(!final)for(int i=Math.Max(written,data.Length-match.Length+1);i<data.Length;i++){while(pending>0&&data[i]!=match[pending])pending=prefix[pending-1];if(data[i]==match[pending])pending++;if(pending==match.Length)pending=prefix[pending-1];}
        int safe = data.Length-pending;
        safe = Math.Clamp(safe, written, data.Length); output.Write(data.AsSpan(written, safe - written)); tail = data.AsSpan(safe).ToArray(); return output.ToArray();
    }
}
record ProxySession(DateTime Started, string Result, long InputBytes, long OutputBytes, long Replacements);
sealed class LocalStreamProxy : IAsyncDisposable
{
    readonly ConcurrentDictionary<long, (TcpClient client, TcpClient upstream)> sockets = new();
    readonly ConcurrentDictionary<long, Task> sessions = new();
    readonly Queue<ProxySession> history = new();
    CancellationTokenSource cancel; TcpListener listener; Task accept;
    byte[] match, replacement; int targetPort; long nextId;
    public int Port { get; private set; }
    public bool Running => listener != null;
    public string Status = "Stopped · local plaintext TCP only";
    public ProxySession[] History { get { lock (history) return history.ToArray(); } }
    public void Start(int listenPort, int upstreamPort, byte[] find, byte[] replace)
    {
        if (Running) throw new InvalidOperationException("Stop the existing proxy first.");
        if (listenPort is < 0 or > 65535 || upstreamPort is < 1 or > 65535 || listenPort == upstreamPort) throw new ArgumentException("Invalid or recursive proxy ports.");
        _ = new BinaryStreamRewriter(find, replace); match = (byte[])find.Clone(); replacement = (byte[])replace.Clone(); targetPort = upstreamPort;
        cancel = new(); listener = new TcpListener(IPAddress.Loopback, listenPort);
        try { listener.Start(32); Port = ((IPEndPoint)listener.LocalEndpoint).Port; if (Port == targetPort) throw new ArgumentException("Proxy cannot target itself."); accept = Task.Run(() => Accept(cancel.Token)); Status = $"Listening 127.0.0.1:{Port} → 127.0.0.1:{targetPort} · client-to-server edits"; }
        catch { listener.Stop(); listener = null; cancel.Dispose(); throw; }
    }
    async Task Accept(CancellationToken ct)
    {
        try {
            while (!ct.IsCancellationRequested) {
                var client = await listener.AcceptTcpClientAsync(ct);
                if (sockets.Count >= 128) { client.Dispose(); Status = "Proxy concurrency resource limit reached (128 sessions)"; continue; }
                long id = Interlocked.Increment(ref nextId); var upstream = new TcpClient(); sockets[id] = (client, upstream);
                var task = Session(id, client, upstream, ct); sessions[id] = task;
                _ = task.ContinueWith(_ => sessions.TryRemove(id, out var ignored), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        } catch (OperationCanceledException) { } catch (SocketException) when (ct.IsCancellationRequested) { } catch (ObjectDisposedException) when (ct.IsCancellationRequested) { }
        catch (Exception e) { Status = "Proxy accept: " + e.Message; }
    }
    async Task Session(long id, TcpClient client, TcpClient upstream, CancellationToken ct)
    {
        DateTime started = DateTime.UtcNow; long input = 0, output = 0; string result = "Completed"; var rewrite = new BinaryStreamRewriter(match, replacement);
        try {
            await upstream.ConnectAsync(IPAddress.Loopback, targetPort, ct); client.NoDelay = upstream.NoDelay = true;
            async Task Pump(TcpClient source, TcpClient destination, bool edit) {
                try {
                    byte[] buffer = new byte[16384]; var read = source.GetStream(); var write = destination.GetStream();
                    while (true) { int n = await read.ReadAsync(buffer, ct); if (n == 0) break; if (edit) input += n; byte[] transformed = edit ? rewrite.Transform(buffer.AsSpan(0, n)) : null; if (edit) output += transformed.Length; if (edit) await write.WriteAsync(transformed, ct); else await write.WriteAsync(buffer.AsMemory(0, n), ct); }
                    if (edit) { var final = rewrite.Transform(ReadOnlySpan<byte>.Empty, true); output += final.Length; await write.WriteAsync(final, ct); }
                    destination.Client.Shutdown(SocketShutdown.Send);
                } catch { client.Dispose(); upstream.Dispose(); throw; }
            }
            await Task.WhenAll(Pump(client, upstream, true), Pump(upstream, client, false));
        } catch (Exception e) { result = ct.IsCancellationRequested ? "Cancelled" : e.GetType().Name + ": " + e.Message; }
        finally {
            client.Dispose(); upstream.Dispose(); sockets.TryRemove(id, out _);
            lock (history) { history.Enqueue(new(started, result, input, output, rewrite.Replacements)); while (history.Count > 256) history.Dequeue(); }
        }
    }
    public async Task StopAsync()
    {
        if (listener == null) return; cancel.Cancel(); listener.Stop(); foreach (var s in sockets.Values) { s.client.Dispose(); s.upstream.Dispose(); }
        if (accept != null) await accept; await Task.WhenAll(sessions.Values.ToArray()); listener = null; cancel.Dispose(); Status = "Stopped";
    }
    public async ValueTask DisposeAsync() => await StopAsync();
}
