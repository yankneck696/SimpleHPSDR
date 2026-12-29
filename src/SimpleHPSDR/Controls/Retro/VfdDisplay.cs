using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SimpleHPSDR.Controls.Retro;

/// <summary>
/// The retro view's two-colour fluorescent display, drawn in code: the
/// frequency to 10 Hz, the RIT/⊿TX offset and the memory number in
/// seven-segment digits, with the modes above and the status words below. It
/// is 342 x 84 panel units and scales to whatever box it is given. It only
/// shows what its properties say; it knows nothing of the radio or the view model.
/// </summary>
public sealed class VfdDisplay : Control
{
    public static readonly StyledProperty<bool> PowerOnProperty = AvaloniaProperty.Register<VfdDisplay, bool>(nameof(PowerOn), true);
    public static readonly StyledProperty<bool> DimProperty = AvaloniaProperty.Register<VfdDisplay, bool>(nameof(Dim));
    public static readonly StyledProperty<long> MainHzProperty = AvaloniaProperty.Register<VfdDisplay, long>(nameof(MainHz));
    public static readonly StyledProperty<int> SelectedDigitProperty = AvaloniaProperty.Register<VfdDisplay, int>(nameof(SelectedDigit));
    public static readonly StyledProperty<string?> EntryTextProperty = AvaloniaProperty.Register<VfdDisplay, string?>(nameof(EntryText));
    public static readonly StyledProperty<int> OffsetHzProperty = AvaloniaProperty.Register<VfdDisplay, int>(nameof(OffsetHz));
    public static readonly StyledProperty<int> MemoryNumberProperty = AvaloniaProperty.Register<VfdDisplay, int>(nameof(MemoryNumber), 1);
    public static readonly StyledProperty<string?> ModeProperty = AvaloniaProperty.Register<VfdDisplay, string?>(nameof(Mode));
    public static readonly StyledProperty<string?> VfoProperty = AvaloniaProperty.Register<VfdDisplay, string?>(nameof(Vfo), "A");
    public static readonly StyledProperty<bool> MemoProperty = AvaloniaProperty.Register<VfdDisplay, bool>(nameof(Memo));
    public static readonly StyledProperty<bool> RitProperty = AvaloniaProperty.Register<VfdDisplay, bool>(nameof(Rit));
    public static readonly StyledProperty<bool> XitProperty = AvaloniaProperty.Register<VfdDisplay, bool>(nameof(Xit));
    public static readonly StyledProperty<bool> ToneProperty = AvaloniaProperty.Register<VfdDisplay, bool>(nameof(Tone));
    public static readonly StyledProperty<bool> NarrowProperty = AvaloniaProperty.Register<VfdDisplay, bool>(nameof(Narrow));
    public static readonly StyledProperty<bool> GeneProperty = AvaloniaProperty.Register<VfdDisplay, bool>(nameof(Gene));
    public static readonly StyledProperty<bool> SplitProperty = AvaloniaProperty.Register<VfdDisplay, bool>(nameof(Split));

