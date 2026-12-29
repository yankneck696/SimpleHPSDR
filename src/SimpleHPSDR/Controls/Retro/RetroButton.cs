using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace SimpleHPSDR.Controls.Retro;

public enum RetroButtonSymbol { None, Up, Down }

public enum RetroKeyLook
{
    /// <summary>A dark key with its LED, if any, in the middle of its top edge.</summary>
    Key,
    /// <summary>A bronze key: an LED at its left end; a <see cref="RetroButton.SubLabel"/>
    /// goes at the left and the label in a box at the right (the band keys).</summary>
    Bronze,
    /// <summary>The same in a brighter gold (the point, ENT and DATA keys).</summary>
    Gold,
    /// <summary>A black push switch that stays in while <see cref="RetroButton.Lit"/>, with a bright line across it.</summary>
    Latch,
    /// <summary>A lever: up while <see cref="RetroButton.Lit"/>, down otherwise (TRANSMIT/RECEIVE).</summary>
    Lever,
}

/// <summary>
/// A front-panel key for the retro view, drawn in code: a dark key with an
/// optional LED bar at its top edge. The control's box is the key; the
/// <see cref="TopLabel"/> is lettering on the panel just above it, drawn
/// outside the box. A click runs <see cref="Command"/> and raises
/// <see cref="Click"/>; <see cref="Pressed"/> and <see cref="Released"/> are
/// for keys that act while held (TF-SET).
/// </summary>
public sealed class RetroButton : Control
{
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<RetroButton, string?>(nameof(Label));
    public static readonly StyledProperty<string?> SubLabelProperty =
        AvaloniaProperty.Register<RetroButton, string?>(nameof(SubLabel));
    public static readonly StyledProperty<string?> TopLabelProperty =
        AvaloniaProperty.Register<RetroButton, string?>(nameof(TopLabel));
    public static readonly StyledProperty<double> LabelSizeProperty =
        AvaloniaProperty.Register<RetroButton, double>(nameof(LabelSize), 5.8);
    public static readonly StyledProperty<double> TopLabelSizeProperty =
        AvaloniaProperty.Register<RetroButton, double>(nameof(TopLabelSize), 5);
    public static readonly StyledProperty<RetroButtonSymbol> SymbolProperty =
        AvaloniaProperty.Register<RetroButton, RetroButtonSymbol>(nameof(Symbol));
    public static readonly StyledProperty<bool> HasLedProperty =
        AvaloniaProperty.Register<RetroButton, bool>(nameof(HasLed));
    public static readonly StyledProperty<bool> LitProperty =
        AvaloniaProperty.Register<RetroButton, bool>(nameof(Lit));
    public static readonly StyledProperty<Color> LedColorProperty =
        AvaloniaProperty.Register<RetroButton, Color>(nameof(LedColor), RetroPaint.LedGreen);
    public static readonly StyledProperty<IBrush?> FaceProperty =
        AvaloniaProperty.Register<RetroButton, IBrush?>(nameof(Face));
    public static readonly StyledProperty<bool> LightProperty =
        AvaloniaProperty.Register<RetroButton, bool>(nameof(Light));
    public static readonly StyledProperty<RetroKeyLook> LookProperty =
        AvaloniaProperty.Register<RetroButton, RetroKeyLook>(nameof(Look));
    public static readonly StyledProperty<IBrush?> TopLabelBrushProperty =
        AvaloniaProperty.Register<RetroButton, IBrush?>(nameof(TopLabelBrush));
    public static readonly StyledProperty<ICommand?> CommandProperty =
        AvaloniaProperty.Register<RetroButton, ICommand?>(nameof(Command));
    public static readonly StyledProperty<object?> CommandParameterProperty =
        AvaloniaProperty.Register<RetroButton, object?>(nameof(CommandParameter));

