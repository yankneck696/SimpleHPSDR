using Avalonia.Controls;
using SimpleHPSDR.Controls.Retro;
using SimpleHPSDR.ViewModels;

namespace SimpleHPSDR.Views;

/// <summary>
/// The retro panel's transmit side: the TRANSMIT lever, TUNER, SPLIT, MIC GAIN
/// and RF PWR, COMP, VOX, MONI, FULL BK-IN and the needle meter. Every key
/// calls what the other layouts' buttons already set; nothing here keys the
/// radio except the operator's own TRANSMIT, TUNER or FUNC, SPEECH.
/// </summary>
public partial class RetroMainView
{
    private bool _compLoaded;
    private Window? _activationWindow;

    private void WireTransmit()
    {
        // ---- keying: SEND and AT TUNE each unkey whatever is on the air ----
        SendKey.Click += (_, _) => Do(vm =>
        {
            if (vm.IsTransmitting) Unkey(vm);
            // A receiver may still key a rig beside it.
            else if (vm.MoxAvailable) vm.MoxOn = true;
            else vm.Status = "This radio is receive only.";
        });
        AtTuneKey.Click += (_, _) => DoTransmit(vm =>
        {
            if (vm.IsTransmitting) Unkey(vm);
            else vm.TunOn = true;
        });
        SplitKey.Click += (_, _) => DoTransmit(vm => _ = vm.SetSplitAsync(!vm.IsSplit));

        // ---- levels ----
        MicKnob.Turned += (_, _) => DoTransmit(vm =>
        {
            vm.MicGainDb = Math.Round(MicKnob.Value);
            vm.Status = $"MIC {vm.MicGainDb:0} dB";
        });
        PwrKnob.Turned += (_, _) => DoTransmit(vm =>
        {
            // While the tune carrier is on, PWR sets the tune level.
            if (vm.TunOn)
            {
                vm.TunePct = Math.Round(PwrKnob.Value);
                vm.Status = $"Tune power {vm.TuneLine}";
            }
            else
            {
                vm.DrivePct = Math.Round(PwrKnob.Value);
                vm.Status = $"PWR {vm.DriveLine}";
            }
        });

        // ---- speech processor ----
        ProcKey.Click += (_, _) => DoTransmit(vm =>
        {
            vm.SetCompressor(!vm.CompressorOn, vm.CompressorGainDb);
            vm.Status = vm.CompressorOn ? $"Processor on, {vm.CompressorGainDb:0.#} dB." : "Processor off.";
        });

        // ---- VOX, break-in, monitor ----
        VoxKey.Click += (_, _) => DoTransmit(vm => vm.VoxOn = !vm.VoxOn);
        VoxGainKnob.Turned += (_, _) => DoTransmit(vm =>
        {
            // Clockwise is more sensitive: a lower threshold.
            vm.VoxThresholdDb = -Math.Round(VoxGainKnob.Value);
            vm.Status = $"VOX threshold {vm.VoxThresholdDb:0} dB";
        });
        VoxDelayKnob.Turned += (_, _) => DoTransmit(vm =>
        {
            vm.VoxDelayMs = VoxDelayKnob.Value;
            vm.Status = $"VOX delay {vm.VoxDelayMs:0} ms";
        });
        BreakInKey.Click += (_, _) => DoTransmit(vm =>
        {
            vm.CwBreakIn = !vm.CwBreakIn;
            vm.Status = vm.CwBreakIn ? "CW break-in on." : "CW break-in off: SEND keys the radio for CW.";
        });
        MoniKey.Click += (_, _) => DoTransmit(vm =>
        {
            // On: hear yourself while transmitting. Off: both monitor switches off.
            bool on = vm.MonitorPreview || vm.MonitorOnTransmit;
            vm.SetMonitorModes(false, !on);
            if (!on && vm.VoxOn && !vm.VoxHeadphones)
                vm.Status = "MONI is paused while VOX is on (headphone mode in the VOX settings lets it run).";
        });
        MoniKnob.Turned += (_, _) => DoTransmit(vm =>
        {
            vm.MonitorPct = MoniKnob.Value;
            vm.Status = $"Monitor {vm.MonitorPctText}";
        });

        // ---- the METER switch: its positions are RetroMeterKind's, in order ----
        MeterSwitch.Turned += (_, _) => Do(vm =>
        {
            var kind = (RetroMeterKind)MeterSwitch.SelectedIndex;
            vm.AppSettings.RetroMeter = kind.ToString();
            vm.AppSettings.Save();
            if (kind is RetroMeterKind.Ic or RetroMeterKind.Vc)
                vm.Status = $"{kind}: the radio doesn't report it, so the needle rests on transmit.";
        });
    }

