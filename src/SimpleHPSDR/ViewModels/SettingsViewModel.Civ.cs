using SimpleHPSDR.Engine;

namespace SimpleHPSDR.ViewModels;

/// <summary>Config > CAT &amp; TCI: the CI-V and panel CAT ports. Their settings are
/// the app's own, not the engine's, so each change is saved and applied at once.</summary>
public sealed partial class SettingsViewModel
{
    /// <summary>From the main window: restart the CI-V port after a change.</summary>
    public Action? RestartCiv { get; init; }

    private string _civState = "";
    /// <summary>What the port is doing; the main window keeps it up to date.</summary>
    public string CivState { get => _civState; set => SetProperty(ref _civState, value); }

    public int[] CivBaudRates { get; } = [1200, 4800, 9600, 19200];

    public bool CivOn { get => AppSettings?.CivOn ?? false; set => SetCiv(s => s.CivOn != value, s => s.CivOn = value, nameof(CivOn)); }

    /// <summary>A serial port's name, or empty for TCP on this computer.</summary>
    public string CivPort
    {
        get => AppSettings?.CivPort ?? "";
        set => SetCiv(s => s.CivPort != (value ?? "").Trim(), s => s.CivPort = (value ?? "").Trim(), nameof(CivPort));
    }

    public int CivBaud { get => AppSettings?.CivBaud ?? 9600; set => SetCiv(s => s.CivBaud != value, s => s.CivBaud = value, nameof(CivBaud)); }

    public decimal? CivTcpPort
    {
        get => AppSettings?.CivTcpPort ?? CivTcpDefault;
        set
        {
            if (value is { } v) SetCiv(s => s.CivTcpPort != (int)v, s => s.CivTcpPort = (int)v, nameof(CivTcpPort));
        }
    }

    public bool CivEcho { get => AppSettings?.CivEcho ?? true; set => SetCiv(s => s.CivEcho != value, s => s.CivEcho = value, nameof(CivEcho)); }

    public bool CivTransceive
    {
        get => AppSettings?.CivTransceive ?? true;
        set => SetCiv(s => s.CivTransceive != value, s => s.CivTransceive = value, nameof(CivTransceive));
    }

    public const int CivTcpDefault = 7650;

    private void SetCiv(Func<Settings, bool> changes, Action<Settings> set, string name)
    {
        if (AppSettings is not { } s || !changes(s)) return;
        set(s);
        s.Save();
        OnPropertyChanged(name);
        RestartCiv?.Invoke();
    }

    // ---- panel CAT -----------------------------------------------------

    /// <summary>From the main window: restart the panel CAT port after a change.</summary>
    public Action? RestartPanelCat { get; init; }

    private string _panelCatState = "";
    public string PanelCatState { get => _panelCatState; set => SetProperty(ref _panelCatState, value); }

    public int[] PanelCatBaudRates { get; } = [4800, 9600, 19200, 38400, 57600, 115200];
    public const int PanelCatTcpDefault = 19190;

    public bool PanelCatOn
    {
        get => AppSettings?.PanelCatOn ?? false;
        set => SetPanelCat(s => s.PanelCatOn != value, s => s.PanelCatOn = value, nameof(PanelCatOn));
    }

    /// <summary>A serial port's name, or empty for TCP on this computer.</summary>
    public string PanelCatPort
    {
        get => AppSettings?.PanelCatPort ?? "";
        set => SetPanelCat(s => s.PanelCatPort != (value ?? "").Trim(), s => s.PanelCatPort = (value ?? "").Trim(), nameof(PanelCatPort));
    }

    public int PanelCatBaud
    {
        get => AppSettings?.PanelCatBaud ?? 115200;
        set => SetPanelCat(s => s.PanelCatBaud != value, s => s.PanelCatBaud = value, nameof(PanelCatBaud));
    }

    public decimal? PanelCatTcpPort
    {
        get => AppSettings?.PanelCatTcpPort ?? PanelCatTcpDefault;
        set
        {
            if (value is { } v) SetPanelCat(s => s.PanelCatTcpPort != (int)v, s => s.PanelCatTcpPort = (int)v, nameof(PanelCatTcpPort));
        }
    }

    private void SetPanelCat(Func<Settings, bool> changes, Action<Settings> set, string name)
    {
        if (AppSettings is not { } s || !changes(s)) return;
        set(s);
        s.Save();
        OnPropertyChanged(name);
        RestartPanelCat?.Invoke();
    }
}
