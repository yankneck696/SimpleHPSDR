using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using SimpleHPSDR.Contracts;
using SimpleHPSDR.Controls.Retro;
using SimpleHPSDR.Engine;

namespace SimpleHPSDR.ViewModels;

/// <summary>
/// The panel CAT port (Config > CAT &amp; TCI): Thetis's "ZZ" commands for the
/// retro panel's controls. The formats are Thetis's (CATCommands.cs and
/// CATStructs.xml): a read has no argument, a set has exactly the stated
/// digits and no answer, anything else is "?;". What isn't here goes to the
/// engine's CAT server (see <see cref="PanelCatSession"/>).
/// </summary>
public sealed partial class MainViewModel
{
    private ProgramLink? _panelCat;

    [ObservableProperty] private string _panelCatStatus = "";

    partial void OnPanelCatStatusChanged(string value)
    {
        if (_settingsView is { } open) open.PanelCatState = value;
    }

    private void StartPanelCat()
    {
        if (!_settings.PanelCatOn) return;
        if (_panelCat is null)
        {
            _panelCat = new ProgramLink("Panel CAT")
            {
                Open = write => new PanelCatSession(write, command => OnUi(() => AnswerPanelCat(command)), EngineCatPort,
                    () => Dispatcher.UIThread.Post(() => TunOn = false)),
            };
            _panelCat.StatusChanged += s => Dispatcher.UIThread.Post(() => { if (_settings.PanelCatOn) PanelCatStatus = s; });
        }
        _panelCat.Start(new ProgramLinkConfig(_settings.PanelCatPort, _settings.PanelCatBaud, _settings.PanelCatTcpPort));
    }

    /// <summary>After Config changes it.</summary>
    public void RestartPanelCat()
    {
        _panelCat?.Stop();
        PanelCatStatus = "";
        StartPanelCat();
    }

    // Off the UI thread. Null while the engine's CAT server is off.
    private int? EngineCatPort()
    {
        try
        {
            var ask = _client?.GetCatStatusAsync();
            if (ask is not null && ask.Wait(ProgramAnswerTimeoutMs) && ask.Result is { CurrentlyEnabled: true } on
                && on.CurrentPort != _settings.PanelCatTcpPort) return on.CurrentPort;
        }
        catch (Exception) { }   // no engine to ask
        Dispatcher.UIThread.Post(() => Status = "Panel CAT needs the CAT server too: tick it in Config > CAT & TCI.");
        return null;
    }

    // ---- the commands --------------------------------------------------

    private const string NoReply = "", BadCat = PanelCatSession.Error;
    private const int MaxFourDigits = 9999, SquelchSpanDb = 160, VoxSpanDb = 60, VoxScale = 1000;
    private const double AfMinDb = -50, AfMaxDb = 20;

    // Thetis's tuning steps, by its index.
    private static readonly int[] ThetisSteps =
    [
        1, 2, 10, 25, 50, 100, 250, 500, 1_000, 2_000, 2_500, 5_000, 6_250, 9_000, 10_000, 12_500, 15_000, 20_000, 25_000,
        30_000, 50_000, 100_000, 250_000, 500_000, 1_000_000, 10_000_000,
    ];

    // Thetis's transmit meters that the panel's METER switch has.
    private static readonly (int Index, RetroMeterKind Kind)[] ThetisMeters =
        [(0, RetroMeterKind.Po), (9, RetroMeterKind.Comp), (10, RetroMeterKind.Alc), (13, RetroMeterKind.Swr)];