    private void SetTransmitKnobRanges()
    {
        Range(MicKnob, -20, 40, 1);
        Range(PwrKnob, 0, 100, 1);
        Range(VoxGainKnob, 0, 60, 1);
        Range(VoxDelayKnob, 100, 2000, 20);
        Range(MoniKnob, 0, 100, 2);
    }

    private static void Unkey(MainViewModel vm)
    {
        if (vm.MoxOn) vm.MoxOn = false;
        if (vm.TunOn) vm.TunOn = false;
    }

    private static RetroMeterKind MeterKind(MainViewModel vm) =>
        Enum.TryParse<RetroMeterKind>(vm.AppSettings.RetroMeter, out var k) && Enum.IsDefined(k) ? k : RetroMeterKind.Swr;

    /// <summary>As Do, for what needs a transmitter. On a receiver the control
    /// stays on the panel and says so; Refresh puts a turned knob back.</summary>
    private void DoTransmit(Action<MainViewModel> action) => Do(vm =>
    {
        if (vm.CanTransmit) action(vm);
        else vm.Status = "This radio is receive only.";
    });

    private void RefreshTransmit(MainViewModel vm, bool on)
    {
        if (!on) _compLoaded = false;
        else if (!_compLoaded)
        {
            _compLoaded = true;
            _ = vm.LoadCompressorAsync();
        }

        // The meter: signal on receive, what the switch says on transmit.
        bool tx = on && vm.IsTransmitting;
        var kind = MeterKind(vm);
        MeterSwitch.SelectedIndex = (int)kind;
        Meter.PowerFullScale = vm.PowerScaleWatts;
        Meter.Needle = !on ? 0 : !tx ? RetroAnalogMeter.ForDbm(vm.SignalDbm) : kind switch
        {
            RetroMeterKind.Swr => RetroAnalogMeter.ForSwr(vm.TxSwr),
            RetroMeterKind.Po => RetroAnalogMeter.ForWatts(vm.FwdWatts, vm.PowerScaleWatts),
            RetroMeterKind.Alc => RetroAnalogMeter.ForAlc(vm.TxAlcDb),
            RetroMeterKind.Comp => RetroAnalogMeter.ForComp(vm.TxCompDb),
            _ => 0,
        };

        // Lamps, switches and the lever.
        OnAirLamp.Lit = tx;
        SendKey.Lit = on && vm.MoxOn;
        AtTuneKey.Lit = WaitLamp.Lit = TunerLamp.Lit = on && vm.TunOn;
        ProcKey.Lit = on && vm.CompressorOn;
        VoxKey.Lit = on && vm.VoxOn;
        BreakInKey.Lit = on && vm.CwBreakIn;
        MoniKey.Lit = on && vm.MonitorOn;

        // Knobs.
        MicKnob.Value = vm.MicGainDb;
        PwrKnob.Maximum = vm.TunOn ? vm.TuneCeilingPct : vm.DriveCeilingPct;
        PwrKnob.Value = vm.TunOn ? vm.TunePct : vm.DrivePct;
        VoxGainKnob.Value = -vm.VoxThresholdDb;
        VoxDelayKnob.Maximum = vm.VoxDelayMaximum;
        VoxDelayKnob.Value = vm.VoxDelayMs;
        MoniKnob.Value = vm.MonitorPct;
    }

    // Config > TX Audio can change the processor: read it again whenever the
    // window comes back to the front (Config closing, for one).
    private void WatchActivation(bool watch)
    {
        if (_activationWindow is { } old) old.Activated -= OnWindowActivated;
        _activationWindow = watch ? TopLevel.GetTopLevel(this) as Window : null;
        if (_activationWindow is { } w) w.Activated += OnWindowActivated;
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        if (_wired is { IsConnected: true } vm) _ = vm.LoadCompressorAsync();
    }
}
