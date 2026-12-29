using Avalonia.Threading;
using SimpleHPSDR.Contracts;

namespace SimpleHPSDR.ViewModels;

/// <summary>
/// VFO A/B, memory mode, memory scan and the narrow filters the way an Icom of
/// the IC-765's time works them, over the app's own slices, 48 memories and
/// filter buttons. The retro panel's keys, CI-V and panel CAT all use these.
/// </summary>
public sealed partial class MainViewModel
{
    // ---- VFO A and B ---------------------------------------------------

    /// <summary>The slice standing for the VFO not in use: B, or A while B is.</summary>
    public int OtherVfo => ActiveRx == SecondSlice ? 0 : SecondSlice;

    /// <summary>Transmit is on another slice than the one in use.</summary>
    public bool IsSplit => SliceCount > 1 && TxRx != ActiveRx;

    /// <summary>VFO A/B: go to the other VFO, turning it on if it is off.
    /// Transmit comes along; in split, the two change places.</summary>
    public async Task SelectVfoAsync(bool b)
    {
        int to = b ? SecondSlice : 0, from = ActiveRx;
        if (!IsConnected || to == from) { LeaveMemoryMode(); return; }
        if (IsTransmitting) { Status = "Unkey before changing VFO."; return; }
        bool split = IsSplit;
        LeaveMemoryMode();
        if (!SliceOn(to)) await AddSliceAsync(to, VfoHz);
        if (!SliceOn(to)) return;   // the status line says why
        if (ActiveRx != to) await MakeActiveAsync(to);
        int tx = split ? from : to;
        if (CanTransmit && TxRx != tx && SliceOn(tx)) await TransmitOnAsync(tx);
    }

    /// <summary>SPLIT on: transmit on the other VFO (turned on, on this
    /// frequency, if it is off). Off: transmit where you listen.</summary>
    public async Task SetSplitAsync(bool on)
    {
        if (!IsConnected || !CanTransmit || on == IsSplit) return;
        if (IsTransmitting) { Status = "Unkey before changing split."; return; }
        int here = ActiveRx, other = OtherVfo;
        if (on && !SliceOn(other))
        {
            await AddSliceAsync(other, VfoHz);
            if (!SliceOn(other)) return;
            if (ActiveRx != here) await MakeActiveAsync(here);
        }
        await TransmitOnAsync(on ? other : here);
    }

    // ---- TS: the digit the dial turns -----------------------------------

    /// <summary>The digits the retro display has: 10 Hz is 1, 10 MHz is 7.</summary>
    public const int LastDigit = 7;

    /// <summary>The digit the main dial changes, or 0: the app's tuning step.</summary>
    public int SelectedDigit { get; private set; }

    /// <summary>TS: from 10 Hz leftwards to 10 MHz, then round to 10 Hz again.</summary>
    public void NextDigit() => SelectDigit(SelectedDigit % LastDigit + 1);

    public void SelectDigit(int digit)
    {
        SelectedDigit = Math.Clamp(digit, 0, LastDigit);
        Status = SelectedDigit == 0 ? $"Tuning by the step, {StepHz} Hz." : $"The dial tunes {DigitText(SelectedDigit)} a click.";
        OnPropertyChanged(nameof(SelectedDigit));
    }

    private static string DigitText(int digit)
    {
        long hz = (long)Math.Pow(10, digit);
        return hz >= 1_000_000 ? $"{hz / 1_000_000} MHz" : hz >= 1000 ? $"{hz / 1000} kHz" : $"{hz} Hz";
    }

    /// <summary>The main dial: the selected digit, carrying into those above it
    /// and leaving those below it alone; with none selected, the tuning step.</summary>
    public void TurnDial(int clicks)
    {
        if (SelectedDigit > 0) TuneDigit(SelectedDigit, clicks);
        else TuneBySteps(clicks);
    }

    // ---- memory mode ---------------------------------------------------

    /// <summary>In memory mode the channel knob steps through the stored memories.</summary>
    public bool MemoryModeOn { get; private set; }

    /// <summary>The memory selected, 1 to 48 (A1 to C16 on the Mem buttons).</summary>
    public int MemoryNumber { get; private set; } = 1;

    private MemoryButton SelectedMemory => Memories[MemoryNumber - 1];
    private int _overwriteArmed;   // the memory WRITE has asked about, or 0

    private void NoteMemory()
    {
        OnPropertyChanged(nameof(MemoryModeOn));
        OnPropertyChanged(nameof(MemoryNumber));
    }