    /// <summary>Off: the glass is dark, as with the radio switched off.</summary>
    public bool PowerOn { get => GetValue(PowerOnProperty); set => SetValue(PowerOnProperty, value); }
    /// <summary>Everything lit at half brightness.</summary>
    public bool Dim { get => GetValue(DimProperty); set => SetValue(DimProperty, value); }
    /// <summary>The big frequency, shown to 10 Hz.</summary>
    public long MainHz { get => GetValue(MainHzProperty); set => SetValue(MainHzProperty, value); }
    /// <summary>The digit the dial changes, marked underneath: 10 Hz is 1, 10 MHz is 7, 0 none.</summary>
    public int SelectedDigit { get => GetValue(SelectedDigitProperty); set => SetValue(SelectedDigitProperty, value); }
    /// <summary>While not null, the digits keyed in so far take the big frequency's place.</summary>
    public string? EntryText { get => GetValue(EntryTextProperty); set => SetValue(EntryTextProperty, value); }
    /// <summary>The RIT or ⊿TX offset beside the big frequency.</summary>
    public int OffsetHz { get => GetValue(OffsetHzProperty); set => SetValue(OffsetHzProperty, value); }
    /// <summary>The memory selected, 1 up, in red at the right.</summary>
    public int MemoryNumber { get => GetValue(MemoryNumberProperty); set => SetValue(MemoryNumberProperty, value); }
    /// <summary>Which mode name is lit: "LSB", "USB", "CW", "RTTY", "AM" or "FM".</summary>
    public string? Mode { get => GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    /// <summary>Which VFO is lit: "A" or "B".</summary>
    public string? Vfo { get => GetValue(VfoProperty); set => SetValue(VfoProperty, value); }
    /// <summary>Memory mode: MEMO is lit instead of a VFO.</summary>
    public bool Memo { get => GetValue(MemoProperty); set => SetValue(MemoProperty, value); }
    public bool Rit { get => GetValue(RitProperty); set => SetValue(RitProperty, value); }
    /// <summary>⊿TX.</summary>
    public bool Xit { get => GetValue(XitProperty); set => SetValue(XitProperty, value); }
    /// <summary>The FM subaudible tone is on.</summary>
    public bool Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    /// <summary>A filter narrower than the mode's usual one.</summary>
    public bool Narrow { get => GetValue(NarrowProperty); set => SetValue(NarrowProperty, value); }
    /// <summary>General coverage: the frequency is outside the amateur bands.</summary>
    public bool Gene { get => GetValue(GeneProperty); set => SetValue(GeneProperty, value); }
    public bool Split { get => GetValue(SplitProperty); set => SetValue(SplitProperty, value); }

    /// <summary>The display's size in panel units.</summary>
    public const double DesignWidth = 342, DesignHeight = 84;

    static VfdDisplay() =>
        AffectsRender<VfdDisplay>(PowerOnProperty, DimProperty, MainHzProperty, SelectedDigitProperty, EntryTextProperty, OffsetHzProperty,
            MemoryNumberProperty, ModeProperty, VfoProperty, MemoProperty, RitProperty, XitProperty,
            ToneProperty, NarrowProperty, GeneProperty, SplitProperty);

    private static readonly Color Vfd = Color.Parse("#e6f4ff"), Red = Color.Parse("#ff3d2e");
    private static readonly IBrush VfdBrush = new SolidColorBrush(Vfd);
    private static readonly IBrush RedBrush = new SolidColorBrush(Red);
    private static readonly IBrush Unlit = new SolidColorBrush(Color.Parse("#2a1918"));       // a word that is off
    private static readonly IBrush SegmentOff = new SolidColorBrush(Color.Parse("#1f1414"));  // a digit segment that is off
    private static readonly IBrush Surround = new SolidColorBrush(Color.Parse("#0a0808"));
    private static readonly IBrush Glass = RetroPaint.Vertical((0, "#1c1212"), (0.15, "#0d0808"), (1, "#100a0a"));
    private static readonly IPen Sheen = new Pen(new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)), 0.5);

    protected override Size MeasureOverride(Size available) => new(DesignWidth, DesignHeight);

    public override void Render(DrawingContext ctx)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        double k = Math.Min(Bounds.Width / DesignWidth, Bounds.Height / DesignHeight);
        using var _ = ctx.PushTransform(Matrix.CreateScale(k, k));

        ctx.DrawRectangle(Surround, null, new Rect(0, 0, DesignWidth, DesignHeight), 2, 2);
        ctx.FillRectangle(Glass, new Rect(3, 3, DesignWidth - 6, DesignHeight - 6));
        ctx.DrawLine(Sheen, new Point(5, 3.6), new Point(DesignWidth - 5, 3.6));
        if (!PowerOn) return;

        using var dim = ctx.PushOpacity(Dim ? 0.5 : 1);
        string? mode = Mode;
        double x = 28;
        foreach (string name in new[] { "LSB", "USB", "CW", "RTTY", "AM", "FM" })
        {
            Word(ctx, name, x, 19, mode == name, VfdBrush);
            x += 27;
        }
        Word(ctx, "RIT", 226, 19, Rit, VfdBrush);
        Word(ctx, "⊿TX", 253, 19, Xit, VfdBrush);

        string? entry = EntryText;
        string main = entry is null ? Frequency(MainHz) : Entry(entry);
        Seven(ctx, MainX, MainY, MainW, MainH, main, Vfd);
        if (entry is null) MarkDigit(ctx, main, SelectedDigit);
        Seven(ctx, 213, 34, 12, 24, Offset(OffsetHz), Vfd);
        Seven(ctx, 296, 34, 12, 24, Math.Clamp(MemoryNumber, 0, 99).ToString("00"), Red);

        Word(ctx, "TONE", 68, 76, Tone, VfdBrush);
        Word(ctx, "NARROW", 104, 76, Narrow, VfdBrush);
        Word(ctx, "GENE", 142, 76, Gene, VfdBrush);
        Word(ctx, "SPLIT", 172, 76, Split, RedBrush);
        Word(ctx, "MEMO", 215, 76, Memo, RedBrush);
        string? vfo = Memo ? null : Vfo;
        Word(ctx, "VFO A", 260, 76, vfo == "A", RedBrush);
        Word(ctx, "VFO B", 304, 76, vfo == "B", RedBrush);
    }

    private const double MainX = 14, MainY = 26, MainW = 18.5, MainH = 35;

    // A bright bar under the digit TS has selected, counting from the right-hand end.
    private static void MarkDigit(DrawingContext ctx, string text, int digit)
    {
        int place = text.Count(c => c != '.');
        if (digit < 1 || digit > place) return;
        double x = MainX;
        foreach (char c in text)
        {
            if (c == '.') { x += PointPitch * MainW; continue; }
            if (place-- == digit) break;
            x += DigitPitch * MainW;
        }
        var bar = new Rect(x, MainY + MainH + 2, MainW, 2.4);
        ctx.DrawRectangle(new SolidColorBrush(Red, 0.25), null, bar.Inflate(1.4), 2, 2);
        ctx.DrawRectangle(RedBrush, null, bar, 1, 1);
    }

    private static void Word(DrawingContext ctx, string text, double x, double baseline, bool on, IBrush lit) =>
        RetroPaint.Label(ctx, text, x, baseline, 7.4, on ? lit : Unlit);

    // Seven digits and two points, so 100 MHz and up drops the point's place, not a digit.
    private static string Frequency(long hz)
    {
        hz = Math.Max(0, hz);
        return $"{hz / 1_000_000}.{hz % 1_000_000 / 1000:000}.{hz % 1000 / 10:00}".PadLeft(9);
    }

    // What has been keyed, against the right-hand end. A point takes no digit's place.
    private static string Entry(string typed)
    {
        if (typed.Length == 0) typed = "-";
        int digits = typed.Count(c => c != '.');
        return digits > 7 ? typed[^7..] : new string(' ', 7 - digits) + typed;
    }

    // kHz: to 10 Hz below 10 kHz, to 100 Hz above.
    private static string Offset(int hz)
    {
        double khz = Math.Abs(hz) / 1000.0;
        return (hz < 0 ? "-" : " ") + khz.ToString(khz < 9.995 ? "0.00" : "00.0", System.Globalization.CultureInfo.InvariantCulture);
    }

    // ---- seven-segment digits ----

    private const double Thickness = 0.17, DigitPitch = 1.36, PointPitch = Thickness * 2.1;   // parts of a digit's width

    // Segments: a top, b upper right, c lower right, d bottom, e lower left, f upper left, g middle.
    private static string Segments(char ch) => ch switch
    {
        '0' => "abcdef", '1' => "bc", '2' => "abged", '3' => "abgcd", '4' => "fgbc", '5' => "afgcd",
        '6' => "afgedc", '7' => "abc", '8' => "abcdefg", '9' => "abcdfg", '-' => "g", _ => "",
    };

    /// <summary>
    /// Draws <paramref name="text"/> (digits, '-', ' ' and '.') as slanted
    /// seven-segment digits, each w by h, starting at (x, y). Segments that
    /// are off show faintly, as they do behind the glass.
    /// </summary>
    private static void Seven(DrawingContext ctx, double x, double y, double w, double h, string text, Color color)
    {
        double t = w * Thickness;             // segment thickness
        var on = new StreamGeometry();
        var off = new StreamGeometry();
        using (var lit = on.Open())
        using (var dark = off.Open())
        {
            foreach (char ch in text)
            {
                if (ch == '.')
                {
                    Box(lit, x - t * 0.5, y + h - t * 1.1, t * 1.1, t * 1.1);
                    x += w * PointPitch;
                    continue;
                }
                string s = Segments(ch);
                double l = x + t / 2, r = x + w - t / 2;                  // the two columns' centre lines
                double top = y + t / 2, mid = y + h / 2, bot = y + h - t / 2;
                Bar(s.Contains('a') ? lit : dark, l, top, r, top, t);
                Bar(s.Contains('g') ? lit : dark, l, mid, r, mid, t);
                Bar(s.Contains('d') ? lit : dark, l, bot, r, bot, t);
                Bar(s.Contains('f') ? lit : dark, l, top, l, mid, t);
                Bar(s.Contains('b') ? lit : dark, r, top, r, mid, t);
                Bar(s.Contains('e') ? lit : dark, l, mid, l, bot, t);
                Bar(s.Contains('c') ? lit : dark, r, mid, r, bot, t);
                x += w * DigitPitch;
            }
        }
        // Lean the digits 7 degrees, pivoting on their bottom edge.
        const double lean = 0.123;
        using var _ = ctx.PushTransform(new Matrix(1, 0, -lean, 1, lean * (y + h), 0));
        ctx.DrawGeometry(SegmentOff, null, off);
        // The glow of a lit segment: two soft outlines under the segment itself.
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, 0.09), t * 1.5, lineJoin: PenLineJoin.Round), on);
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, 0.2), t * 0.6, lineJoin: PenLineJoin.Round), on);
        ctx.DrawGeometry(new SolidColorBrush(color), null, on);
    }

    // One segment: a bar between two points with pointed ends, a little
    // short of each so neighbouring segments don't touch.
    private static void Bar(StreamGeometryContext g, double x0, double y0, double x1, double y1, double t)
    {
        double gap = t * 0.14, half = t / 2;
        if (y0 == y1)
        {
            x0 += gap; x1 -= gap;
            g.BeginFigure(new Point(x0, y0), true);
            g.LineTo(new Point(x0 + half, y0 - half));
            g.LineTo(new Point(x1 - half, y0 - half));
            g.LineTo(new Point(x1, y0));
            g.LineTo(new Point(x1 - half, y0 + half));
            g.LineTo(new Point(x0 + half, y0 + half));
        }
        else
        {
            y0 += gap; y1 -= gap;
            g.BeginFigure(new Point(x0, y0), true);
            g.LineTo(new Point(x0 + half, y0 + half));
            g.LineTo(new Point(x0 + half, y1 - half));
            g.LineTo(new Point(x0, y1));
            g.LineTo(new Point(x0 - half, y1 - half));
            g.LineTo(new Point(x0 - half, y0 + half));
        }
        g.EndFigure(true);
    }

    private static void Box(StreamGeometryContext g, double x, double y, double w, double h)
    {
        g.BeginFigure(new Point(x, y), true);
        g.LineTo(new Point(x + w, y));
        g.LineTo(new Point(x + w, y + h));
        g.LineTo(new Point(x, y + h));
        g.EndFigure(true);
    }
}
