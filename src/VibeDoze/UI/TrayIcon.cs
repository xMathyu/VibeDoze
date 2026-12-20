using System.Drawing;
using VibeDoze.Core;
using WinForms = System.Windows.Forms;

namespace VibeDoze.UI;

/// <summary>
/// Notification-area icon: left click opens the panel, right click turns VibeDoze on or off (no menu: everything
/// else lives in the panel). The icon dims while it's paused.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Engine _engine;
    private readonly App _app;
    private readonly WinForms.NotifyIcon _icon;
    private readonly Dictionary<TrayState, Icon> _icons = new();
    private TrayState? _state;
    private string _tooltip = string.Empty;
    private bool _disposed;

    public TrayIcon(Engine engine, App app)
    {
        _engine = engine;
        _app = app;
        BuildIcons();

        _icon = new WinForms.NotifyIcon
        {
            Icon = _icons[TrayState.Idle],
            Text = "VibeDoze",
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left) _app.TogglePanel();
            else if (e.Button == WinForms.MouseButtons.Right) ToggleEnabled();
        };
        _icon.BalloonTipClicked += (_, _) => _app.ShowPanel();

        _engine.Updated += Refresh;
        ThemeManager.Changed += OnThemeChanged;
        Loc.Changed += Refresh;
        Refresh();
    }

    public void ShowBalloon(string title, string message) =>
        _icon.ShowBalloonTip(6000, title, message, WinForms.ToolTipIcon.None);

    private void ToggleEnabled()
    {
        var s = _engine.Settings;
        s.Enabled = !s.Enabled;
        Log.Info(s.Enabled ? "Activado con clic derecho en el icono" : "En pausa con clic derecho en el icono");
        _engine.SaveSettings(); // refreshes the icon and the panel right away
    }

    private void BuildIcons()
    {
        foreach (var icon in _icons.Values) icon.Dispose();
        _icons.Clear();
        int size = Math.Max(16, WinForms.SystemInformation.SmallIconSize.Width);
        foreach (var state in Enum.GetValues<TrayState>())
            _icons[state] = IconFactory.Create(state, size, ThemeManager.TaskbarDark);
    }

    private void OnThemeChanged()
    {
        if (_disposed) return;
        BuildIcons();
        _state = null;
        Refresh();
    }

    private void Refresh()
    {
        var state = StateOf(_engine);
        if (state != _state)
        {
            _icon.Icon = _icons[state];
            _state = state;
        }

        var tip = "VibeDoze — " + _engine.Headline;
        if (_engine.KeepActiveUntilUtc is { } until)
            tip += Loc.T($"\nMantener activa: {Format.Remaining(until - DateTime.UtcNow)}", $"\nKeep active: {Format.Remaining(until - DateTime.UtcNow)}");
        if (_engine.Thermal.TemperatureC is { } t) tip += Loc.T($"\nTemperatura: {ThermalMonitor.Format(t)}", $"\nTemperature: {ThermalMonitor.Format(t)}");
        // Last, so it's what gets cut if the tooltip is too long: a right click without a menu isn't what people expect.
        tip += _engine.Settings.Enabled ? Loc.T("\nClic derecho: pausar", "\nRight-click: pause") : Loc.T("\nClic derecho: activar", "\nRight-click: turn on");
        if (tip.Length > 127) tip = tip[..127];
        if (tip != _tooltip)
        {
            _icon.Text = tip;
            _tooltip = tip;
        }
    }

    internal static TrayState StateOf(Engine engine) => engine.Mode switch
    {
        EngineMode.Paused => TrayState.Paused,
        EngineMode.Awake => TrayState.Awake,
        EngineMode.Held => TrayState.Held,
        EngineMode.Countdown => engine.Pending?.Source == ActionSource.Thermal ? TrayState.Alert : TrayState.Held,
        _ => TrayState.Idle,
    };

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _engine.Updated -= Refresh;
        ThemeManager.Changed -= OnThemeChanged;
        Loc.Changed -= Refresh;
        _icon.Visible = false;
        _icon.Dispose();
        foreach (var icon in _icons.Values) icon.Dispose();
    }
}
