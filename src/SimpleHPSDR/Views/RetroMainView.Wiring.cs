using Avalonia.Threading;
using SimpleHPSDR.Contracts;
using SimpleHPSDR.Controls.Retro;
using SimpleHPSDR.ViewModels;

namespace SimpleHPSDR.Views;

/// <summary>
/// The retro panel's receive side (the transmit side is in
/// RetroMainView.Transmit.cs), wired to the view model. Each key and knob
/// calls what the other layouts already call; <see cref="Refresh"/> puts the
/// view model's state back on the panel, so a change made in Config, by CAT or
/// in another window turns the knobs and lights the keys. The knobs raise
/// <see cref="RetroKnob.Turned"/> only when the operator turns them, never
/// when Refresh moves them, so the two can't chase each other.
///
/// VFO A is slice A1; VFO B is <see cref="MainViewModel.SecondSlice"/> (A2, or
/// B1 with one slice per panadapter). The display shows the one in use.
/// FUNC gives the next key its second function, as on the radio.
/// </summary>
public partial class RetroMainView
{
    private const long MhzStepHz = 1_000_000, TwentyNineMhzHz = 29_000_000, LsbBelowHz = 10_000_000;
    private const int CwNarrowHz = 250, CwNarrowLitHz = 260;
    private const int IfShiftStepHz = 25;
    private const int StatusChars = 70, MaxEntryChars = 10;
    private static readonly TimeSpan PowerHold = TimeSpan.FromSeconds(1);

    // Band keys 1 to 9, as printed on them (1.8, 3.5, 7 ... 28); key 0 is 29.
    // 60 m and 6 m have no key: direct entry reaches them.
    private static readonly string[] BandKeyBands = ["160", "80", "40", "30", "20", "17", "15", "12", "10"];

    private bool _knobsSet;
    private bool _refreshQueued;
    private bool _func;            // FUNC pressed: the next key does its second function
    private int _nbLoadedRx = -1;  // the slice the NB LEVEL threshold was read from
    private DispatcherTimer? _powerHold;
    private bool _powerHeld;

