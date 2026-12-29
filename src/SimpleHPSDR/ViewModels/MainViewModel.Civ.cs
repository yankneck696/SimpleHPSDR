using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using SimpleHPSDR.Contracts;
using SimpleHPSDR.Engine;

namespace SimpleHPSDR.ViewModels;

/// <summary>
/// The CI-V port (Config > CAT &amp; TCI): a program set to "Icom IC-765"
/// controls the app. <see cref="CivProtocol"/> reads the commands, ProgramLink
/// carries them, and the rig below turns each into what the other layouts'
/// buttons do. An IC-765 has no transmit command, so nothing here can key the radio.
/// </summary>
public sealed partial class MainViewModel
{
    private const int ProgramAnswerTimeoutMs = 1000;
    private ProgramLink? _civ;
    private DispatcherTimer? _civTimer;
    private long _civSentHz;
    private byte _civSentMode;

    [ObservableProperty] private string _civStatus = "";

    partial void OnCivStatusChanged(string value)
    {
        if (_settingsView is { } open) open.CivState = value;
    }

    private void StartCiv()
    {
        if (!_settings.CivOn) return;
        var rig = new CivRig(this);
        byte address = CivProtocol.DefaultAddress;
        if (_civ is null)
        {
            _civ = new ProgramLink("CI-V")
            {
                Open = write => new CivSession(write, _settings.CivEcho, frame => OnUi(() => CivProtocol.Handle(frame, address, rig))),
            };
            _civ.StatusChanged += s => Dispatcher.UIThread.Post(() => { if (_settings.CivOn) CivStatus = s; });
        }
        _civ.Start(new ProgramLinkConfig(_settings.CivPort, _settings.CivBaud, _settings.CivTcpPort));
        (_civSentHz, _civSentMode) = (VfoHz, rig.Mode);
        _civTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => AnnounceCiv(rig));
        _civTimer.Start();
    }

    private void StopCiv()
    {
        _civTimer?.Stop();
        _civ?.Stop();
    }

    /// <summary>After Config changes it.</summary>
    public void RestartCiv()
    {
        StopCiv();
        CivStatus = "";
        StartCiv();
    }

    // The view model belongs to the UI thread; the links have their own.
    private static T? OnUi<T>(Func<T?> work) where T : class
    {
        var task = Dispatcher.UIThread.InvokeAsync(work).GetTask();
        try { return task.Wait(ProgramAnswerTimeoutMs) ? task.Result : null; }
        catch (Exception) { return null; }   // closing down
    }

    // Transceive: tell the bus when the operator, not a CI-V command, has moved.
    private void AnnounceCiv(CivRig rig)
    {
        if (!IsConnected || _civ is not { } link) return;
        var (hz, mode) = (VfoHz, rig.Mode);
        bool newHz = hz != _civSentHz, newMode = mode != _civSentMode;
        if (!newHz && !newMode) return;
        (_civSentHz, _civSentMode) = (hz, mode);
        if (!_settings.CivTransceive) return;
        Task.Run(() =>
        {
            if (newHz) link.Send(CivProtocol.AnnounceFrequency(CivProtocol.DefaultAddress, hz));
            if (newMode) link.Send(CivProtocol.AnnounceMode(CivProtocol.DefaultAddress, mode));
        });
    }

    private sealed class CivRig(MainViewModel vm) : ICivRig
    {
        public bool Ready => vm.IsConnected;
        public long FrequencyHz => vm.VfoHz;
        public (long Low, long High) BandEdges => (Band.MinHfHz, Band.MaxHz);

        public byte Mode => vm.Mode switch
        {
            RxMode.LSB => 0,
            RxMode.AM or RxMode.SAM or RxMode.DSB => 2,
            RxMode.CWL or RxMode.CWU => 3,
            RxMode.DIGL or RxMode.DIGU => 4,
            RxMode.FM => 5,
            _ => 1,
        };

        public bool SetFrequency(long hz)
        {
            if (vm.VfoLocked || !Band.Tunable(hz)) return false;
            vm.TuneTo(hz);
            vm._civSentHz = vm.VfoHz;
            return true;
        }

        public bool SetMode(byte mode)
        {
            // Already in one of the app's forms of it (CWL, DIGU, SAM): stay there.
            if (mode == Mode) return true;
            var want = mode switch
            {
                0 => RxMode.LSB, 1 => RxMode.USB, 2 => RxMode.AM, 3 => RxMode.CWU, 4 => RxMode.DIGL, _ => RxMode.FM,
            };
            vm._civSentMode = mode;
            _ = vm.SelectModeAsync(want);
            return true;
        }

        public bool SetNarrow(bool narrow)
        {
            // The mode's own filter comes with the mode; only a change needs sending.
            if (narrow != vm.FilterIsNarrow) vm.SetNarrowFilter(narrow);
            return true;
        }

        public bool VfoMode() { vm.LeaveMemoryMode(); return true; }
        public bool SelectVfo(bool b) => Unkeyed(() => _ = vm.SelectVfoAsync(b));
        public bool EqualizeVfos() => Unkeyed(() => _ = vm.CopySliceToAsync(vm.ActiveRx, vm.OtherVfo));

        public bool ExchangeVfos()
        {
            if (!vm.CanSwapSlices) return false;
            return Unkeyed(() => vm.SwapSlicesCommand.Execute(null));
        }

        public bool MemoryMode() => !vm.IsTransmitting && vm.EnterMemoryMode();
        public bool SelectMemory(int number) => !vm.IsTransmitting && vm.SelectMemory(number);
        public bool WriteMemory() { vm.WriteMemory(ask: false); return true; }
        public bool MemoryToVfo() => !vm.IsTransmitting && vm.MemoryToVfo();
        public bool ClearMemory() => vm.ClearMemory();

        public bool Scan(bool on)
        {
            if (on) return vm.StartScan();
            vm.StopScan();
            return true;
        }

        public bool Split(bool on)
        {
            if (!vm.CanTransmit) return false;
            return Unkeyed(() => _ = vm.SetSplitAsync(on));
        }

        private bool Unkeyed(Action action)
        {
            if (vm.IsTransmitting) return false;
            action();
            return true;
        }
    }
}
