using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SimpleHPSDR.Engine;

/// <summary>
/// One program on the panel CAT port. Thetis's "ZZ" commands (and a few
/// Kenwood ones) for what the retro panel works are answered by the app;
/// everything else goes on to the engine's own CAT server, whose answers come
/// straight back. A program that leaves with the radio keyed is unkeyed.
/// </summary>
public sealed class PanelCatSession(Action<byte[]> write, Func<string, string?> answer, Func<int?> enginePort, Action unkeyTune) : IProgramSession
{
    public const string Error = "?;";
    private const int MaxPending = 256, RetryMs = 2000, SendTimeoutMs = 500;

    private readonly StringBuilder _pending = new();
    private TcpClient? _engine;
    private long _triedAt = long.MinValue / 2;
    private bool _keyed, _tuned;

    public void Receive(ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            char c = (char)b;
            if (c != ';')
            {
                // Line ends some programs add mean nothing. A token this long is noise.
                if (c is not ('\r' or '\n') && _pending.Length < MaxPending) _pending.Append(c);
                continue;
            }
            string token = _pending.ToString().Trim();
            _pending.Clear();
            if (token.Length > 0) Handle(token);
        }
    }

    private void Handle(string token)
    {
        string command = token.ToUpperInvariant();
        if (answer(command) is { } reply)
        {
            if (command is "ZZTU1") _tuned = reply != Error;
            if (command is "ZZTU0") _tuned = false;
            if (reply.Length > 0) write(Encoding.ASCII.GetBytes(reply));
            return;
        }
        if (!Forward(token)) { write(Encoding.ASCII.GetBytes(Error)); return; }
        if (command is "TX" or "TX0" or "TX1" or "TX2" or "ZZTX1") _keyed = true;
        if (command is "RX" or "ZZTX0") _keyed = false;
    }

    private bool Forward(string token)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (Engine() is not { } engine) return false;
            try
            {
                engine.GetStream().Write(Encoding.ASCII.GetBytes(token + ";"));
                return true;
            }
            catch (Exception e) when (ProgramLink.IsGone(e))
            {
                // The engine restarted: once more on a new connection.
                Drop();
                _triedAt = long.MinValue / 2;
            }
        }
        return false;
    }

    private TcpClient? Engine()
    {
        if (_engine is { Connected: true } open) return open;
        Drop();
        if (Environment.TickCount64 - _triedAt < RetryMs) return null;
        _triedAt = Environment.TickCount64;
        if (enginePort() is not { } port) return null;
        try
        {
            var client = new TcpClient { NoDelay = true, SendTimeout = SendTimeoutMs };
            client.Connect(IPAddress.Loopback, port);
            _engine = client;
            new Thread(() => PumpBack(client)) { IsBackground = true, Name = "Panel CAT engine" }.Start();
            return client;
        }
        catch (Exception e) when (ProgramLink.IsGone(e)) { return null; }
    }

    // The engine's answers, and what it sends unasked after AI1.
    private void PumpBack(TcpClient engine)
    {
        var buffer = new byte[512];
        try
        {
            var stream = engine.GetStream();
            int n;
            while ((n = stream.Read(buffer, 0, buffer.Length)) > 0) write(buffer[..n]);
        }
        catch (Exception e) when (ProgramLink.IsGone(e)) { }
        engine.Dispose();
    }

    private void Drop()
    {
        _engine?.Dispose();
        _engine = null;
    }

    public void Dispose()
    {
        // The engine keeps a CAT program's transmit up when it hangs up.
        if (_keyed) Forward("RX");
        if (_tuned) unkeyTune();
        // Close politely, so the RX is read before the connection goes.
        try { _engine?.Client.Shutdown(SocketShutdown.Send); }
        catch (Exception e) when (ProgramLink.IsGone(e)) { }
        _engine = null;   // PumpBack disposes it when the engine closes its end
    }
}