    private void WirePanel()
    {
        // ---- power ----
        PowerKey.Pressed += (_, _) => StartPowerHold();
        PowerKey.Released += (_, _) => _powerHold?.Stop();
        PowerKey.Click += (_, _) => OnPowerClick();

        // ---- FUNC, and what it adds ----
        FuncKey.Click += (_, _) => Do(vm =>
        {
            if (vm.EditingFrequency) { vm.CancelFrequencyEntry(); _func = false; return; }
            _func = !_func;
            if (_func) vm.Status = "FUNC: the next key's second function, or a digit to key in a frequency.";
        });
        SpeechKey.Click += (_, _) => Do(vm =>
        {
            // The voice keyer transmits, so it takes FUNC first; while it plays, SPEECH alone stops it.
            if (vm.VoiceKeyer1Playing || (TakeFunc() && vm.CanTransmit)) vm.FireVoiceKeyer(1);
            else vm.Status = $"{vm.VfoHz / 1e6:0.000 00} MHz {vm.Mode}, {vm.SUnits}";
        });

        // ---- tuning ----
        MainDial.Turned += (_, c) => Do(vm =>
        {
            if (vm.EditingFrequency) vm.CancelFrequencyEntry();
            vm.TurnDial(c);
        });
        TsKey.Click += (_, _) => Do(vm =>
        {
            if (TakeFunc()) vm.SelectDigit(0);
            else vm.NextDigit();
        });
        FLockKey.Click += (_, _) => Do(vm => vm.ToggleVfoLockCommand.Execute(null));
        MhzUpKey.Click += (_, _) => Do(vm => vm.TuneTo(vm.VfoHz + MhzStepHz));
        MhzDownKey.Click += (_, _) => Do(vm => vm.TuneTo(vm.VfoHz - MhzStepHz));

        // ---- band keys, direct entry ----
        RetroButton[] bandKeys = [Band1Key, Band2Key, Band3Key, Band4Key, Band5Key, Band6Key, Band7Key, Band8Key, Band9Key, Band0Key];
        for (int i = 0; i < bandKeys.Length; i++)
        {
            int key = i;
            bandKeys[i].Click += (_, _) => Do(vm => OnBandKey(vm, key));
        }
        PointKey.Click += (_, _) => Do(vm =>
        {
            if (!vm.EditingFrequency) vm.Status = "FUNC first, then the frequency in MHz, then ENT.";
            else if (!vm.FrequencyEntry.Contains('.')) vm.FrequencyEntry += ".";
        });
        EntKey.Click += (_, _) => Do(vm =>
        {
            if (vm.EditingFrequency) vm.EnterFrequencyCommand.Execute(null);
            else BeginEntry(vm);
        });

        // ---- modes ----
        SsbKey.Click += (_, _) => Do(vm => SelectMode(vm, vm.Mode switch
        {
            RxMode.LSB => RxMode.USB,
            RxMode.USB => RxMode.LSB,
            _ => vm.VfoHz < LsbBelowHz ? RxMode.LSB : RxMode.USB,
        }));
        CwKey.Click += (_, _) => Do(vm => OnModeKey(vm, RxMode.CWU, RxMode.CWL));
        RttyKey.Click += (_, _) => Do(vm => OnModeKey(vm, RxMode.DIGL, RxMode.DIGU));
        AmKey.Click += (_, _) => Do(vm => OnModeKey(vm, RxMode.AM, RxMode.SAM));
        FmKey.Click += (_, _) => Do(vm =>
        {
            if (vm.Mode != RxMode.FM) { SelectMode(vm, RxMode.FM); return; }
            vm.FmCtcssOn = !vm.FmCtcssOn;
            vm.Status = vm.FmCtcssOn ? $"FM tone {vm.FmCtcssTone:0.0} Hz on transmit." : "FM tone off.";
        });
        DataKey.Click += (_, _) => Do(vm => SelectMode(vm, vm.Mode switch
        {
            RxMode.DIGL => RxMode.LSB,
            RxMode.DIGU => RxMode.USB,
            RxMode.LSB => RxMode.DIGL,
            _ => RxMode.DIGU,
        }));

        // ---- VFO A and B ----
        VfoKey.Click += (_, _) => Do(vm =>
        {
            vm.ForgetIfShift();
            if (TakeFunc()) _ = ToggleSecondReceiverAsync(vm);
            else _ = vm.SelectVfoAsync(vm.ActiveRx == 0);
        });
        ABKey.Click += (_, _) => Do(vm =>
        {
            if (!TakeFunc()) _ = vm.CopySliceToAsync(vm.ActiveRx, vm.OtherVfo);
            else if (vm.CanSwapSlices) vm.SwapSlicesCommand.Execute(null);
            else vm.Status = "VFO B is off: A=B turns it on.";
        });

        // ---- memories ----
        MemoKey.Click += (_, _) => Do(vm => { if (vm.MemoryModeOn) vm.LeaveMemoryMode(); else vm.EnterMemoryMode(); });
        ChannelKnob.Turned += (_, c) => Do(vm => vm.StepMemory(c));
        WriteKey.Click += (_, _) => Do(vm => { if (TakeFunc()) vm.ClearMemory(); else vm.WriteMemory(ask: true); });
        MemToVfoKey.Click += (_, _) => Do(vm => vm.MemoryToVfo());
        ScanKey.Click += (_, _) => Do(vm => { if (vm.ScanOn) vm.StopScan(); else vm.StartScan(); });

        // ---- RIT and ⊿TX ----
        RitKey.Click += (_, _) => Do(vm => vm.ToggleRitCommand.Execute(null));
        XitKey.Click += (_, _) => Do(vm => vm.ToggleXitCommand.Execute(null));
        ClearKey.Click += (_, _) => Do(vm =>
        {
            if (TakeFunc()) vm.AddOffsetToVfo();
            else
            {
                vm.ClearRit();
                vm.ClearXit();
            }
        });
        RitKnob.Turned += (_, c) => Do(vm =>
        {
            if (vm.RitOn) vm.NudgeRit(c);
            if (vm.XitOn) vm.NudgeXit(c);
            if (!vm.RitOn && !vm.XitOn) vm.Status = "Turn RIT or ⊿TX on first.";
        });

        // ---- audio and gain ----
        AfKnob.Turned += (_, _) => Do(vm => vm.AfGainDb = AfKnob.Value);
        RfKnob.Turned += (_, _) => Do(vm => vm.AgcTopDb = RfKnob.Value);
        SqlKnob.Turned += (_, _) => Do(vm =>
        {
            // Fully anticlockwise is squelch off, as on the radio.
            vm.SquelchLevel = SqlKnob.Value;
            if (vm.SquelchOn != SqlKnob.Value > 0) vm.ToggleSquelchCommand.Execute(null);
        });
        PitchKnob.Turned += (_, _) => Do(vm => vm.CwSidetoneHz = (int)Math.Round(PitchKnob.Value));
        KeySpeedKnob.Turned += (_, _) => Do(vm =>
        {
            vm.CwWpm = (int)Math.Round(KeySpeedKnob.Value);
            vm.Status = $"Keyer {vm.CwWpm} WPM";
        });
        AgcSwitch.Turned += (_, _) => Do(vm => SetAgc(vm, AgcSwitch.SelectedIndex));
        AgcSwitch.ContextRequested += (_, e) =>
        {
            Do(vm =>
            {
                vm.ToggleAgcAutoCommand.Execute(null);
                vm.Status = vm.AgcAuto ? "Automatic AGC on." : "Automatic AGC off.";
            });
            e.Handled = true;
        };

        // ---- noise blanker, preamp and attenuator ----
        Nb1Key.Click += (_, _) => Do(vm => ToggleNb(vm, Blanker.Nb1, "NB1"));
        Nb2Key.Click += (_, _) => Do(vm => ToggleNb(vm, Blanker.Nb2, "NB2"));
        NbLevelKnob.Turned += (_, _) => Do(vm =>
        {
            // Clockwise blanks more: a lower threshold.
            if (vm.NbThreshold is { } p) p.Value = p.Max - NbLevelKnob.Value;
        });
        AttSwitch.Turned += (_, _) => Do(vm => vm.SetFrontEnd(AttSwitch.SelectedIndex));

        // ---- filter and notch ----
        IfShiftKey.Click += (_, _) => Do(vm => vm.SetIfShift(!vm.IfShiftOn, (int)IfShiftKnob.Value));
        IfShiftKnob.Turned += (_, _) => Do(vm =>
        {
            vm.SetIfShift(vm.IfShiftOn, (int)IfShiftKnob.Value);
            if (!vm.IfShiftOn) vm.Status = "Press IF SHIFT to use the shift.";
        });
        RxToneKnob.Turned += (_, _) => Do(vm =>
        {
            vm.ForgetIfShift();
            vm.SetAudioHighCut((int)RxToneKnob.Value);
        });
        CwNarrowKey.Click += (_, _) => Do(vm =>
        {
            if (vm.Mode is not (RxMode.CWU or RxMode.CWL)) { vm.Status = "CW 250Hz is for CW."; return; }
            vm.ForgetIfShift();
            if (CwNarrowOn(vm)) vm.SetNarrowFilter(false);
            else vm.SetFilterWidth(CwNarrowHz);
        });
        NotchKey.Click += (_, _) => Do(vm => vm.ToggleAnfCommand.Execute(null));

        WireTransmit();
    }