    /// <summary>Lettering on the key.</summary>
    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    /// <summary>Small lettering above <see cref="Label"/> on the key: a band key's "1.8" over its "1".</summary>
    public string? SubLabel { get => GetValue(SubLabelProperty); set => SetValue(SubLabelProperty, value); }
    /// <summary>Lettering on the panel above the key.</summary>
    public string? TopLabel { get => GetValue(TopLabelProperty); set => SetValue(TopLabelProperty, value); }
    public double LabelSize { get => GetValue(LabelSizeProperty); set => SetValue(LabelSizeProperty, value); }
    public double TopLabelSize { get => GetValue(TopLabelSizeProperty); set => SetValue(TopLabelSizeProperty, value); }
    /// <summary>An arrowhead on the key in place of lettering (the 1 MHz keys).</summary>
    public RetroButtonSymbol Symbol { get => GetValue(SymbolProperty); set => SetValue(SymbolProperty, value); }
    /// <summary>Whether the key has an LED bar at all. It is dark until <see cref="Lit"/>.</summary>
    public bool HasLed { get => GetValue(HasLedProperty); set => SetValue(HasLedProperty, value); }
    public bool Lit { get => GetValue(LitProperty); set => SetValue(LitProperty, value); }
    public Color LedColor { get => GetValue(LedColorProperty); set => SetValue(LedColorProperty, value); }
    /// <summary>The key's own colour; the usual dark grey when not set.</summary>
    public IBrush? Face { get => GetValue(FaceProperty); set => SetValue(FaceProperty, value); }
    /// <summary>One of the radio's light grey keys, with dark lettering (the
    /// memory, 1 MHz, CLR and ENT keys); the rest are dark with light lettering.</summary>
    public bool Light { get => GetValue(LightProperty); set => SetValue(LightProperty, value); }
    public RetroKeyLook Look { get => GetValue(LookProperty); set => SetValue(LookProperty, value); }
    /// <summary>The colour of <see cref="TopLabel"/>; the panel's usual lettering when not set.</summary>
    public IBrush? TopLabelBrush { get => GetValue(TopLabelBrushProperty); set => SetValue(TopLabelBrushProperty, value); }
    public ICommand? Command { get => GetValue(CommandProperty); set => SetValue(CommandProperty, value); }
    public object? CommandParameter { get => GetValue(CommandParameterProperty); set => SetValue(CommandParameterProperty, value); }

    /// <summary>The key went down (pointer or Space/Enter).</summary>
    public event EventHandler? Pressed;
    /// <summary>The key came up, wherever the pointer was by then.</summary>
    public event EventHandler? Released;
    /// <summary>The key was pressed and let go over the key.</summary>
    public event EventHandler? Click;

    static RetroButton()
    {
        AffectsRender<RetroButton>(LabelProperty, SubLabelProperty, TopLabelProperty, LabelSizeProperty,
            TopLabelSizeProperty, SymbolProperty, HasLedProperty, LitProperty, LedColorProperty, FaceProperty, LightProperty,
            LookProperty, TopLabelBrushProperty,
            IsFocusedProperty, IsEffectivelyEnabledProperty);
        FocusableProperty.OverrideDefaultValue<RetroButton>(true);
    }

    public RetroButton() => Cursor = new Cursor(StandardCursorType.Hand);

