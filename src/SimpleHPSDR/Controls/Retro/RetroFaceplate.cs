using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SimpleHPSDR.Controls.Retro;

/// <summary>
/// The retro panel's metal, drawn in code behind the controls: the cabinet
/// edge, the brushed bezel round the meter and display with the bronze strip
/// under it, the grooves between the groups, and the PHONES and MICROPHONE
/// sockets. It is the full 1100 x 385 panel and takes no input.
/// </summary>
public sealed class RetroFaceplate : Control
{
    public const double PanelWidth = 1100, PanelHeight = 385;

    public static readonly StyledProperty<string?> BadgeTextProperty =
        AvaloniaProperty.Register<RetroFaceplate, string?>(nameof(BadgeText), "SimpleHPSDR");

    /// <summary>The name at the left of the bronze strip.</summary>
    public string? BadgeText { get => GetValue(BadgeTextProperty); set => SetValue(BadgeTextProperty, value); }

    static RetroFaceplate()
    {
        AffectsRender<RetroFaceplate>(BadgeTextProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<RetroFaceplate>(false);
    }

    private static IBrush Solid(string hex) => new SolidColorBrush(Color.Parse(hex));

    private static readonly IBrush Cabinet = Solid("#0b0a0a");
    private static readonly IBrush Body = RetroPaint.Vertical((0, "#3a3733"), (0.5, "#2b2926"), (1, "#1f1d1b"));
    private static readonly IBrush Groove = Solid("#100f0e");
    private static readonly IBrush GrooveLight = Solid("#4b4742");
    private static readonly IBrush Bezel = RetroPaint.Vertical((0, "#9b9893"), (0.5, "#7b7873"), (1, "#8d8a85"));
    private static readonly IPen Brushed = new Pen(new SolidColorBrush(Color.FromArgb(46, 0, 0, 0)), 0.5);
    private static readonly IBrush Strip = RetroPaint.Vertical((0, "#7d7252"), (0.5, "#6a6045"), (1, "#5a5139"));
    private static readonly IBrush StripLight = Solid("#e4ded0");
    private static readonly IBrush StripInk = Solid("#f3ead2");
    private static readonly IBrush Recess = Solid("#181615");
    private static readonly IPen SocketRim = new Pen(Solid("#6a6661"), 1.8);
    private static readonly IPen HoleRim = new Pen(Solid("#2c2a28"), 1);
    private static readonly IBrush MicShell = RetroPaint.Diagonal((0, "#d5d2cd"), (1, "#77736e"));
    private static readonly IPen MicRim = new Pen(Solid("#0b0a0a"), 1.5);
    private static readonly IBrush MicFace = Solid("#141312");
    private static readonly IBrush MicPin = Solid("#c8a54a");

    protected override Size MeasureOverride(Size available) => new(PanelWidth, PanelHeight);

    public override void Render(DrawingContext ctx)
    {
        double sx = Bounds.Width / PanelWidth, sy = Bounds.Height / PanelHeight;
        if (sx <= 0 || sy <= 0) return;
        using var _ = ctx.PushTransform(Matrix.CreateScale(sx, sy));

        ctx.DrawRectangle(Cabinet, null, new Rect(2, 4, 1096, 381), 5, 5);
        ctx.DrawRectangle(Body, null, new Rect(5, 7, 1090, 375), 3, 3);

        // The brushed bezel and the strip under it.
        var bezel = new Rect(212, 7, 690, 107);
        ctx.FillRectangle(Bezel, bezel);
        for (double y = 8.5; y < 114; y += 2) ctx.DrawLine(Brushed, new Point(212, y), new Point(902, y));
        ctx.FillRectangle(StripLight, new Rect(212, 114, 690, 1.4));
        ctx.FillRectangle(Strip, new Rect(212, 115.4, 690, 22.6));
        if (!string.IsNullOrEmpty(BadgeText))
            RetroPaint.Label(ctx, BadgeText, 236, 131, 11.5, StripInk, anchor: -1, spacing: 0.7);
        RetroPaint.Label(ctx, "HF TRANSCEIVER", 880, 130.4, 8.6, StripInk, anchor: 1, spacing: 0.5);

        // Grooves between the groups of controls: dark, with light on one side.
        foreach (var (x, y, h) in new[] { (210.0, 9.0, 129.0), (902, 9, 371), (464, 141, 239), (522, 141, 239), (730, 141, 239) })
        {
            ctx.FillRectangle(Groove, new Rect(x, y, 1.6, h));
            ctx.FillRectangle(GrooveLight, new Rect(x + 1.6, y, 0.6, h));
        }
        foreach (var (x, y, w) in new[] { (5.0, 138.0, 897.0), (732, 190, 170), (732, 225, 170) })
        {
            ctx.FillRectangle(Groove, new Rect(x, y, w, 1.6));
            ctx.FillRectangle(GrooveLight, new Rect(x, y + 1.6, w, 0.6));
        }
        // The recess the mode keys sit in.
        ctx.DrawRectangle(Recess, null, new Rect(468, 145, 51, 231), 2, 2);

        // PHONES.
        ctx.DrawEllipse(Cabinet, SocketRim, new Point(57, 264), 10, 10);
        ctx.DrawEllipse(Brushes.Black, HoleRim, new Point(57, 264), 5, 5);

        // MICROPHONE: a metal ring, the insulator and eight pins.
        ctx.DrawEllipse(MicShell, MicRim, new Point(57, 331), 21, 21);
        ctx.DrawEllipse(MicFace, null, new Point(57, 331), 16, 16);
        for (int i = 0; i < 7; i++)
        {
            double a = i * Math.PI * 2 / 7;
            ctx.DrawEllipse(MicPin, null, new Point(57 + Math.Cos(a) * 10, 331 + Math.Sin(a) * 10), 1.8, 1.8);
        }
        ctx.DrawEllipse(MicPin, null, new Point(57, 331), 1.8, 1.8);
    }
}