    // The knobs' ranges are the view model's. Set once a view model is here,
    // so the panel alone (tools/retro-shots) keeps the positions in the markup.
    private void SetKnobRanges()
    {
        if (_knobsSet) return;
        _knobsSet = true;
        Range(AfKnob, -50, 20, 1);
        Range(RfKnob, 30, 120, 2);
        Range(SqlKnob, 0, 100, 2);
        Range(PitchKnob, 200, 1200, 10);
        Range(KeySpeedKnob, 5, 50, 1);
        Range(NbLevelKnob, 0, 100, 2);
        Range(RxToneKnob, 0, 10_000, 50);
        Range(IfShiftKnob, -MainViewModel.IfShiftMaxHz, MainViewModel.IfShiftMaxHz, IfShiftStepHz);
        SetTransmitKnobRanges();
    }

    private static void Range(RetroKnob k, double min, double max, double step)
    {
        k.Minimum = min;
        k.Maximum = max;
        k.Step = step;
    }

    /// <summary>Run a key's or knob's action when connected, then show the result.</summary>
    private void Do(Action<MainViewModel> action)
    {
        if (_wired is not { } vm) return;
        if (vm.IsConnected) action(vm);
        else vm.Status = "Not connected: press POWER to choose a radio.";
        QueueRefresh();
    }

    // FUNC counts for one key.
    private bool TakeFunc()
    {
        bool was = _func;
        _func = false;
        return was;
    }

    // ---- refresh from the view model -----------------------------------