    private static readonly IBrush Well = new SolidColorBrush(Color.Parse("#060607"));
    private static readonly IBrush KeyFace = RetroPaint.Vertical((0, "#4a4d52"), (1, "#27292c"));
    private static readonly IBrush KeyFaceDown = RetroPaint.Vertical((0, "#3c3f43"), (1, "#222427"));
    private static readonly IBrush Bronze = RetroPaint.Vertical((0, "#94896c"), (0.1, "#7f755b"), (1, "#665d47"));
    private static readonly IBrush BronzeDown = RetroPaint.Vertical((0, "#665d47"), (1, "#5a523f"));
    private static readonly IBrush Gold = RetroPaint.Vertical((0, "#c9a95c"), (0.1, "#ae8f46"), (1, "#8f7434"));
    private static readonly IBrush GoldDown = RetroPaint.Vertical((0, "#8f7434"), (1, "#7e662d"));
    private static readonly IBrush MetalInk = new SolidColorBrush(Color.Parse("#fdf6e4"));
    private static readonly IPen MetalLine = new Pen(MetalInk, 0.6);
    private static readonly IBrush LatchOut = RetroPaint.Vertical((0, "#4b4844"), (0.5, "#33302d"), (1, "#211f1d"));
    private static readonly IBrush LatchIn = RetroPaint.Vertical((0, "#141312"), (1, "#22201e"));
    private static readonly IPen LatchLight = new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 0.6);
    private static readonly IBrush LatchMark = new SolidColorBrush(Color.Parse("#191716"));
    private static readonly IBrush LeverWell = new SolidColorBrush(Color.Parse("#0b0a0a"));
    private static readonly IBrush LeverStem = RetroPaint.Vertical((0, "#2a2826"), (1, "#1a1817"));
    private static readonly IBrush LeverCap = RetroPaint.Vertical((0, "#8b8781"), (0.5, "#5c5854"), (1, "#3a3734"));
    private static readonly IPen LeverLight = new Pen(new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), 0.7);
    private static readonly IPen LeverGrip = new Pen(new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), 0.7);
    private static readonly IBrush LightFace = RetroPaint.Vertical((0, "#bcc0c4"), (1, "#8e9296"));
    private static readonly IBrush LightFaceDown = RetroPaint.Vertical((0, "#a0a4a8"), (1, "#7c8084"));
    private static readonly IBrush LightInk = new SolidColorBrush(Color.Parse("#000000"));
    // Dark lettering on a light key reads thinner than light on dark: a heavier cut evens it out.
    private static readonly Typeface LightTextFace = new("Inter", FontStyle.Normal, FontWeight.Bold);
    private static readonly IBrush LightLedOff = new SolidColorBrush(Color.Parse("#3a4a3d"));
    private static readonly IBrush Shade = new SolidColorBrush(Color.FromArgb(46, 0, 0, 0));
    private static readonly IPen Edge = new Pen(new SolidColorBrush(Color.Parse("#0a0a0a")), 0.5);
    private static readonly IPen TopLight = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 0.4);
    private static readonly IPen FocusPen = new Pen(RetroPaint.FocusBrush, 1.2);
    private static readonly IBrush SubBrush = new SolidColorBrush(Color.Parse("#c3c7cb"));
    private static readonly IBrush LedOffBrush = new SolidColorBrush(RetroPaint.LedOff);

    private bool _down, _byPointer, _focusByPointer;

    protected override Size MeasureOverride(Size available) => new(38, 12);

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;

        if (!string.IsNullOrEmpty(TopLabel))
            RetroPaint.Label(ctx, TopLabel, w / 2, -4, TopLabelSize, TopLabelBrush);

        // The well the key sits in shows as a dark edge, deepest underneath.
        ctx.DrawRectangle(Well, null, new Rect(-0.6, -0.6, w + 1.2, h + 2), 2, 2);

        if (Look == RetroKeyLook.Latch) { RenderLatch(ctx, w, h); return; }
        if (Look == RetroKeyLook.Lever) { RenderLever(ctx, w, h); return; }

        double dy = _down ? 0.7 : 0;
        using var _ = ctx.PushTransform(Matrix.CreateTranslation(0, dy));
        var face = new Rect(0, 0, w, h);
        bool focus = IsFocused && !_focusByPointer;
        bool light = Light, metal = Look is RetroKeyLook.Bronze or RetroKeyLook.Gold;
        var ink = light ? LightInk : metal ? MetalInk : RetroPaint.KeyTextBrush;
        var plain = light ? (_down ? LightFaceDown : LightFace)
            : Look == RetroKeyLook.Bronze ? (_down ? BronzeDown : Bronze)
            : Look == RetroKeyLook.Gold ? (_down ? GoldDown : Gold)
            : _down ? KeyFaceDown : KeyFace;
        ctx.DrawRectangle(Face ?? plain, focus ? FocusPen : Edge, face, 1.5, 1.5);
        if (Face is not null && _down) ctx.DrawRectangle(Shade, null, face, 1.5, 1.5);
        if (!_down) ctx.DrawLine(TopLight, new Point(1.6, 0.6), new Point(w - 1.6, 0.6));

        bool led = HasLed;
        if (led)
        {
            var bar = metal ? new Rect(3, 3, 7, 2.6) : new Rect(w / 2 - 5, 1.8, 10, 2.1);
            if (Lit && IsEffectivelyEnabled)
            {
                var c = LedColor;
                // A soft halo round a lit LED, then the bar itself.
                ctx.DrawRectangle(new SolidColorBrush(c, 0.16), null, bar.Inflate(1.6), 2, 2);
                ctx.DrawRectangle(new SolidColorBrush(c, 0.28), null, bar.Inflate(0.7), 1.5, 1.5);
                ctx.DrawRectangle(new SolidColorBrush(c), null, bar, 1, 1);
            }
            else
                ctx.DrawRectangle(light ? LightLedOff : LedOffBrush, null, bar, 1, 1);
        }

        bool sub = !string.IsNullOrEmpty(SubLabel);
        if (metal && sub)
        {
            // A band key: the band at the left, the digit in its box at the right.
            RetroPaint.Label(ctx, SubLabel!, 3.4, h / 2 + 0.6, 6, ink, anchor: -1);
            var box = new Rect(w - 14, h / 2 - 5, 9.6, 10);
            ctx.DrawRectangle(null, MetalLine, box, 1, 1);
            RetroPaint.Label(ctx, Label ?? "", box.Center.X, h / 2 + 2.8, 7.6, ink, face: LightTextFace);
            return;
        }
        if (sub) RetroPaint.Label(ctx, SubLabel!, w / 2, 5.8, 4.8, SubBrush);

        double baseline = h / 2 + LabelSize * 0.36 + (led && !metal ? 1.6 : 0) + (sub ? 2.6 : 0);
        if (Symbol != RetroButtonSymbol.None && !string.IsNullOrEmpty(Label))
        {
            // A wide key with its word and a triangle at the outer end.
            bool up = Symbol == RetroButtonSymbol.Up;
            double tx = up ? w - 14 : 14, cy = h / 2, s = up ? -1 : 1;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(tx - 5, cy - s * 2.8), false);
                c.LineTo(new Point(tx + 5, cy - s * 2.8));
                c.LineTo(new Point(tx, cy + s * 2.8));
                c.EndFigure(true);
            }
            ctx.DrawGeometry(null, new Pen(ink, 0.8), g);
            RetroPaint.Label(ctx, Label, up ? 7 : w - 7, baseline, LabelSize, ink, anchor: up ? -1 : 1);
        }
        else if (Symbol != RetroButtonSymbol.None)
        {
            // An open arrowhead, as engraved on the 1 MHz keys.
            double cy = h / 2 + (led ? 1.6 : 0), half = Math.Min(5, w * 0.16), rise = half * 0.55;
            double s = Symbol == RetroButtonSymbol.Up ? -1 : 1;
            var pen = new Pen(ink, 1, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(w / 2 - half, cy - s * rise / 2), false);
                c.LineTo(new Point(w / 2, cy + s * rise / 2));
                c.LineTo(new Point(w / 2 + half, cy - s * rise / 2));
                c.EndFigure(false);
            }
            ctx.DrawGeometry(null, pen, g);
        }
        else if (!string.IsNullOrEmpty(Label))
            RetroPaint.Label(ctx, Label, w / 2, baseline, LabelSize, ink, face: light ? LightTextFace : null);
    }

    // A push switch: out, its cap stands proud with light on its edge; in, it
    // sits dark in its well and shows a bright line.
    private void RenderLatch(DrawingContext ctx, double w, double h)
    {
        bool lit = Lit && IsEffectivelyEnabled, inward = lit || _down;
        double inset = inward ? 1.4 : 0.6;
        var cap = new Rect(inset, inset, w - 2 * inset, h - 2 * inset);
        ctx.DrawRectangle(inward ? LatchIn : LatchOut, IsFocused && !_focusByPointer ? FocusPen : Edge, cap, 1, 1);
        if (!inward) ctx.DrawLine(LatchLight, new Point(cap.X + 1, cap.Y + 0.7), new Point(cap.Right - 1, cap.Y + 0.7));
        bool tall = h > w;
        double cx = w / 2, cy = tall ? h * 0.2 : h / 2;
        var line = tall ? new Rect(cx - w * 0.25, cy - 1.1, w * 0.5, 2.2) : new Rect(cx - 7, cy - 1.1, 14, 2.2);
        if (lit)
        {
            var c = LedColor;
            ctx.DrawRectangle(new SolidColorBrush(c, 0.2), null, line.Inflate(1.4), 2, 2);
            ctx.DrawRectangle(new SolidColorBrush(c), null, line, 1, 1);
        }
        else ctx.DrawRectangle(LatchMark, null, line, 1, 1);
    }

    private void RenderLever(DrawingContext ctx, double w, double h)
    {
        bool up = Lit;
        ctx.DrawRectangle(LeverWell, IsFocused && !_focusByPointer ? FocusPen : Edge, new Rect(0, 0, w, h), 1.5, 1.5);
        // The handle covers the half it is thrown to; the slope of its stem shows in the other.
        double hh = h * 0.42, y = up ? 1.5 : h - hh - 1.5;
        ctx.DrawRectangle(LeverStem, null, new Rect(3, up ? y + hh : h * 0.24, w - 6, h * 0.76 - hh), 0, 0);
        ctx.DrawRectangle(LeverCap, Edge, new Rect(1, y, w - 2, hh), 1.5, 1.5);
        ctx.DrawLine(LeverLight, new Point(3, y + 1.2), new Point(w - 3, y + 1.2));
        for (int i = 1; i <= 3; i++)
            ctx.DrawLine(LeverGrip, new Point(4, y + hh * i / 4 + 0.6), new Point(w - 4, y + hh * i / 4 + 0.6));
    }

    private void SetDown(bool down)
    {
        if (_down == down) return;
        _down = down;
        InvalidateVisual();
        (down ? Pressed : Released)?.Invoke(this, EventArgs.Empty);
    }

    private void Fire()
    {
        Click?.Invoke(this, EventArgs.Empty);
        var cmd = Command;
        if (cmd is not null && cmd.CanExecute(CommandParameter)) cmd.Execute(CommandParameter);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _byPointer = true;
        _focusByPointer = true;
        e.Pointer.Capture(this);
        Focus(NavigationMethod.Pointer);
        SetDown(true);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_down || !_byPointer) return;
        e.Pointer.Capture(null);
        SetDown(false);
        if (new Rect(Bounds.Size).Contains(e.GetPosition(this))) Fire();
        e.Handled = true;
    }

    // Capture can go without a release (window deactivated): let the key up,
    // so a held TF-SET never sticks, but don't count it as a click.
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_byPointer) SetDown(false);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is not (Key.Space or Key.Enter)) return;
        e.Handled = true;
        if (_down) return;               // key repeat
        _byPointer = false;
        if (_focusByPointer) { _focusByPointer = false; InvalidateVisual(); }
        SetDown(true);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Tab && _focusByPointer) { _focusByPointer = false; InvalidateVisual(); }
        if (e.Key is not (Key.Space or Key.Enter) || !_down || _byPointer) return;
        e.Handled = true;
        SetDown(false);
        Fire();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // Space held while focus moved away: let the key up.
        if (change.Property == IsFocusedProperty && !IsFocused && !_byPointer) SetDown(false);
    }
}
