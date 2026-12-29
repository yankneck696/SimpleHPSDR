using System.Collections.Concurrent;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;

namespace SimpleHPSDR.Engine;

/// <summary>Where a program connects: a serial port, or with no port name a TCP port on this computer.</summary>
public sealed record ProgramLinkConfig(string PortName, int BaudRate, int TcpPort);

/// <summary>One program's conversation. Disposed when the program hangs up or the port closes.</summary>
public interface IProgramSession : IDisposable
{
    void Receive(ReadOnlySpan<byte> bytes);
}

/// <summary>
/// Carries bytes between control programs and the app (CI-V and panel CAT):
/// over a serial port, usually one end of a virtual pair, or over TCP from
/// this computer only. A port that can't be opened, or goes away, is tried
/// again every few seconds until <see cref="Stop"/>.
/// </summary>
public sealed class ProgramLink(string name)
{
    private const int RetryMs = 3000, PollMs = 200, WriteTimeoutMs = 500;

    /// <summary>Makes the session for a program that has connected, given how to write to it. Called off the UI thread.</summary>
    public required Func<Action<byte[]>, IProgramSession> Open { get; init; }
    public event Action<string>? StatusChanged;

    private sealed class Peer(Action<byte[]> write)
    {
        private readonly Lock _gate = new();
        public void Write(byte[] bytes) { lock (_gate) write(bytes); }
    }

    private readonly ConcurrentDictionary<Peer, byte> _peers = new();
    private CancellationTokenSource? _stop;

    public void Start(ProgramLinkConfig config)
    {
        Stop();
        var stop = _stop = new CancellationTokenSource();
        string where = config.PortName.Trim();
        var thread = new Thread(() => Run(config, where, stop.Token)) { IsBackground = true, Name = name };
        thread.Start();
    }

    public void Stop()
    {
        _stop?.Cancel();
        _stop = null;
    }

    /// <summary>Send something nobody asked for. A peer that has stopped reading misses it.</summary>
    public void Send(byte[] bytes)
    {
        foreach (var peer in _peers.Keys)
            try { peer.Write(bytes); }
            catch (Exception e) when (IsGone(e)) { }
    }

    internal static bool IsGone(Exception e) =>
        e is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException
            or SocketException or ArgumentException or OperationCanceledException;

    private void Run(ProgramLinkConfig config, string port, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                if (port.Length > 0) RunSerial(port, config, stop);
                else RunTcp(config, stop);
            }
            catch (Exception e) when (IsGone(e))
            {
                if (!stop.IsCancellationRequested) StatusChanged?.Invoke($"{(port.Length > 0 ? port : $"TCP port {config.TcpPort}")}: {e.Message}");
            }
            stop.WaitHandle.WaitOne(RetryMs);
        }
    }

    private void RunSerial(string portName, ProgramLinkConfig config, CancellationToken stop)
    {
        using var port = new SerialPort(portName, config.BaudRate, Parity.None, 8, StopBits.One)
        {
            ReadTimeout = PollMs, WriteTimeout = WriteTimeoutMs,
        };
        port.Open();
        StatusChanged?.Invoke($"Open on {portName}, {config.BaudRate} baud.");
        Serve(buffer =>
        {
            try { return port.Read(buffer, 0, buffer.Length); }
            catch (TimeoutException) { return 0; }   // nothing yet
        }, bytes => port.Write(bytes, 0, bytes.Length), stop);
    }

    private void RunTcp(ProgramLinkConfig config, CancellationToken stop)
    {
        // Loopback only: neither protocol has a password.
        var listener = new TcpListener(IPAddress.Loopback, config.TcpPort);
        listener.Start();
        try
        {
            StatusChanged?.Invoke($"Listening on 127.0.0.1, TCP port {config.TcpPort}.");
            while (true)
            {
                var client = listener.AcceptTcpClientAsync(stop).AsTask().GetAwaiter().GetResult();
                new Thread(() => RunClient(client, config, stop)) { IsBackground = true, Name = name + " client" }.Start();
            }
        }
        finally { listener.Stop(); }
    }

    private void RunClient(TcpClient client, ProgramLinkConfig config, CancellationToken stop)
    {
        using (client)
            try
            {
                client.NoDelay = true;
                client.SendTimeout = WriteTimeoutMs;
                var stream = client.GetStream();
                var socket = client.Client;
                Serve(buffer =>
                {
                    if (!socket.Poll(PollMs * 1000, SelectMode.SelectRead)) return 0;
                    int n = stream.Read(buffer, 0, buffer.Length);
                    return n > 0 ? n : throw new IOException("closed");
                }, bytes => stream.Write(bytes, 0, bytes.Length), stop);
            }
            catch (Exception e) when (IsGone(e)) { }   // the program hung up
    }

    private void Serve(Func<byte[], int> read, Action<byte[]> write, CancellationToken stop)
    {
        var peer = new Peer(write);
        _peers[peer] = 0;
        try
        {
            using var session = Open(peer.Write);
            var buffer = new byte[256];
            while (!stop.IsCancellationRequested)
            {
                int n = read(buffer);
                if (n > 0) session.Receive(buffer.AsSpan(0, n));
            }
        }
        finally { _peers.TryRemove(peer, out _); }
    }
}

/// <summary>A CI-V program's conversation: whole frames in, answers out.</summary>
public sealed class CivSession(Action<byte[]> write, bool echo, Func<byte[], byte[]?> answer) : IProgramSession
{
    private readonly CivProtocol.Reader _reader = new();

    public void Receive(ReadOnlySpan<byte> bytes)
    {
        foreach (var frame in _reader.Add(bytes))
        {
            // CI-V is one wire, so a program hears its own command first.
            if (echo) write(frame);
            if (answer(frame) is { } reply) write(reply);
        }
    }

    public void Dispose() { }
}