    private void QueueRefresh()
    {
        if (_refreshQueued) return;
        _refreshQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _refreshQueued = false;
            Refresh();
        });
    }

    private void Refresh()
    {
        if (_wired is not { } vm) return;
        bool on = vm.IsConnected, tx = on && vm.IsTransmitting;
        int active = vm.ActiveRx;
        var mode = vm.Mode;
        if (!on)
        {
            _func = false;
            _nbLoadedRx = -1;
        }
        vm.CheckIfShift();

        // The display: on transmit it goes to the transmit frequency.
        Display.PowerOn = Meter.PowerOn = on;
        Display.Dim = Meter.Dim = vm.AppSettings.RetroDim;
        Display.MainHz = tx ? vm.RxHz(vm.TxRx) + (vm.XitOn ? vm.XitHz : 0) : vm.VfoHz;
        Display.EntryText = vm.EditingFrequency ? vm.FrequencyEntry : null;
        Display.SelectedDigit = tx || !on ? 0 : vm.SelectedDigit;
        Display.OffsetHz = (int)(vm.RitOn ? vm.RitHz : vm.XitOn ? vm.XitHz : 0);
        Display.MemoryNumber = vm.MemoryNumber;
        Display.Mode = ModeWord(mode);
        Display.Vfo = active == 0 ? "A" : active == MainViewModel.SecondSlice ? "B" : null;
        Display.Memo = vm.MemoryModeOn;
        Display.Split = vm.IsSplit;
        Display.Rit = RitKey.Lit = vm.RitOn;
        Display.Xit = XitKey.Lit = vm.XitOn;
        Display.Narrow = vm.FilterIsNarrow || CwNarrowOn(vm);
        Display.Gene = Band.Find(vm.VfoHz) is null;
        bool tone = mode == RxMode.FM && vm.FmCtcssOn;
        Display.Tone = tone;
        StatusText.Text = Shorten(vm.Status);

        // The keys' and indicators' lamps.
        ReceiveLamp.Lit = on && !tx;
        DataLamp.Lit = DataKey.Lit = on && mode is RxMode.DIGU or RxMode.DIGL;
        FmToneLamp.Lit = on && tone;
        FuncKey.Lit = _func;
        TsKey.Lit = vm.SelectedDigit > 0;
        FLockKey.Lit = vm.VfoLocked;
        ScanKey.Lit = vm.ScanOn;
        SsbKey.Lit = mode is RxMode.LSB or RxMode.USB;
        CwKey.Lit = mode is RxMode.CWU or RxMode.CWL;
        RttyKey.Lit = mode is RxMode.DIGU or RxMode.DIGL;
        AmKey.Lit = mode is RxMode.AM or RxMode.SAM;
        FmKey.Lit = mode == RxMode.FM;
        IfShiftKey.Lit = vm.IfShiftOn;
        IfShiftKnob.Value = vm.IfShiftHz;
        CwNarrowKey.Lit = CwNarrowOn(vm);
        NotchKey.Lit = vm.AnfOn;
        NotchKey.LedColor = vm.AnfBypassed ? RetroPaint.LedDim : RetroPaint.LedGreen;
        Nb1Key.Lit = vm.NbLabel == "NB1";
        Nb2Key.Lit = vm.NbLabel == "NB2";
        Nb1Key.LedColor = Nb2Key.LedColor = vm.NbBypassed ? RetroPaint.LedDim : RetroPaint.LedGreen;

        // The knobs and switches.
        AfKnob.Value = vm.AfGainDb;
        RfKnob.Value = vm.AgcTopDb;
        SqlKnob.Value = vm.SquelchOn ? vm.SquelchLevel : 0;
        PitchKnob.Value = vm.CwSidetoneHz;
        KeySpeedKnob.Value = vm.CwWpm;
        AgcSwitch.SelectedIndex = vm.AgcSpeedLabel switch { "Off" => 0, "Fast" => 1, _ => 2 };
        AttSwitch.SelectedIndex = vm.FrontEndPosition;
        if (on && _nbLoadedRx != active)
        {
            _nbLoadedRx = active;
            _ = vm.LoadNoisePanelAsync(vm.NbParams);
        }
        if (vm.NbThreshold is { } p) NbLevelKnob.Value = p.Max - p.Value;
        RxToneKnob.Value = vm.AudioHighCut;

        RefreshTransmit(vm, on);
    }

    private static string? ModeWord(RxMode mode) => mode switch
    {
        RxMode.LSB => "LSB",
        RxMode.USB => "USB",
        RxMode.CWU or RxMode.CWL => "CW",
        RxMode.DIGU or RxMode.DIGL => "RTTY",
        RxMode.AM or RxMode.SAM => "AM",
        RxMode.FM => "FM",
        _ => null,
    };

    private static string Shorten(string status) =>
        status.Length <= StatusChars ? status : status[..(StatusChars - 1)].TrimEnd() + "…";

    // ---- power and dimming -------------------------------------------------

    // POWER: not connected, a press chooses a radio. Connected, it has to be
    // held for a second, since choosing a radio disconnects this one.
    private void StartPowerHold()
    {
        _powerHeld = false;
        if (_wired is not { IsConnected: true }) return;
        _powerHold ??= new DispatcherTimer { Interval = PowerHold };
        _powerHold.Tick -= OnPowerHeld;
        _powerHold.Tick += OnPowerHeld;
        _powerHold.Start();
    }

    private void OnPowerHeld(object? sender, EventArgs e)
    {
        _powerHold?.Stop();
        _powerHeld = true;
        _wired?.ChooseRadioCommand.Execute(null);
    }

    private void OnPowerClick()
    {
        if (_powerHeld) { _powerHeld = false; return; }
        if (_wired is not { } vm) return;
        if (!vm.IsConnected) vm.ChooseRadioCommand.Execute(null);
        else vm.Status = "Hold POWER for a second to choose another radio (this one disconnects).";
    }

    private void ToggleDim()
    {
        if (_wired is not { } vm) return;
        vm.AppSettings.RetroDim = !vm.AppSettings.RetroDim;
        vm.AppSettings.Save();
        QueueRefresh();
    }

    // ---- tuning, bands and modes ---------------------------------------

    private void OnBandKey(MainViewModel vm, int key)
    {
        if (!vm.EditingFrequency && TakeFunc()) BeginEntry(vm);
        if (vm.EditingFrequency)
        {
            if (vm.FrequencyEntry.Length < MaxEntryChars) vm.FrequencyEntry += ((key + 1) % 10).ToString();
            return;
        }
        vm.LeaveMemoryMode();
        vm.ForgetIfShift();
        if (key >= BandKeyBands.Length)
        {
            vm.TuneTo(TwentyNineMhzHz);   // key 0: 29 MHz, the top of 10 m
            return;
        }
        string name = BandKeyBands[key];
        vm.Bands.FirstOrDefault(c => c.Value is Band band && band.Name == name)?.Select.Execute(null);
    }

    private void BeginEntry(MainViewModel vm)
    {
        _func = false;
        vm.StopScan();
        vm.BeginFrequencyEntry();
        vm.Status = "Key in the frequency (MHz below 100, kHz above), then ENT. FUNC cancels.";
    }

    // A mode key: first the mode; again, wide or narrow. FUNC first gives the app's other form of the mode.
    private void OnModeKey(MainViewModel vm, RxMode usual, RxMode other)
    {
        vm.ForgetIfShift();
        if (TakeFunc()) SelectMode(vm, vm.Mode == other ? usual : other);
        else if (vm.Mode == usual || vm.Mode == other) vm.SetNarrowFilter(!vm.FilterIsNarrow);
        else SelectMode(vm, usual);
    }

    private static void SelectMode(MainViewModel vm, RxMode mode)
    {
        vm.ForgetIfShift();
        vm.Modes.FirstOrDefault(c => c.Value is RxMode m && m == mode)?.Select.Execute(null);
    }

    // FUNC, VFO A/B: the second receiver on or off, staying on the VFO in use.
    private static async Task ToggleSecondReceiverAsync(MainViewModel vm)
    {
        int b = MainViewModel.SecondSlice;
        if (vm.SliceOn(b))
        {
            await vm.RemoveSliceAsync(b);
            return;
        }
        int was = vm.ActiveRx;
        await vm.AddSliceAsync(b, vm.VfoHz);
        if (vm.SliceOn(b) && vm.ActiveRx != was) await vm.MakeActiveAsync(was);
    }

    // ---- AGC, noise blanker --------------------------------------------

    // OFF is the fixed gain, FAST and SLOW manual AGC at that speed.
    private static void SetAgc(MainViewModel vm, int index)
    {
        if (vm.AgcAuto) vm.ToggleAgcAutoCommand.Execute(null);
        var speed = index switch { 0 => AgcMode.Fixed, 1 => AgcMode.Fast, _ => AgcMode.Slow };
        vm.AgcSpeedChoices.FirstOrDefault(c => c.Value is AgcMode m && m == speed)?.Select.Execute(null);
    }

    private static void ToggleNb(MainViewModel vm, Blanker mode, string label)
    {
        var want = vm.NbLabel == label ? Blanker.Off : mode;
        vm.NoiseBlankers.FirstOrDefault(c => c.Value is Blanker m && m == want)?.Select.Execute(null);
    }

    private static bool CwNarrowOn(MainViewModel vm) =>
        vm.Mode is RxMode.CWU or RxMode.CWL && vm.FilterHighHz - vm.FilterLowHz is > 0 and <= CwNarrowLitHz;
}
