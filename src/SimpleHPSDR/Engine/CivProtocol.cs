namespace SimpleHPSDR.Engine;

/// <summary>What a CI-V program can ask of the radio. Setters return false for "NG".</summary>
public interface ICivRig
{
    bool Ready { get; }
    long FrequencyHz { get; }
    /// <summary>The mode as CI-V numbers it: 0 LSB, 1 USB, 2 AM, 3 CW, 4 RTTY, 5 FM.</summary>
    byte Mode { get; }
    (long Low, long High) BandEdges { get; }
    bool SetFrequency(long hz);
    bool SetMode(byte mode);
    bool SetNarrow(bool narrow);
    bool VfoMode();
    bool SelectVfo(bool b);
    bool EqualizeVfos();
    bool ExchangeVfos();
    bool MemoryMode();
    bool SelectMemory(int number);
    bool WriteMemory();
    bool MemoryToVfo();
    bool ClearMemory();
    bool Scan(bool on);
    bool Split(bool on);
}

/// <summary>
/// Icom CI-V as an IC-765 answers it: address 2C, five-byte frequencies, one
/// mode byte, commands 00 to 0B, 0E and 0F. Frames are FE FE to from command
/// data FD; the answers are data, FB (OK) or FA (NG). No I/O here:
/// ProgramLink carries the bytes.
/// </summary>
public static class CivProtocol
{
    public const byte DefaultAddress = 0x2C, Preamble = 0xFE, End = 0xFD, Ok = 0xFB, Ng = 0xFA, Jammer = 0xFC;
    private const int MaxFrame = 64;

    /// <summary>The answer to one frame, or null when there is none: it is for
    /// another station, from this one, or a broadcast. Never throws on bad data.</summary>
    public static byte[]? Handle(ReadOnlySpan<byte> frame, byte address, ICivRig rig)
    {
        if (frame.Length < 6 || frame[0] != Preamble || frame[1] != Preamble || frame[^1] != End) return null;
        byte to = frame[2], from = frame[3], command = frame[4];
        if (from == address) return null;                      // our own, echoed by the bus
        var data = frame[5..^1];
        if (to == 0)
        {
            // Transceive: another radio's new frequency or mode. Nobody answers.
            if (command is 0x00 or 0x01 && rig.Ready) Run(command, data, rig);
            return null;
        }
        if (to != address) return null;
        byte[]? body = null;
        bool ok = false;
        if (rig.Ready)
        {
            body = (command, data.Length) switch
            {
                (0x02, 0) => [0x02, .. Bcd(rig.BandEdges.Low), 0x2D, .. Bcd(rig.BandEdges.High)],
                (0x03, 0) => [0x03, .. Bcd(rig.FrequencyHz)],
                (0x04, 0) => [0x04, rig.Mode],
                _ => null,
            };
            ok = body is null && Run(command, data, rig);
        }
        return Frame(from, address, body ?? [ok ? Ok : Ng]);
    }

    private static bool Run(byte command, ReadOnlySpan<byte> data, ICivRig rig)
    {
        switch (command)
        {
            case 0x00 or 0x05:
                return FromBcd(data) is { } hz && rig.SetFrequency(hz);
            case 0x01 or 0x06:
                // Some programs add a filter byte, 1 for normal and 2 for narrow.
                if (data.Length is < 1 or > 2 || data[0] > 5 || (data.Length == 2 && data[1] is 0 or > 3)) return false;
                return rig.SetMode(data[0]) && (data.Length == 1 || rig.SetNarrow(data[1] >= 2));
            case 0x07:
                if (data.Length == 0) return rig.VfoMode();
                return data.Length == 1 && data[0] switch
                {
                    0x00 => rig.SelectVfo(false),
                    0x01 => rig.SelectVfo(true),
                    0xA0 => rig.EqualizeVfos(),
                    0xB0 => rig.ExchangeVfos(),
                    _ => false,
                };
            case 0x08:
                if (data.Length == 0) return rig.MemoryMode();
                return data.Length <= 2 && Number(data) is { } n && rig.SelectMemory(n);
            case 0x09: return data.Length == 0 && rig.WriteMemory();
            case 0x0A: return data.Length == 0 && rig.MemoryToVfo();
            case 0x0B: return data.Length == 0 && rig.ClearMemory();
            case 0x0E: return data.Length == 1 && data[0] <= 1 && rig.Scan(data[0] == 1);
            case 0x0F: return data.Length == 1 && data[0] <= 1 && rig.Split(data[0] == 1);
            default: return false;
        }
    }

    public static byte[] Frame(byte to, byte from, ReadOnlySpan<byte> body) => [Preamble, Preamble, to, from, .. body, End];

    /// <summary>Broadcast a new frequency or mode to whoever listens (CI-V transceive).</summary>
    public static byte[] AnnounceFrequency(byte address, long hz) => Frame(0, address, [0x00, .. Bcd(hz)]);
    public static byte[] AnnounceMode(byte address, byte mode) => Frame(0, address, [0x01, mode]);

    /// <summary>Hz as five BCD bytes, the 10 Hz and 1 Hz digits first.</summary>
    public static byte[] Bcd(long hz)
    {
        var b = new byte[5];
        hz = Math.Clamp(hz, 0, 9_999_999_999);
        for (int i = 0; i < 5; i++, hz /= 100) b[i] = (byte)((hz / 10 % 10 << 4) | (hz % 10));
        return b;
    }

    /// <summary>Four bytes (as an IC-735 is sent) or five; null if any isn't BCD.</summary>
    public static long? FromBcd(ReadOnlySpan<byte> data)
    {
        if (data.Length is not (4 or 5)) return null;
        long hz = 0;
        for (int i = data.Length - 1; i >= 0; i--)
        {
            if (Two(data[i]) is not { } two) return null;
            hz = hz * 100 + two;
        }
        return hz;
    }

    private static int? Number(ReadOnlySpan<byte> data)
    {
        int n = 0;
        foreach (byte b in data)
        {
            if (Two(b) is not { } two) return null;
            n = n * 100 + two;
        }
        return n;
    }

    private static int? Two(byte b) => b >> 4 <= 9 && (b & 15) <= 9 ? (b >> 4) * 10 + (b & 15) : null;

    /// <summary>Cuts a stream of bytes into whole frames, dropping noise and
    /// anything a collision (FC) spoiled.</summary>
    public sealed class Reader
    {
        private readonly List<byte> _frame = [];

        public List<byte[]> Add(ReadOnlySpan<byte> bytes)
        {
            var whole = new List<byte[]>();
            foreach (byte b in bytes)
            {
                if (b == Preamble)
                {
                    // Two start a frame; more are padding. One inside a frame starts another.
                    if (_frame.Count > 2) _frame.Clear();
                    if (_frame.Count < 2) _frame.Add(b);
                    continue;
                }
                if (_frame.Count < 2 || b == Jammer || _frame.Count >= MaxFrame) { _frame.Clear(); continue; }
                _frame.Add(b);
                if (b != End) continue;
                whole.Add([.. _frame]);
                _frame.Clear();
            }
            return whole;
        }
    }
}
