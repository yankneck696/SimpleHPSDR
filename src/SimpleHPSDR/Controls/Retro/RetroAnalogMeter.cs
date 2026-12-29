using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SimpleHPSDR.Controls.Retro;

/// <summary>What the needle shows on transmit, in the order of the METER
/// switch's positions. Ic and Vc are on the switch, but no radio here reports
/// them, so the needle rests.</summary>
public enum RetroMeterKind { Swr, Po, Alc, Comp, Ic, Vc }

/// <summary>
/// The retro view's needle meter, drawn in code: an amber-lit window with an
/// arc each for signal, SWR, power and compression, the ALC zone, and one red
/// needle. It is 173 x 84 panel units and scales to its box. It only shows
/// what its properties say.
/// </summary>
public sealed class RetroAnalogMeter : Control
{
    public static readonly StyledProperty<double> NeedleProperty =
        AvaloniaProperty.Register<RetroAnalogMeter, double>(nameof(Needle));
    public static readonly StyledProperty<bool> PowerOnProperty =
        AvaloniaProperty.Register<RetroAnalogMeter, bool>(nameof(PowerOn), true);
    public static readonly StyledProperty<bool> DimProperty =
        AvaloniaProperty.Register<RetroAnalogMeter, bool>(nameof(Dim));
    public static readonly StyledProperty<double> PowerFullScaleProperty =
        AvaloniaProperty.Register<RetroAnalogMeter, double>(nameof(PowerFullScale), 150.0);

    /// <summary>Where the needle points, 0 (left stop) to 1 (right stop).</summary>
    public double Needle { get => GetValue(NeedleProperty); set => SetValue(NeedleProperty, value); }
    /// <summary>Off: the lamp behind the scale is out.</summary>
    public bool PowerOn { get => GetValue(PowerOnProperty); set => SetValue(PowerOnProperty, value); }
    public bool Dim { get => GetValue(DimProperty); set => SetValue(DimProperty, value); }
    /// <summary>The watts at the right-hand end of the power arc.</summary>
    public double PowerFullScale { get => GetValue(PowerFullScaleProperty); set => SetValue(PowerFullScaleProperty, value); }

    public const double DesignWidth = 173, DesignHeight = 84;

    // ---- readings to needle positions, as printed on the arcs ----

    /// <summary>S9 (-73 dBm) is the middle; S0 the left stop, 60 dB over the right.</summary>
    public static double ForDbm(double dbm) =>
        double.IsNaN(dbm) ? 0 : Math.Clamp(dbm <= -73 ? 0.5 * (dbm + 127) / 54 : 0.5 + (dbm + 73) / 120, 0, 1);

    public static double ForWatts(double watts, double fullScaleWatts) =>
        fullScaleWatts > 0 && !double.IsNaN(watts) ? Math.Clamp(watts / fullScaleWatts, 0, 1) : 0;

    /// <summary>1 is the left stop, 1.5 a fifth, 2 a third, 3 the middle, infinity the right stop.</summary>
    public static double ForSwr(double swr)
    {
        if (double.IsNaN(swr) || swr <= 1) return 0;
        if (swr <= 1.5) return (swr - 1) * 0.4;
        if (swr <= 2) return 0.2 + (swr - 1.5) * 0.26;
        if (swr <= 3) return 0.33 + (swr - 2) * 0.17;
        return Math.Min(1, 0.5 + 0.5 * (1 - 3 / swr));
    }

    /// <summary>ALC gain reduction: 10 dB, where the app starts warning, is the end of the red zone.</summary>
    public static double ForAlc(double db) => double.IsNaN(db) ? 0 : Math.Clamp(db / AlcZoneDb * AlcZone, 0, 1);

    /// <summary>Compression, 0 to 30 dB.</summary>
    public static double ForComp(double db) => double.IsNaN(db) ? 0 : Math.Clamp(db / CompFullDb, 0, 1);

    private const double AlcZoneDb = 10, AlcZone = 0.4, CompFullDb = 30;

    static RetroAnalogMeter() =>
        AffectsRender<RetroAnalogMeter>(NeedleProperty, PowerOnProperty, DimProperty, PowerFullScaleProperty);

    private static readonly IBrush Frame = new SolidColorBrush(Color.Parse("#0b0a09"));
    private static readonly IBrush LitFace = RetroPaint.Vertical((0, "#3a2410"), (0.22, "#1d150e"), (1, "#0f0d0b"));
    private static readonly IBrush DarkFace = new SolidColorBrush(Color.Parse("#0f0e0d"));
    private static readonly IPen Lamp = new Pen(new SolidColorBrush(Color.Parse("#d88a3c")), 1);
    private static readonly IBrush Print = new SolidColorBrush(Color.Parse("#f3c79a"));
    private static readonly IBrush Red = new SolidColorBrush(Color.Parse("#ff4a38"));
    private static readonly IPen Arc = new Pen(Print, 0.9);
    private static readonly IPen RedArc = new Pen(Red, 1.1);
    private static readonly IPen Tick = new Pen(Print, 0.7);
    private static readonly IPen RedTick = new Pen(Red, 0.8);
    private static readonly IPen NeedleGlow = new Pen(new SolidColorBrush(Color.FromArgb(60, 255, 74, 56)), 2.6);
    private static readonly IPen NeedlePen = new Pen(Red, 1);