    // Not the panel's: null, for the engine. "" is done, with no answer.
    private string? AnswerPanelCat(string token)
    {
        bool zz = token.StartsWith("ZZ", StringComparison.Ordinal);
        int idLength = zz ? 4 : 2;
        if (token.Length < idLength) return null;
        string id = token[..idLength], arg = token[idLength..];

        if (!IsConnected) return id is "ID" or "PS" or "AI" or "ZZID" or "ZZPS" or "ZZAI" ? null : BadCat;

        string OnOff(bool now, Action<bool> set) => arg switch
        {
            "" => $"{id}{(now ? 1 : 0)};",
            "0" or "1" => Run(() => { if (now != (arg == "1")) set(arg == "1"); }),
            _ => BadCat,
        };
        // Digits only, exactly that many.
        string Number(int digits, double now, Action<int> set) =>
            arg.Length == 0 ? $"{id}{((int)Math.Round(now)).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0')};"
            : arg.Length == digits && int.TryParse(arg, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? Run(() => set(n))
            : BadCat;
        // A sign, then the digits; width counts both.
        string Signed(int width, double now, Action<int> set)
        {
            if (arg.Length == 0)
            {
                int n = (int)Math.Round(now), most = (int)Math.Pow(10, width - 1) - 1;
                return $"{id}{(n < 0 ? '-' : '+')}{Math.Min(Math.Abs(n), most).ToString(CultureInfo.InvariantCulture).PadLeft(width - 1, '0')};";
            }
            return arg.Length == width && int.TryParse(arg, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v)
                ? Run(() => set(v)) : BadCat;
        }
        string Do(Action action) => arg.Length == 0 ? Run(action) : BadCat;
        // A transmitter's setting, on a receiver.
        string Tx(Func<string> command) => CanTransmit ? command() : BadCat;

        switch (id)
        {
            // ---- VFO A and B, split, tuning ----
            case "FR":   // 0 VFO A, 1 VFO B, 2 memory
                return arg switch
                {
                    "" => $"FR{(MemoryModeOn ? 2 : ActiveRx == SecondSlice ? 1 : 0)};",
                    "0" or "1" when !IsTransmitting => Run(() => _ = SelectVfoAsync(arg == "1")),
                    "2" when !IsTransmitting => EnterMemoryMode() ? NoReply : BadCat,
                    _ => BadCat,
                };
            case "FT" or "ZZSP" or "ZZSW":
                return arg.Length > 0 && (IsTransmitting || !CanTransmit) ? BadCat : OnOff(IsSplit, on => _ = SetSplitAsync(on));
            case "FB" or "ZZFB":
                // VFO B is the second slice while it is on; the engine has its own idea of one otherwise.
                if (!SliceOn(SecondSlice)) return null;
                if (arg.Length == 0) return $"{id}{RxHz(SecondSlice).ToString("00000000000", CultureInfo.InvariantCulture)};";
                if (arg.Length != 11 || !long.TryParse(arg, NumberStyles.None, CultureInfo.InvariantCulture, out long b)
                    || VfoLocked || !SimpleHPSDR.Band.Tunable(b)) return BadCat;
                return Run(() => { if (ActiveRx == SecondSlice) TuneTo(b); else _ = TuneSliceAsync(SecondSlice, b); });
            case "ZZVS":   // 0 A to B, 1 B to A, 2 exchange, 3 add the RIT or XIT offset
                if (IsTransmitting) return BadCat;
                switch (arg)
                {
                    case "0": return Run(() => _ = CopySliceToAsync(0, SecondSlice));
                    case "1" when SliceOn(SecondSlice): return Run(() => _ = CopySliceToAsync(SecondSlice, 0));
                    case "2" when CanSwapSlices: return Run(() => SwapSlicesCommand.Execute(null));
                    case "3": return Run(AddOffsetToVfo);
                    default: return BadCat;
                }
            case "ZZVL": return OnOff(VfoLocked, _ => ToggleVfoLockCommand.Execute(null));
            case "ZZSA": return Do(() => TurnDial(-1));
            case "ZZSB": return Do(() => TurnDial(1));
            case "ZZAC":
                // A step the size of a digit on the display selects that digit, as TS does; others are the app's own steps.
                return Number(2, Nearest(ThetisSteps, SelectedDigit > 0 ? (int)Math.Pow(10, SelectedDigit) : StepHz), n =>
                {
                    if (n >= ThetisSteps.Length) return;
                    int size = ThetisSteps[n], digit = Enumerable.Range(1, LastDigit).FirstOrDefault(d => size == (int)Math.Pow(10, d));
                    if (digit > 0) SelectDigit(digit);
                    else if (TuneSteps.FirstOrDefault(c => c.Value is int hz && hz == size) is { } step)
                    {
                        step.Select.Execute(null);
                        SelectDigit(0);
                    }
                });
            case "ZZBS":
            {
                if (arg.Length == 0) return $"ZZBS{(SimpleHPSDR.Band.Find(VfoHz) is { } now && int.TryParse(now.Name, out int m) ? m : 888):000};";
                string name = arg.TrimStart('0');
                var band = arg.Length == 3 ? Bands.FirstOrDefault(c => c.Value is Band x && x.Name == name) : null;
                return band is null ? BadCat : Run(() => { LeaveMemoryMode(); band.Select.Execute(null); });
            }

            // ---- RIT and XIT ----
            case "ZZRT": return OnOff(RitOn, _ => ToggleRitCommand.Execute(null));
            case "ZZXS": return OnOff(XitOn, _ => ToggleXitCommand.Execute(null));
            case "ZZRF": return Signed(5, RitHz, SetRitHz);
            case "ZZXF": return Signed(5, XitHz, SetXitHz);
            case "ZZRU" or "ZZRD":
                return arg.Length > 0 ? Signed(5, 0, SetRitHz) : Run(() => NudgeRit(id == "ZZRU" ? 1 : -1));
            case "ZZRC": return Do(ClearRit);
            case "ZZXC": return Do(ClearXit);

            // ---- filter, IF shift, notch ----
            case "ZZFI":
                return Number(2, Math.Max(0, FilterIndex(null)), n => { if (n < Filters.Count) { ForgetIfShift(); _ = SelectFilterAsync(Filters[n]); } });
            case "ZZFL": return Signed(5, FilterLowHz, n => SetFilterEdges(n, FilterHighHz));
            case "ZZFH": return Signed(5, FilterHighHz, n => SetFilterEdges(FilterLowHz, n));
            case "ZZIS": return Number(5, FilterHighHz - FilterLowHz, SetFilterWidth);
            case "ZZIT": return Signed(5, IfShiftOn ? IfShiftHz : 0, n => SetIfShift(n != 0, n));
            case "ZZIU": return Do(() => SetIfShift(false, 0));
            case "ZZNT": return OnOff(AnfOn, _ => ToggleAnfCommand.Execute(null));

            // ---- gain, AGC, squelch, noise blankers ----
            case "ZZAG": return Number(3, (AfGainDb - AfMinDb) / (AfMaxDb - AfMinDb) * 100,
                n => AfGainDb = Math.Round(AfMinDb + Math.Min(n, 100) / 100.0 * (AfMaxDb - AfMinDb)));
            case "ZZMA": return OnOff(Muted, on => Muted = on);
            case "ZZGT":
                return Number(1, (int)_agcMode, n =>
                {
                    if (AgcAuto) ToggleAgcAutoCommand.Execute(null);
                    AgcSpeedChoices.FirstOrDefault(c => c.Value is AgcMode m && (int)m == n)?.Select.Execute(null);
                });
            case "ZZAR": return Signed(4, AgcTopDb, n => AgcTopDb = Math.Clamp(n, 30, 120));
            case "ZZSO": return OnOff(SquelchOn, _ => ToggleSquelchCommand.Execute(null));
            // Thetis's number is dB below 0, so a larger one opens the squelch; the app's 0 to 100 is the other way up.
            case "ZZSQ": return Number(3, (100 - SquelchLevel) / 100 * SquelchSpanDb,
                n => SquelchLevel = Math.Round(100 - Math.Min(n, SquelchSpanDb) * 100.0 / SquelchSpanDb));
            case "ZZNA": return OnOff(NbLabel == "NB1", on => SelectBlanker(on ? Blanker.Nb1 : Blanker.Off));
            case "ZZNB": return OnOff(NbLabel == "NB2", on => SelectBlanker(on ? Blanker.Nb2 : Blanker.Off));
            case "ZZNL": return Number(3, NbThreshold.Value, n => NbThreshold.Value = Math.Clamp(n, 0, NbThreshold.Max));
            case "ZZPA":   // 0 neither, 1 the preamp, 2 to 4 are 10 to 30 dB
                return Number(1, FrontEndPosition switch { 0 => 1, 1 => 0, var p => p },
                    n => { if (n <= 4) SetFrontEnd(n switch { 0 => 1, 1 => 0, _ => n }); });
            case "ZZRX": return IsUsbRadio ? BadCat : Number(2, AttenDb, SetAttenuatorDb);

            // ---- transmit ----
            case "ZZTU": return Tx(() => OnOff(TunOn, on => TunOn = on));
            case "ZZTO": return Tx(() => Number(3, TunePct, n => TunePct = Math.Min(n, TuneCeilingPct)));
            case "ZZMG": return Tx(() => Signed(3, MicGainDb, n => MicGainDb = Math.Clamp(n, -20, 40)));
            case "ZZCP": return Tx(() => OnOff(CompressorOn, on => SetCompressor(on, CompressorGainDb)));
            case "ZZCT": return Tx(() => Number(2, CompressorGainDb, n => SetCompressor(CompressorOn, n)));
            case "ZZVE": return Tx(() => OnOff(VoxOn, on => VoxOn = on));
            case "ZZVG": return Tx(() => Number(4, (VoxThresholdDb + VoxSpanDb) / VoxSpanDb * VoxScale,
                n => VoxThresholdDb = Math.Round(-VoxSpanDb + (double)Math.Min(n, VoxScale) / VoxScale * VoxSpanDb)));
            case "ZZXH": return Tx(() => Number(4, VoxDelayMs, n => VoxDelayMs = Math.Clamp(n, 100, VoxDelayMaximum)));
            case "ZZMO": return Tx(() => OnOff(MonitorOnTransmit || MonitorPreview, on => SetMonitorModes(false, on)));
            case "ZZTM": return Tx(() => Number(3, MonitorPct, n => MonitorPct = Math.Min(n, 100)));
            case "ZZCB": return Tx(() => OnOff(CwBreakIn, on => CwBreakIn = on));
            case "ZZCS": return Number(2, CwWpm, n => CwWpm = Math.Clamp(n, 5, 50));
            case "ZZCL": return Number(4, CwSidetoneHz, n => CwSidetoneHz = Math.Clamp(n, 200, 1200));
            case "ZZTA": return Tx(() => OnOff(FmCtcssOn, on => FmCtcssOn = on));
            case "ZZTB":
                return Tx(() => Number(2, CtcssTones.ToList().FindIndex(t => Math.Abs(t - FmCtcssTone) < 0.05) + 1,
                    n => { if (n >= 1 && n <= CtcssTones.Count) FmCtcssTone = CtcssTones[n - 1]; }));
            case "ZZMT":
                if (arg.Length == 0)
                    return ThetisMeters.FirstOrDefault(m => m.Kind.ToString() == _settings.RetroMeter) is { Kind: var kind } found
                        && kind.ToString() == _settings.RetroMeter ? $"ZZMT{found.Index:00};" : BadCat;
                foreach (var (index, k) in ThetisMeters)
                    if (arg == index.ToString("00")) return Run(() =>
                    {
                        _settings.RetroMeter = k.ToString();
                        _settings.Save();
                        OnPropertyChanged(nameof(AppSettings));
                    });
                return BadCat;

            // ---- memories (channels 001 to 048) and scan ----
            case "ZZMV": return arg.Length == 0 ? $"ZZMV{Memories.Count(m => !m.IsEmpty):000};" : BadCat;
            case "ZZMX": return Channel(arg, 3) is { } recall && !IsTransmitting && !Memories[recall - 1].IsEmpty
                    && SelectMemory(recall) && (MemoryModeOn || MemoryToVfo()) ? NoReply : BadCat;
            case "ZZMZ": return Channel(arg, 3) is { } store ? Run(() => StoreIn(store)) : BadCat;
            case "ZZMY":
            {
                int free = Memories.ToList().FindIndex(m => m.IsEmpty) + 1;
                return arg.Length == 0 && free > 0 ? Run(() => StoreIn(free)) : BadCat;
            }
            case "ZZMW": return Channel(arg, 3) is { } clear && !Memories[clear - 1].IsEmpty ? Run(() => { ChooseChannel(clear); ClearMemory(); }) : BadCat;
            case "MC":   // Kenwood: a bank digit or space, then two digits
                if (arg.Length == 0) return $"MC{MemoryNumber:000};";
                return Channel(arg.Replace(' ', '0'), 3) is { } choose && !IsTransmitting && SelectMemory(choose) ? NoReply : BadCat;
            case "SC":
                return arg switch
                {
                    "" => $"SC{(ScanOn ? 1 : 0)};",
                    "0" => Run(StopScan),
                    "1" => StartScan() ? NoReply : BadCat,
                    _ => BadCat,
                };
            default: return null;
        }
    }

    private static string Run(Action action)
    {
        action();
        return NoReply;
    }

    private static int? Channel(string arg, int digits) =>
        arg.Length == digits && int.TryParse(arg, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n is >= 1 and <= MemoryCount ? n : null;

    // Choose without tuning to it, as SelectMemory would in memory mode.
    private void ChooseChannel(int number)
    {
        LeaveMemoryMode();
        SelectMemory(number);
    }

    private void StoreIn(int number)
    {
        ChooseChannel(number);
        WriteMemory(ask: false);
    }

    private static int Nearest(int[] steps, int hz)
    {
        int best = 0;
        for (int i = 1; i < steps.Length; i++)
            if (Math.Abs(steps[i] - hz) < Math.Abs(steps[best] - hz)) best = i;
        return best;
    }

    private void SetRitHz(int hz) => NudgeRit((int)Math.Round((Math.Clamp(hz, -MaxFourDigits, MaxFourDigits) - RitHz) / (double)OffsetStepHz));
    private void SetXitHz(int hz) => NudgeXit((int)Math.Round((Math.Clamp(hz, -MaxFourDigits, MaxFourDigits) - XitHz) / (double)OffsetStepHz));

    /// <summary>FUNC, CLEAR: move the frequency by the RIT or XIT offset, then clear both.</summary>
    public void AddOffsetToVfo()
    {
        long shift = RitOn ? RitHz : XitOn ? XitHz : 0;
        if (shift != 0)
        {
            if (VfoLocked) { Status = "VFO is locked."; return; }
            TuneTo(VfoHz + shift);
        }
        ClearRit();
        ClearXit();
    }

    private void SetFilterEdges(int lo, int hi)
    {
        if (hi - lo < MinFilterWidthHz) return;
        ForgetIfShift();
        DragFilter(lo, hi);
    }

    private void SelectBlanker(Blanker want) =>
        NoiseBlankers.FirstOrDefault(c => c.Value is Blanker b && b == want)?.Select.Execute(null);
}