    public void LeaveMemoryMode()
    {
        StopScan();
        if (!MemoryModeOn) return;
        MemoryModeOn = false;
        NoteMemory();
    }

    /// <summary>VFO/MEMO. Memory mode starts on the selected memory, or the next stored one.</summary>
    public bool EnterMemoryMode()
    {
        if (!IsConnected) return false;
        int? n = SelectedMemory.IsEmpty ? NextStored(1) : MemoryNumber;
        if (n is not { } number)
        {
            Status = "No memories stored yet: WRITE stores this frequency and mode.";
            return false;
        }
        MemoryModeOn = true;
        return SelectMemory(number);
    }

    /// <summary>Choose a memory; in memory mode, tune to it. False if there is none, or it is empty in memory mode.</summary>
    public bool SelectMemory(int number)
    {
        if (!IsConnected || number < 1 || number > MemoryCount) return false;
        if (MemoryModeOn && Memories[number - 1].IsEmpty) return false;
        _overwriteArmed = 0;
        MemoryNumber = number;
        NoteMemory();
        var m = SelectedMemory;
        if (MemoryModeOn) _ = m.Recall.ExecuteAsync(null);
        else Status = m.IsEmpty ? $"Memory {number} ({m.Name}) is empty." : $"Memory {number} ({m.Name}): {m.Top} MHz {m.Bottom}.";
        return true;
    }

    /// <summary>The MEMORY-CH knob: every memory, or in memory mode the stored ones.</summary>
    public void StepMemory(int clicks)
    {
        if (clicks == 0) return;
        StopScan();
        if (MemoryModeOn)
        {
            if (NextStored(Math.Sign(clicks)) is { } next) SelectMemory(next);
        }
        else SelectMemory(((MemoryNumber - 1 + clicks) % MemoryCount + MemoryCount) % MemoryCount + 1);
    }

    private int? NextStored(int direction)
    {
        for (int n = 1; n <= MemoryCount; n++)
        {
            int i = ((MemoryNumber - 1 + direction * n) % MemoryCount + MemoryCount) % MemoryCount;
            if (!Memories[i].IsEmpty) return i + 1;
        }
        return null;
    }

    /// <summary>WRITE. Over a stored memory the panel asks for a second press first.</summary>
    public void WriteMemory(bool ask)
    {
        if (!IsConnected) return;
        var m = SelectedMemory;
        if (ask && !m.IsEmpty && _overwriteArmed != MemoryNumber)
        {
            _overwriteArmed = MemoryNumber;
            Status = $"Memory {MemoryNumber} holds {m.Top} MHz {m.Bottom}: WRITE again replaces it.";
            return;
        }
        _overwriteArmed = 0;
        m.Store.Execute(null);
    }

    /// <summary>FUNC, WRITE (M-CL): empty the selected memory.</summary>
    public bool ClearMemory()
    {
        if (!IsConnected || SelectedMemory.IsEmpty) return false;
        StopScan();
        _overwriteArmed = 0;
        _settings.Memories[MemoryNumber - 1] = null;
        _settings.Save();
        SelectedMemory.Slot = null;
        if (MemoryModeOn) LeaveMemoryMode();
        Status = $"Memory {MemoryNumber} ({SelectedMemory.Name}) cleared.";
        NoteMemory();
        return true;
    }

    /// <summary>M▸VFO: the memory's frequency and mode to the VFO.</summary>
    public bool MemoryToVfo()
    {
        if (!IsConnected) return false;
        if (MemoryModeOn)
        {
            LeaveMemoryMode();   // already tuned there
            Status = "VFO, on the memory's frequency.";
            return true;
        }
        if (SelectedMemory.IsEmpty)
        {
            Status = $"Memory {MemoryNumber} is empty.";
            return false;
        }
        _ = SelectedMemory.Recall.ExecuteAsync(null);
        return true;
    }

    // ---- memory scan ---------------------------------------------------
    // Through the stored memories. It waits on a signal over S5, then goes on;
    // tuning, keying or typing a frequency stops it.

    private const double ScanHoldDbm = -97;   // S5
    private const long ScanDwellMs = 1500, ScanHoldMs = 10_000;
    private DispatcherTimer? _scanTimer;
    private long _scanArrived, _scanHz;
    private bool _scanMoving;

    public bool ScanOn { get; private set; }