    // The needle's pivot is below the window; the arcs are circles round it.
    private const double PivotX = 86.5, PivotY = 111, Sweep = 40;
    private const double SignalR = 96, SwrR = 82, PowerR = 69, CompR = 56, AlcR = 49;

    protected override Size MeasureOverride(Size available) => new(DesignWidth, DesignHeight);

    public override void Render(DrawingContext ctx)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        using var _ = ctx.PushTransform(Matrix.CreateScale(Bounds.Width / DesignWidth, Bounds.Height / DesignHeight));
        ctx.DrawRectangle(Frame, null, new Rect(0, 0, DesignWidth, DesignHeight), 2, 2);
        var window = new Rect(4, 4, DesignWidth - 8, DesignHeight - 8);
        ctx.FillRectangle(PowerOn ? LitFace : DarkFace, window);

        using var clip = ctx.PushClip(window);
        using var dim = ctx.PushOpacity(!PowerOn ? 0.35 : Dim ? 0.55 : 1);
        if (PowerOn) ctx.DrawRectangle(null, Lamp, window.Deflate(0.5));
        RenderScales(ctx);

        double a = Angle(double.IsNaN(Needle) ? 0 : Math.Clamp(Needle, 0, 1));
        Point from = At(a, 30), to = At(a, SignalR + 4);
        ctx.DrawLine(NeedleGlow, from, to);
        ctx.DrawLine(NeedlePen, from, to);
    }

    private static double Angle(double fraction) => -Sweep + 2 * Sweep * fraction;

    private static Point At(double degrees, double radius)
    {
        var p = RetroPaint.Polar(degrees, radius);
        return new Point(PivotX + p.X, PivotY + p.Y);
    }

    private void RenderScales(DrawingContext ctx)
    {
        Curve(ctx, Arc, SignalR, 0, 0.5);
        Curve(ctx, RedArc, SignalR, 0.5, 1);
        for (int s = 1; s <= 9; s++) Mark(ctx, SignalR, ForDbm(-127 + s * 6), s % 2 == 1 ? 4 : 2.4, Tick);
        for (int db = 10; db <= 60; db += 10) Mark(ctx, SignalR, ForDbm(-73 + db), db % 20 == 0 ? 4 : 2.4, RedTick);
        foreach (int s in new[] { 1, 3, 5, 7, 9 }) Word(ctx, SignalR + 5.4, ForDbm(-127 + s * 6), s.ToString());
        Word(ctx, SignalR + 5.4, ForDbm(-53), "+20", Red);
        Word(ctx, SignalR + 5.4, ForDbm(-33), "+40", Red);
        Word(ctx, SignalR + 5.4, ForDbm(-13), "+60dB", Red);
        ArcName(ctx, SignalR, "S");

        Curve(ctx, Arc, SwrR, 0, 1);
        foreach (var (swr, text) in new[] { (1.0, "1"), (1.5, "1.5"), (2, "2"), (3, "3") })
        {
            Mark(ctx, SwrR, ForSwr(swr), 3, Tick);
            Word(ctx, SwrR + 4.2, ForSwr(swr), text);
        }
        Mark(ctx, SwrR, 1, 3, Tick);
        Word(ctx, SwrR + 4.2, 1, "∞");
        ArcName(ctx, SwrR, "SWR");

        double full = PowerFullScale;
        Curve(ctx, Arc, PowerR, 0, 1);
        for (int i = 0; i <= 12; i++) Mark(ctx, PowerR, i / 12.0, i % 4 == 0 ? 3 : 1.8, Tick);
        foreach (int i in new[] { 0, 1, 2, 3 }) Word(ctx, PowerR + 4.2, i / 3.0, Watts(full * i / 3) + (i == 3 ? "W" : ""));
        ArcName(ctx, PowerR, "Po");

        Curve(ctx, Arc, CompR, 0, 1);
        foreach (int db in new[] { 0, 10, 20, 30 })
        {
            Mark(ctx, CompR, ForComp(db), 2.6, Tick);
            Word(ctx, CompR + 3.8, ForComp(db), db + (db == 30 ? "dB" : ""));
        }
        ArcName(ctx, CompR, "COMP");

        Curve(ctx, RedArc, AlcR, 0, AlcZone);
        Mark(ctx, AlcR, AlcZone, 2.4, RedTick);
        Word(ctx, AlcR - 5.5, 0.2, "ALC", Red);
    }

    private static string Watts(double w) => w >= 10 ? Math.Round(w).ToString("0")
        : w.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    private static void Curve(DrawingContext ctx, IPen pen, double r, double from, double to)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(At(Angle(from), r), false);
            c.ArcTo(At(Angle(to), r), new Size(r, r), 0, false, SweepDirection.Clockwise);
            c.EndFigure(false);
        }
        ctx.DrawGeometry(null, pen, g);
    }

    private static void Mark(DrawingContext ctx, double r, double fraction, double length, IPen pen) =>
        ctx.DrawLine(pen, At(Angle(fraction), r), At(Angle(fraction), r + length));

    private static void Word(DrawingContext ctx, double r, double fraction, string text, IBrush? brush = null)
    {
        var p = At(Angle(fraction), r);
        RetroPaint.Label(ctx, text, p.X, p.Y, 4.6, brush ?? Print);
    }

    // The arc's name, just off its left-hand end.
    private static void ArcName(DrawingContext ctx, double r, string text)
    {
        var p = At(-Sweep, r);
        RetroPaint.Label(ctx, text, p.X - 4, p.Y + 3, 4.6, Print, anchor: 1);
    }
}
