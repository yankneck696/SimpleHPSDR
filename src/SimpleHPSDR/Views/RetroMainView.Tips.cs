using Avalonia.Controls;
using SimpleHPSDR.Controls.Retro;

namespace SimpleHPSDR.Views;

/// <summary>
/// The retro panel's tooltips: every key, knob
/// and lamp says which SimpleHPSDR function is behind it. The controls the app
/// has no counterpart for still turn and click, and say so here.
/// </summary>
public partial class RetroMainView
{
    /// <summary>Longer than the app's usual delay: the pointer rests on a knob while it is turned.</summary>
    private const int TipDelayMs = 700;

    private const string HowToTurn = "\nTurn with the wheel, by dragging up or down, or with the arrow keys.";

    private static void Tip(Control control, string text)
    {
        ToolTip.SetTip(control, control is RetroKnob ? text + HowToTurn : text);
        ToolTip.SetShowDelay(control, TipDelayMs);
        control.IsHitTestVisible = true;   // the lamps take no input otherwise
    }

    private static void NotWired(Control control, string name, string why) =>
        Tip(control, $"{name}: not connected. {why}");

    private void SetTips()
    {
        // ---- upper left ----
        Tip(PowerKey, "POWER: choose a radio and connect.\nWhile connected, hold it for a second to disconnect and choose another.");
        Tip(WaitLamp, "WAIT: lit while the tune carrier is on.");
        Tip(TunerLamp, "TUNER: lit while the tune carrier is on.");
        Tip(SendKey, "TRANSMIT/RECEIVE: transmit (MOX) on or off. While anything is on the air, it unkeys everything.");
        Tip(ProcKey, "COMP: the speech compressor on or off. (Its gain is in Config > TX Audio.)");
        Tip(MoniKey, "MONI: hear your own audio while transmitting (TX Mon). Off turns both monitor switches off.");
        Tip(AtTuneKey, "TUNER: the tune carrier on or off (it transmits), for an external tuner. While it is on, RF PWR sets the tune level.");

        // ---- meter, indicators, display, strip ----
        ToolTip.SetTip(Meter, "Signal on receive. On transmit, what the METER switch says.");
        Tip(OnAirLamp, "TRANSMIT: lit while transmitting (MOX or the tune carrier).");
        Tip(ReceiveLamp, "RECEIVE: lit while receiving.");
        Tip(DataLamp, "DATA: lit in a digital mode (DIGU or DIGL).");
        Tip(FmToneLamp, "FM TONE: lit in FM with the transmit tone (CTCSS) on.");
        Tip(ScopeKey, "SCOPE: shows or hides the panadapter above the panel. (Not on the original radio.)");
        Tip(MenuKey, "CONFIG: opens Config. (Not on the original radio.)");

        // ---- lower left ----
        Tip(AgcSwitch, "AGC: OFF is fixed gain; FAST and SLOW are manual AGC at that speed. Right-click for automatic AGC on or off.");
        Tip(MeterSwitch, "METER: what the needle shows on transmit: SWR, power, ALC or compression. (No radio here reports Ic or Vc.)");
        Tip(NbLevelKnob, "NB LEVEL: the noise blanker threshold. Clockwise blanks more.");
        Tip(KeySpeedKnob, "ELEC-KEY SPEED: CW keyer speed, 5 to 50 WPM.");
        Tip(VoxDelayKnob, "VOX DELAY: how long VOX holds transmit after you stop speaking.");
        Tip(Nb1Key, "NB: noise blanker 1 on or off.");
        Tip(Nb2Key, "NB WIDE: noise blanker 2 on or off.");
        NotWired(KeyFastKey, "FAST/SLOW", "ELEC-KEY SPEED covers the whole range.");
        Tip(VoxKey, "VOX: voice-operated transmit on or off.");
        Tip(BreakInKey, "FULL BK-IN: CW break-in on or off. (The hang time is in the CW panel.)");
        Tip(AttSwitch, "PRE/ATT: the preamp, neither, or 10, 20 or 30 dB of attenuation."
            + " On a USB receiver, its LNA step instead: from the most gain to the least (turns Auto LNA off).");
        Tip(RfKnob, "RF (outer): the AGC threshold (AGC-T), the nearest thing SimpleHPSDR has to RF gain.");
        Tip(AfKnob, "AF (inner): volume.");
        Tip(SqlKnob, "SQL (outer): squelch level. Fully anticlockwise is squelch off.");
        Tip(PitchKnob, "CW PITCH (inner): CW pitch (sidetone), 200 to 1200 Hz.");
        Tip(PwrKnob, "RF PWR (outer): transmit drive. While the tune carrier is on, it sets the tune level instead.");
        Tip(MicKnob, "MIC GAIN (inner): microphone gain, -20 to 40 dB.");
        Tip(SpeechKey, "SPEECH: puts the frequency, mode and signal on the status line.\nFUNC, SPEECH: plays voice keyer message 1 on the air (it transmits); SPEECH stops it.");
        Tip(RxToneKnob, "RX TONE: the receive filter's high cut. Anticlockwise is a softer sound.");
        Tip(MoniKnob, "MONITOR GAIN: monitor level.");
        Tip(VoxGainKnob, "VOX GAIN: VOX sensitivity. Clockwise triggers on quieter speech.");
        NotWired(MicToneKnob, "MIC TONE", "The transmit equalizer is in Config > TX Audio.");

        // ---- mode keys ----
        Tip(SsbKey, "SSB: LSB below 10 MHz, USB above; press again for the other.");
        Tip(CwKey, "CW/N: CW; press again for the next narrower filter, and again for the usual one.\nFUNC, CW/N: the other sideband (CWU or CWL).");
        Tip(RttyKey, "RTTY/N: digital lower (DIGL; SimpleHPSDR has no RTTY mode of its own); again for narrow.\nFUNC, RTTY/N: digital upper (DIGU).");
        Tip(AmKey, "AM/N: AM; press again for narrow.\nFUNC, AM/N: synchronous AM (SAM).");
        Tip(FmKey, "FM/TONE: FM; press again for the transmit tone (CTCSS) on or off. The tone itself is on the desktop layout's Mode button, right-click.");
        Tip(DataKey, "DATA: changes between SSB and the digital mode on the same sideband.");

        // ---- tuning, VFOs, keypad ----
        Tip(MainDial, "Main tuning: tunes the VFO in use by the tuning step, or changes the digit TS has selected.");
        Tip(FLockKey, "LOCK: locks the VFO.");
        Tip(TsKey, "TS: selects the digit the main knob changes, marked in red under it. Each press moves one digit left, from 10 Hz to 10 MHz and round again.\nFUNC, TS: none, back to the tuning step.");
        Tip(ABKey, "A=B: copies the VFO in use to the other one, turning it on.\nFUNC, A=B: exchanges the two frequencies.");
        Tip(SplitKey, "SPLIT: transmit on the other VFO, turning it on if it is off. (It selects only; nothing is keyed.)");
        Tip(VfoKey, "VFO A/B: goes to the other VFO, turning B on if it is off. Transmit comes along; in split the two change places."
            + "\nB is a second receiver here, so both are heard while it is on. FUNC, VFO A/B: B on or off.");
        Tip(MemoKey, "VFO/MEMO: memory mode, where MEMORY-CH steps through the stored memories. Press again for the VFO.");
        (RetroButton Key, string Mhz, string Band)[] bands =
        [
            (Band1Key, "1.8", "160 m"), (Band2Key, "3.5", "80 m"), (Band3Key, "7", "40 m"), (Band4Key, "10", "30 m"),
            (Band5Key, "14", "20 m"), (Band6Key, "18", "17 m"), (Band7Key, "21", "15 m"), (Band8Key, "24.5", "12 m"),
            (Band9Key, "28", "10 m"),
        ];
        foreach (var (key, mhz, band) in bands)
            Tip(key, $"{mhz} MHz: {band}, back where you last were on it. After FUNC or ENT: the digit {key.Label}.");
        Tip(Band0Key, "29 MHz: the top of 10 m. After FUNC or ENT: the digit 0.");
        Tip(PointKey, "The decimal point, while keying in a frequency.");
        Tip(EntKey, "ENT: tunes to the frequency keyed in. With none started, starts one (as FUNC and a digit do).");
        Tip(MhzDownKey, "1 MHz down.");
        Tip(MhzUpKey, "1 MHz up.");

        // ---- right ----
        Tip(FuncKey, "FUNC: the next key does its second function; with a digit, it starts keying in a frequency. While keying, cancels.");
        NotWired(SelectKey, "SELECT", "SCAN goes through every stored memory.");
        Tip(ScanKey, "SCAN: goes through the stored memories, waiting up to 10 seconds on a signal over S5. Tuning or transmitting stops it.");
        Tip(IfShiftKey, "IF SHIFT: turns the shift set by the knob below on or off.");
        Tip(CwNarrowKey, "CW 250Hz: a 250 Hz filter in CW; press again for the usual one.");
        Tip(NotchKey, "NOTCH: the automatic notch filter (ANF) on or off.");
        Tip(IfShiftKnob, "IF SHIFT: moves the receive filter up or down, up to 1 kHz, without changing its width. Needs IF SHIFT pressed.");
        NotWired(NotchKnob, "NOTCH", "SimpleHPSDR places its notches on the panadapter; the NOTCH key is the automatic notch.");
        Tip(RitKey, "RIT: receive offset on or off. The RIT/⊿TX knob sets it.");
        Tip(XitKey, "⊿TX: transmit offset (XIT) on or off. The RIT/⊿TX knob sets it.");
        Tip(ClearKey, "CLEAR: sets the RIT and ⊿TX offsets back to zero.\nFUNC, CLEAR: moves the frequency by the offset first.");
        Tip(MemToVfoKey, "M▸VFO: tunes the VFO to the selected memory. In memory mode: back to the VFO on the memory's frequency.");
        Tip(WriteKey, "WRITE: stores the frequency and mode in the memory shown in red. Over a stored one, press twice.\nFUNC, WRITE (M-CL): clears that memory.");
        Tip(RitKnob, "RIT/⊿TX: moves whichever of RIT and ⊿TX is on.");
        Tip(ChannelKnob, "MEMORY-CH: chooses the memory, 1 to 48 (A1 to C16 on the Mem buttons). In memory mode, the stored ones, tuning to each.");
    }
}