    public bool StartScan()
    {
        if (ScanOn) return true;
        if (!IsConnected || IsTransmitting || VfoLocked) return false;
        if (Memories.Count(m => !m.IsEmpty) < 2)
        {
            Status = "SCAN goes through the stored memories: store at least two.";
            return false;
        }
        if (!EnterMemoryMode()) return false;
        ScanOn = true;
        (_scanHz, _scanArrived) = (SelectedMemory.Slot!.Hz, Environment.TickCount64);
        if (_scanTimer is null)
        {
            _scanTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _scanTimer.Tick += async (_, _) => await ScanTickAsync();
        }
        _scanTimer.Start();
        OnPropertyChanged(nameof(ScanOn));
        return true;
    }

    public void StopScan()
    {
        if (!ScanOn) return;
        ScanOn = false;
        _scanTimer?.Stop();
        OnPropertyChanged(nameof(ScanOn));
    }

    private async Task ScanTickAsync()
    {
        if (!ScanOn || _scanMoving) return;
        if (!IsConnected || IsTransmitting || VfoLocked || EditingFrequency || VfoHz != _scanHz)
        {
            StopScan();
            return;
        }
        long here = Environment.TickCount64 - _scanArrived;
        if (here < ScanDwellMs || (SignalDbm > ScanHoldDbm && here < ScanHoldMs)) return;
        if (NextStored(1) is not { } next) { StopScan(); return; }
        _scanMoving = true;
        try
        {
            MemoryNumber = next;
            NoteMemory();
            await SelectedMemory.Recall.ExecuteAsync(null);
            (_scanHz, _scanArrived) = (VfoHz, Environment.TickCount64);
        }
        finally { _scanMoving = false; }
    }

    // ---- narrow filters ------------------------------------------------

    private int FilterIndex(string? slot) => Filters.ToList().FindIndex(f => slot is null ? f.IsSelected : f.SlotName == slot);

    /// <summary>The filter button in use is narrower than the mode's usual one.</summary>
    public bool FilterIsNarrow => FilterIndex(null) > FilterIndex(DefaultFilterSlot);

    /// <summary>The usual filter button for the mode, or the next narrower.</summary>
    public void SetNarrowFilter(bool narrow)
    {
        int i = FilterIndex(DefaultFilterSlot) + (narrow ? 1 : 0);
        if (i >= 0 && i < Filters.Count) _ = SelectFilterAsync(Filters[i]);
    }

    // ---- filter edges as audio ------------------------------------------
    // The engine's edges are offsets from the carrier: both above it on an
    // upper sideband, both below on a lower one, either side on AM and FM.
    // These work in audio terms: the low cut and the high cut.

    private const int MinFilterWidthHz = 100, MaxAudioHz = 12_000;

    private enum Side { Upper, Lower, Both }

    private static Side SideOf(int lo, int hi) => lo >= 0 ? Side.Upper : hi <= 0 ? Side.Lower : Side.Both;

    private static (int Low, int High) AudioEdges(int lo, int hi) => SideOf(lo, hi) switch
    {
        Side.Upper => (lo, hi),
        Side.Lower => (-hi, -lo),
        _ => (0, Math.Max(-lo, hi)),
    };

    private static (int Lo, int Hi) EngineEdges(Side side, int low, int high) => side switch
    {
        Side.Upper => (low, high),
        Side.Lower => (-high, -low),
        _ => (-high, high),
    };

    public int AudioHighCut => AudioEdges(FilterLowHz, FilterHighHz).High;

    public void SetAudioHighCut(int high)
    {
        ForgetIfShift();
        var (low, _) = AudioEdges(FilterLowHz, FilterHighHz);
        var (lo, hi) = EngineEdges(SideOf(FilterLowHz, FilterHighHz), low, Math.Max(high, low + MinFilterWidthHz));
        DragFilter(lo, hi);
    }

    /// <summary>The filter's width, both edges moving towards or away from the
    /// middle. A sideband's edges stay on its own side of the carrier.</summary>
    public void SetFilterWidth(int width)
    {
        ForgetIfShift();
        int lo0 = FilterLowHz, hi0 = FilterHighHz;
        var side = SideOf(lo0, hi0);
        double mid = (lo0 + hi0) / 2.0;
        int lo = (int)Math.Round(mid - width / 2.0), hi = (int)Math.Round(mid + width / 2.0);
        if (side == Side.Upper) lo = Math.Max(lo, 0);
        if (side == Side.Lower) hi = Math.Min(hi, 0);
        if (hi - lo >= MinFilterWidthHz) DragFilter(lo, hi);
    }

    // ---- IF shift ------------------------------------------------------
    // Moves both filter edges. The engine has no such setting, so the app
    // keeps the edges it started from, and those it last set.

    public const int IfShiftMaxHz = 1000;
    private const long IfShiftSettleMs = 1500;
    private (int Low, int High)? _ifBase;
    private (int Lo, int Hi) _ifSet;
    private long _ifTurnedAt;

    public bool IfShiftOn { get; private set; }
    /// <summary>What the IF SHIFT knob is set to; it takes effect while <see cref="IfShiftOn"/>.</summary>
    public int IfShiftHz { get; private set; }

    public void SetIfShift(bool on, int hz)
    {
        if (!IsConnected) return;
        CheckIfShift();
        bool was = IfShiftOn;
        (IfShiftOn, IfShiftHz) = (on, Math.Clamp(hz, -IfShiftMaxHz, IfShiftMaxHz));
        if (!on && !was) { NoteIfShift(); return; }
        int lo = FilterLowHz, hi = FilterHighHz;
        var side = SideOf(lo, hi);
        if (side == Side.Both)
        {
            ForgetIfShift();
            Status = "IF SHIFT works in SSB, CW and RTTY.";
            return;
        }
        var from = _ifBase ??= AudioEdges(lo, hi);
        // Keep the whole filter on its own side of the carrier.
        int shift = on ? Math.Clamp(IfShiftHz, -from.Low, Math.Max(-from.Low, MaxAudioHz - from.High)) : 0;
        _ifSet = EngineEdges(side, from.Low + shift, from.High + shift);
        _ifTurnedAt = Environment.TickCount64;
        if (_ifSet != (lo, hi)) DragFilter(_ifSet.Lo, _ifSet.Hi);
        Status = on ? $"IF shift {shift:+0;-0;0} Hz" : "IF shift off.";
        if (!on) _ifBase = null;
        NoteIfShift();
    }

    /// <summary>The filter was changed some other way: the shift starts afresh
    /// from it. The engine's echo of a turn lags the turn, so not within a
    /// moment of one.</summary>
    public void CheckIfShift()
    {
        if (_ifBase is null || Environment.TickCount64 - _ifTurnedAt < IfShiftSettleMs) return;
        if (_ifSet != (FilterLowHz, FilterHighHz)) ForgetIfShift();
    }

    public void ForgetIfShift()
    {
        if (!IfShiftOn && IfShiftHz == 0) return;
        (IfShiftOn, IfShiftHz, _ifBase) = (false, 0, null);
        NoteIfShift();
    }

    private void NoteIfShift()
    {
        OnPropertyChanged(nameof(IfShiftOn));
        OnPropertyChanged(nameof(IfShiftHz));
    }

    // ---- preamp and attenuator -----------------------------------------

    // PRE/ATT: PRE, OFF, then the attenuator in 10 dB steps.
    private const int AttPre = 0, AttOff = 1, AttPositions = 5, AttStepDb = 10;

    public void SetFrontEnd(int position)
    {
        // A USB receiver has neither: the positions set its LNA step, from the most gain to the least.
        if (IsUsbRadio)
        {
            UsbAutoLna = false;
            UsbLnaStep = Math.Round(UsbLnaMax * position / (AttPositions - 1.0));
            Status = $"LNA {UsbLnaText}";
            return;
        }
        if (position == AttPre)
        {
            if (AttOnRx2Jack) { Status = "The RX2 input has no preamp."; return; }
            AttenDb = 0;
            PreampOn = true;
            return;
        }
        SetAttenuatorDb((position - AttOff) * AttStepDb);
    }

    /// <summary>Preamp or attenuator, not both.</summary>
    public void SetAttenuatorDb(int db)
    {
        if (PreampOn && !AttOnRx2Jack) PreampOn = false;
        AttenDb = Math.Clamp(db, 0, 31);
    }

    public int FrontEndPosition => IsUsbRadio
        ? Math.Clamp((int)Math.Round((AttPositions - 1) * UsbLnaStep / Math.Max(1, UsbLnaMax)), 0, AttPositions - 1)
        : PreampOn && !AttOnRx2Jack ? AttPre
        : Math.Clamp(AttOff + (int)Math.Round(AttenDb / AttStepDb), AttOff, AttPositions - 1);
}
