using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using VibeDoze.Core;

namespace VibeDoze.UI;

/// <summary>Settings window (System Settings style): sidebar sections, grouped rows.</summary>
public partial class SettingsWindow : Window
{
    private static readonly int[] GraceOptions = { 0, 1, 2, 5, 10, 15 };
    private static readonly int[] BatteryOptions = { 5, 10, 15, 20, 30 };
    private static readonly string[] LanguageOptions = { Loc.Auto, Loc.Spanish, Loc.English };

    private readonly Engine _engine;
    private readonly App _app;
    private bool _rendering;
    private DateTime _integrationsCheckedUtc = DateTime.MinValue;
    private IntegrationStatus _claudeStatus, _codexStatus;
    private string? _integrationError;
    private Button? _copied;
    private DateTime _copiedUntilUtc;

    internal SettingsWindow(Engine engine, App app)
    {
        InitializeComponent();
        Localizer.Localize(this);
        _engine = engine;
        _app = app;
        Logo.Source = MainWindow.LoadLogo();
        Icon = MainWindow.LoadLogo(64);
        FillCombos();
        NavGeneral.IsChecked = true;

        _engine.Updated += OnEngineUpdated;
        ThemeManager.Changed += ApplyTitleBar;
        Loc.Changed += OnLanguageApplied;
        SourceInitialized += (_, _) => ApplyTitleBar();
        Closed += (_, _) =>
        {
            _engine.Updated -= OnEngineUpdated;
            ThemeManager.Changed -= ApplyTitleBar;
            Loc.Changed -= OnLanguageApplied;
        };
        Render();
    }

    internal void ShowSection(string section)
    {
        foreach (var nav in new[] { NavGeneral, NavAgents, NavLid, NavTimer, NavProtection, NavUpdates })
            if (nav.Tag as string == section) nav.IsChecked = true;
    }

    private void ApplyTitleBar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int dark = ThemeManager.AppsDark ? 1 : 0;
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
    }

    private void OnNav(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string target }) return;
        foreach (var section in new FrameworkElement[] { SecGeneral, SecAgents, SecLid, SecTimer, SecProtection, SecUpdates })
            section.Visibility = section.Name == target ? Visibility.Visible : Visibility.Collapsed;
        _integrationsCheckedUtc = DateTime.MinValue;
    }

    private void OnEngineUpdated()
    {
        if (IsVisible) Render();
    }

    /// <summary>The interface language changed: the XAML texts, the combo entries and everything the code writes.</summary>
    private void OnLanguageApplied()
    {
        Localizer.Localize(this);
        _rendering = true;
        try
        {
            RelabelCombos();
        }
        finally
        {
            _rendering = false;
        }
        Render();
    }

    internal void RenderNow() => Render();

    // ───────────── Rendering ─────────────

    private void Render()
    {
        _rendering = true;
        try
        {
            var s = _engine.Settings;
            EnabledSwitch.IsChecked = s.Enabled;
            StartupSwitch.IsChecked = StartupManager.IsEnabled();
            NotifySwitch.IsChecked = s.ShowNotifications;
            ClaudeSwitch.IsChecked = s.WatchClaude;
            CodexSwitch.IsChecked = s.WatchCodex;
            OthersSwitch.IsChecked = s.WatchOthers;
            RemoteSwitch.IsChecked = s.RemoteEnabled;
            PaperclipSwitch.IsChecked = s.PaperclipEnabled;
            LidSwitch.IsChecked = s.KeepRunningWithLidClosed;
            DisplaySwitch.IsChecked = s.KeepDisplayOn;
            ScreenOffSwitch.IsChecked = s.KeepActiveScreenOff;
            SlashRow.Visibility = SlashLight.Present ? Visibility.Visible : Visibility.Collapsed;
            SlashSwitch.IsChecked = s.SlashWhileLidClosed;
            SlashDarkRow.Visibility = SlashRow.Visibility;
            SlashDarkSwitch.IsChecked = s.SlashOffWhileOpen;
            SlashDarkSwitch.IsEnabled = s.SlashWhileLidClosed;
            SlashPreviewButton.IsEnabled = !_engine.SlashPreviewing;
            SlashPreviewButton.Content = _engine.SlashPreviewing ? Loc.T("Mira la tapa…", "Look at the lid…") : Loc.T("Probar", "Try it");
            ThermalSwitch.IsChecked = s.ThermalGuard;
            ThermalBatterySwitch.IsChecked = s.ThermalOnlyOnBattery;
            BatterySwitch.IsChecked = s.BatteryGuard;
            AutoUpdateSwitch.IsChecked = s.AutoUpdate;

            Select(LanguageCombo, s.Language);
            Select(LidDoneAction, s.LidClosedDoneAction);
            Select(ThermalAction, s.ThermalAction);
            Select(GraceCombo, s.FinishGraceMinutes, GraceLabel);
            Select(BatteryCombo, s.BatteryMinPercent, Format.Percent);
            if (!ThresholdSlider.IsMouseCaptureWithin && !ThresholdSlider.IsKeyboardFocusWithin)
                ThresholdSlider.Value = s.ThermalThresholdC;
            ThresholdText.Text = $"{(int)ThresholdSlider.Value} °C";
            if (!CustomMinutes.IsKeyboardFocusWithin) CustomMinutes.Text = s.CustomTimerMinutes.ToString();

            var agents = _engine.Agents;
            ClaudeInfo.Text = AgentSummary(AgentKind.Claude, agents);
            CodexInfo.Text = AgentSummary(AgentKind.Codex, agents);
            OthersInfo.Text = string.IsNullOrWhiteSpace(s.OtherAgents) ? Loc.T("Agrega nombres en Ajustes avanzados", "Add names in Advanced settings") : s.OtherAgents;

            LidNowText.Text = PowerController.DescribeCurrentLidAction();
            LastActionText.Text = _engine.LastAction is { } last ? Loc.T($"Última acción: {last}", $"Last action: {last}") : Loc.T("Qué hizo VibeDoze y cuándo", "What VibeDoze did and when");
            VersionText.Text = Loc.T($"Versión {Updater.CurrentVersion}", $"Version {Updater.CurrentVersion}");

            RenderTimer();
            RenderThermal();
            RenderIntegrations();
            RenderPaperclip(agents);
            RenderRemote(agents);
            RenderUpdates();
        }
        finally
        {
            _rendering = false;
        }
    }

    private string AgentSummary(AgentKind kind, IReadOnlyList<AgentProcess> agents)
    {
        var mine = agents.Where(a => a.Kind == kind).ToList();
        var local = mine.Where(a => !a.Remote).ToList(); // the detection below is this laptop's
        string detection = _engine.HookSeen(kind) ? Loc.T("detección por hooks", "detected by hooks")
            : local.Count > 0 && local.All(a => a.Server) ? Loc.T("sin hooks", "no hooks")
            : Loc.T("detección por CPU", "detected by CPU");
        if (mine.Count == 0) return Loc.T($"No está abierto · {detection}", $"Not open · {detection}");
        int working = mine.Count(a => a.Working);
        string open = mine.Count == 1 ? Loc.T("1 sesión", "1 session") : Loc.T($"{mine.Count} sesiones", $"{mine.Count} sessions");
        int remote = mine.Count - local.Count;
        if (remote > 0) open += remote == mine.Count ? Loc.T(" por SSH", " over SSH") : Loc.T($" ({remote} por SSH)", $" ({remote} over SSH)");
        return working > 0 ? Loc.T($"{open} · {working} trabajando · {detection}", $"{open} · {working} working · {detection}") : $"{open} · {detection}";
    }

    private void RenderPaperclip(IReadOnlyList<AgentProcess> agents)
    {
        var paperclip = _engine.Paperclip;
        PaperclipRow.Visibility = paperclip is null ? Visibility.Collapsed : Visibility.Visible;
        if (paperclip is null) return;

        int working = agents.Count(a => a.Kind == AgentKind.Paperclip && a.Working);
        var (text, dot) = paperclip.Status switch
        {
            PaperclipStatus.Connected when working == 0 => (Loc.T("Conectado · ningún agente trabajando", "Connected · no agent working"), "VD.GreenDot"),
            PaperclipStatus.Connected when working == 1 => (Loc.T("Conectado · 1 agente trabajando", "Connected · 1 agent working"), "VD.GreenDot"),
            PaperclipStatus.Connected => (Loc.T($"Conectado · {working} agentes trabajando", $"Connected · {working} agents working"), "VD.GreenDot"),
            PaperclipStatus.WaitingApproval => (Loc.T("Aprueba el acceso en el navegador", "Approve the access in the browser"), "VD.Orange"),
            PaperclipStatus.NeedsLogin when paperclip.KeyRejected => (Loc.T("Ya no acepta la clave de VibeDoze", "It no longer accepts VibeDoze's key"), "VD.Red"),
            PaperclipStatus.NeedsLogin => (Loc.T("Falta tu permiso para consultar a los agentes", "Needs your permission to check on the agents"), "VD.Orange"),
            PaperclipStatus.NotRunning => (Loc.T($"No está abierto en 127.0.0.1:{paperclip.Port}", $"Not running on 127.0.0.1:{paperclip.Port}"), "VD.Dim"),
            PaperclipStatus.Error => (Loc.T($"Error: {paperclip.Error}", $"Error: {paperclip.Error}"), "VD.Red"),
            _ => (Loc.T("Iniciando…", "Starting…"), "VD.Dim"),
        };
        PaperclipStatusText.Text = text;
        PaperclipDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, dot);
        PaperclipButton.Content = paperclip.Status switch
        {
            PaperclipStatus.WaitingApproval => Loc.T("Cancelar", "Cancel"),
            PaperclipStatus.NeedsLogin => Loc.T("Conectar", "Connect"),
            _ => Loc.T("Desconectar", "Disconnect"),
        };
        PaperclipButton.Visibility = paperclip.HasKey || paperclip.Status is PaperclipStatus.WaitingApproval or PaperclipStatus.NeedsLogin
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RenderRemote(IReadOnlyList<AgentProcess> agents)
    {
        var s = _engine.Settings;
        var remote = _engine.Remote;
        RemoteSteps.Visibility = s.RemoteEnabled ? Visibility.Visible : Visibility.Collapsed;
        RemoteFootnote.Visibility = RemoteSteps.Visibility;
        if (!s.RemoteEnabled) return;

        int port = s.RemotePort;
        RemoteTunnelText.Text = RemoteSetup.TunnelLine(port);
        // The token stays out of sight (screenshots); "Copiar" copies the whole command.
        string shown = s.RemoteToken.Length > 4 ? s.RemoteToken[..4] + "…" : "…";
        RemoteInstallText.Text = RemoteSetup.InstallCommand(port, shown);
        bool copied = DateTime.UtcNow < _copiedUntilUtc;
        string copy = Loc.T("Copiar", "Copy"), done = Loc.T("Copiado", "Copied");
        CopyTunnelButton.Content = copied && _copied == CopyTunnelButton ? done : copy;
        CopyInstallButton.Content = copied && _copied == CopyInstallButton ? done : copy;

        int sessions = agents.Count(a => a.Remote);
        string open = sessions switch
        {
            0 => string.Empty,
            1 => Loc.T("1 sesión · ", "1 session · "),
            _ => Loc.T($"{sessions} sesiones · ", $"{sessions} sessions · "),
        };
        var (text, dot) = remote.Error is { } error
                ? (Loc.T($"{error}. Cambia RemotePort en Ajustes avanzados.", $"{error}. Change RemotePort in Advanced settings."), "VD.Red")
            : remote.ListeningPort is null ? (Loc.T("Iniciando…", "Starting…"), "VD.Dim")
            : remote.LastContactUtc is { } last
                ? (Loc.T($"{open}último aviso de {remote.LastHost} {Format.Since(last)}", $"{open}last word from {remote.LastHost} {Format.Since(last)}"), "VD.GreenDot")
            : (Loc.T($"Esperando al servidor · escuchando en 127.0.0.1:{remote.ListeningPort}",
                $"Waiting for the server · listening on 127.0.0.1:{remote.ListeningPort}"), "VD.Orange");
        RemoteStatus.Text = text;
        RemoteDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, dot);
        RemoteFootnote.Text = Loc.T(
            $"Sin ~/.ssh/config, conéctate con ssh -R {port}:127.0.0.1:{port} usuario@servidor. " +
            "Si el SSH se corta, los avisos dejan de llegar y el turno se da por terminado a los " +
            $"{s.HookStaleMinutes} min. Con tmux en el servidor, el agente sigue aunque la laptop duerma.",
            $"Without ~/.ssh/config, connect with ssh -R {port}:127.0.0.1:{port} user@server. " +
            "If the SSH connection drops, the notices stop arriving and the turn counts as finished after " +
            $"{s.HookStaleMinutes} min. With tmux on the server, the agent keeps going even if the laptop sleeps.");
    }

    private void RenderTimer()
    {
        if (_engine.KeepActiveUntilUtc is { } until)
        {
            TimerTitle.Text = Loc.T($"Activa · quedan {Format.Remaining(until - DateTime.UtcNow)}", $"On · {Format.Remaining(until - DateTime.UtcNow)} left");
            TimerSub.Text = Loc.T($"Hasta las {Format.Clock(until)}, aunque Claude termine antes",
                $"Until {Format.Clock(until)}, even if Claude finishes earlier");
        }
        else if (_engine.KeepActive)
        {
            TimerTitle.Text = Loc.T("Activa · sin límite", "On · no limit");
            TimerSub.Text = Loc.T("Hasta que Claude termine o la desactives", "Until Claude finishes or you turn it off");
        }
        else
        {
            TimerTitle.Text = Loc.T("Desactivada", "Off");
            TimerSub.Text = Loc.T("Elige por cuánto tiempo, o sin límite hasta que Claude termine.", "Choose how long, or no limit until Claude finishes.");
        }
        ClearTimerButton.Visibility = _engine.KeepActive ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RenderThermal()
    {
        var thermal = _engine.Thermal;
        var s = _engine.Settings;
        if (thermal.Available)
        {
            string now = ThermalMonitor.Format(thermal.TemperatureC ?? 0), max = ThermalMonitor.Format(thermal.MaxSeenC);
            string text = Loc.T($"Ahora {now} · máximo {max} · sensor {thermal.SensorName}", $"Now {now} · max {max} · sensor {thermal.SensorName}");
            if (thermal.PassiveLimitPercent is < 100)
                text += Loc.T($" · Windows baja la velocidad por calor ({thermal.PassiveLimitPercent:0} %)",
                    $" · Windows is slowing down due to heat ({thermal.PassiveLimitPercent:0}%)");
            if (s.ThermalGuard && s.ThermalOnlyOnBattery && !_engine.OnBattery) text += Loc.T(" · en pausa: enchufada", " · paused: plugged in");
            ThermalInfo.Text = text;
        }
        else
        {
            ThermalInfo.Text = Loc.T("No se encontró un sensor de temperatura accesible en este equipo.", "No readable temperature sensor was found on this computer.");
        }
        ThermalOptions.IsEnabled = s.ThermalGuard;
        ThermalOptions.Opacity = s.ThermalGuard ? 1 : 0.45;
    }

    private void RenderIntegrations()
    {
        if (DateTime.UtcNow - _integrationsCheckedUtc > TimeSpan.FromSeconds(5))
        {
            _claudeStatus = _engine.ClaudeHooks.GetStatus();
            _codexStatus = _engine.CodexHooks.GetStatus();
            _integrationsCheckedUtc = DateTime.UtcNow;
        }
        var s = _engine.Settings;
        string working = Loc.T("Funcionando", "Working"), remove = Loc.T("Quitar", "Remove"), retry = Loc.T("Reintentar", "Retry"),
            turnOn = Loc.T("Activar", "Turn on"), otherLocation = Loc.T("Apunta a otra ubicación de VibeDoze", "Points to another VibeDoze location");

        var (claudeText, claudeButton, claudeDot) = _claudeStatus switch
        {
            IntegrationStatus.Installed when s.ClaudeHooksVerified => (working, remove, "VD.GreenDot"),
            IntegrationStatus.Installed => (Loc.T("Instalado · se usa en las sesiones nuevas", "Installed · used by new sessions"), remove, "VD.GreenDot"),
            IntegrationStatus.Outdated => (otherLocation, Loc.T("Reparar", "Repair"), "VD.Orange"),
            IntegrationStatus.Error => (Loc.T("No se pudo leer ~/.claude/settings.json", "Couldn't read ~/.claude/settings.json"), retry, "VD.Red"),
            _ => (Loc.T("No instalado · se usa la CPU", "Not installed · CPU is used"), turnOn, "VD.Dim"),
        };
        var (codexText, codexButton, codexDot) = _codexStatus switch
        {
            IntegrationStatus.Installed when s.CodexHooksVerified => (working, remove, "VD.GreenDot"),
            IntegrationStatus.Installed => (Loc.T("Apruébalos en Codex con /hooks", "Approve them in Codex with /hooks"), remove, "VD.Orange"),
            IntegrationStatus.Outdated => (otherLocation, Loc.T("Reparar", "Repair"), "VD.Orange"),
            IntegrationStatus.Error => (Loc.T("No se pudo leer ~/.codex/hooks.json", "Couldn't read ~/.codex/hooks.json"), retry, "VD.Red"),
            _ => (Loc.T("No instalado · la extensión los necesita", "Not installed · the extension needs them"), turnOn, "VD.Dim"),
        };

        ClaudeHookStatus.Text = claudeText;
        ClaudeHookButton.Content = claudeButton;
        ClaudeHookDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, claudeDot);
        CodexHookStatus.Text = _integrationError ?? codexText;
        CodexHookButton.Content = codexButton;
        CodexHookDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, codexDot);
    }

    private void RenderUpdates()
    {
        var u = _app.Updater;
        VersionTitle.Text = $"VibeDoze {Updater.CurrentVersion}";
        if (u is null) return;
        string latest = u.LatestVersion is { } v ? $"v{v}" : Loc.T("la versión nueva", "the new version");
        string checkedAgo = u.LastCheckUtc is { } t ? Loc.T($" · revisado {Format.Since(t)}", $" · checked {Format.Since(t)}") : string.Empty;
        UpdateStatusText.Text = u.Status switch
        {
            UpdateStatus.Checking => Loc.T("Buscando actualizaciones…", "Checking for updates…"),
            UpdateStatus.Downloading => Loc.T($"Descargando {latest}… {u.DownloadPercent ?? 0} %", $"Downloading {latest}… {u.DownloadPercent ?? 0}%"),
            UpdateStatus.Ready when _engine.Settings.AutoUpdate => Loc.T($"{latest} lista · se instala sola cuando ningún agente esté trabajando",
                $"{latest} ready · installs itself when no agent is working"),
            UpdateStatus.Ready => Loc.T($"{latest} lista para instalar", $"{latest} ready to install"),
            UpdateStatus.Available => Loc.T($"Hay una versión nueva: {latest}", $"A new version is out: {latest}"),
            UpdateStatus.UpToDate => Loc.T($"Tienes la última versión{checkedAgo}", $"You have the latest version{checkedAgo}"),
            UpdateStatus.Error => Loc.T($"No se pudo actualizar: {u.Error}", $"Couldn't update: {u.Error}"),
            _ => Loc.T("Revisa GitHub cada 6 horas", "Checks GitHub every 6 hours"),
        };
        bool ready = u.Status == UpdateStatus.Ready;
        UpdateButton.Content = ready ? Loc.T($"Actualizar a {latest}", $"Update to {latest}") : Loc.T("Buscar ahora", "Check now");
        UpdateButton.Style = (Style)FindResource(ready ? "VD.CapsuleAccent" : "VD.CapsuleFill");
        UpdateButton.Height = 30;
        UpdateButton.IsEnabled = !u.Busy;
    }

    // ───────────── Input ─────────────

    private void OnChanged(object sender, RoutedEventArgs e) => Commit();

    private void OnComboChanged(object sender, SelectionChangedEventArgs e) => Commit();

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_rendering || LanguageCombo.SelectedItem is not ComboBoxItem { Tag: string language }) return;
        if (language == _engine.Settings.Language) return;
        _engine.Settings.Language = language;
        // After the drop-down closes: the whole window is relabelled, this combo included.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(_engine.SaveSettings));
    }

    private void Commit()
    {
        if (_rendering) return;
        var s = _engine.Settings;
        s.Enabled = EnabledSwitch.IsChecked == true;
        s.ShowNotifications = NotifySwitch.IsChecked == true;
        s.WatchClaude = ClaudeSwitch.IsChecked == true;
        s.WatchCodex = CodexSwitch.IsChecked == true;
        s.WatchOthers = OthersSwitch.IsChecked == true;
        s.RemoteEnabled = RemoteSwitch.IsChecked == true;
        s.PaperclipEnabled = PaperclipSwitch.IsChecked == true;
        s.KeepRunningWithLidClosed = LidSwitch.IsChecked == true;
        s.KeepDisplayOn = DisplaySwitch.IsChecked == true;
        s.KeepActiveScreenOff = ScreenOffSwitch.IsChecked == true;
        s.SlashWhileLidClosed = SlashSwitch.IsChecked == true;
        s.SlashOffWhileOpen = SlashDarkSwitch.IsChecked == true;
        s.ThermalGuard = ThermalSwitch.IsChecked == true;
        s.ThermalOnlyOnBattery = ThermalBatterySwitch.IsChecked == true;
        s.BatteryGuard = BatterySwitch.IsChecked == true;
        s.AutoUpdate = AutoUpdateSwitch.IsChecked == true;
        s.LidClosedDoneAction = Selected(LidDoneAction, s.LidClosedDoneAction);
        s.ThermalAction = Selected(ThermalAction, s.ThermalAction);
        s.FinishGraceMinutes = Selected(GraceCombo, s.FinishGraceMinutes);
        s.BatteryMinPercent = Selected(BatteryCombo, s.BatteryMinPercent);
        s.ThermalThresholdC = (int)ThresholdSlider.Value;
        _engine.SaveSettings();
    }

    private void OnSlashPreview(object sender, RoutedEventArgs e) => _engine.PreviewSlash();

    private void OnStartupClick(object sender, RoutedEventArgs e)
    {
        if (!_rendering) StartupManager.Set(StartupSwitch.IsChecked == true);
    }

    private void OnThresholdChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ThresholdText is not null) ThresholdText.Text = $"{(int)e.NewValue} °C";
    }

    private void OnThresholdCommit(object sender, MouseButtonEventArgs e) => Commit();

    private void OnThresholdCommitKey(object sender, KeyEventArgs e) => Commit();

    private void OnTimerPreset(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out int minutes))
            _engine.StartKeepActive(minutes == 0 ? null : minutes);
    }

    private void OnCustomTimer(object sender, RoutedEventArgs e) => StartCustomTimer();

    private void OnCustomMinutesKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) StartCustomTimer();
    }

    private void StartCustomTimer()
    {
        if (!int.TryParse(CustomMinutes.Text.Trim(), out int minutes) || minutes < 1 || minutes > 24 * 60)
        {
            CustomMinutes.Text = _engine.Settings.CustomTimerMinutes.ToString();
            return;
        }
        _engine.Settings.CustomTimerMinutes = minutes;
        SettingsStore.Save(_engine.Settings);
        Keyboard.ClearFocus();
        _engine.StartKeepActive(minutes);
    }

    private void OnClearTimer(object sender, RoutedEventArgs e) => _engine.StopKeepActive();

    private void OnClaudeHookClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_claudeStatus == IntegrationStatus.Installed) _engine.ClaudeHooks.Uninstall();
            else _engine.ClaudeHooks.Install();
        }
        catch (Exception ex)
        {
            Log.Error("Hooks de Claude Code", ex);
            ClaudeHookStatus.Text = $"Error: {ex.Message}";
            return;
        }
        _integrationsCheckedUtc = DateTime.MinValue;
        Render();
    }

    private void OnCodexHookClick(object sender, RoutedEventArgs e)
    {
        _integrationError = null;
        try
        {
            if (_codexStatus == IntegrationStatus.Installed)
            {
                _engine.CodexHooks.Uninstall();
            }
            else
            {
                _engine.CodexHooks.Install();
                _engine.Settings.CodexHooksVerified = false;
                SettingsStore.Save(_engine.Settings);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Hooks de Codex", ex);
            _integrationError = $"Error: {ex.Message}";
        }
        _integrationsCheckedUtc = DateTime.MinValue;
        Render();
    }

    private void OnPaperclipClick(object sender, RoutedEventArgs e)
    {
        if (_engine.Paperclip is not { } paperclip) return;
        if (paperclip.Status == PaperclipStatus.WaitingApproval) paperclip.CancelConnect();
        else if (paperclip.Status == PaperclipStatus.NeedsLogin) paperclip.Connect();
        else paperclip.Disconnect();
    }

    private void OnCopyTunnel(object sender, RoutedEventArgs e) =>
        Copy(CopyTunnelButton, RemoteSetup.TunnelLine(_engine.Settings.RemotePort));

    private void OnCopyInstall(object sender, RoutedEventArgs e) =>
        Copy(CopyInstallButton, RemoteSetup.InstallCommand(_engine.Settings.RemotePort, _engine.Settings.RemoteToken));

    private void Copy(Button button, string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (Exception ex) // another app holds the clipboard
        {
            Log.Warn($"No se pudo copiar al portapapeles: {ex.Message}");
            return;
        }
        _copied = button;
        _copiedUntilUtc = DateTime.UtcNow.AddSeconds(2);
        Render();
    }

    private void OnUpdateClick(object sender, RoutedEventArgs e)
    {
        if (_app.Updater?.Status == UpdateStatus.Ready) _app.InstallUpdate();
        else _app.CheckForUpdates();
    }

    private void OnOpenLog(object sender, RoutedEventArgs e) => OpenFile(AppPaths.LogFile);

    private void OnOpenSettingsFile(object sender, RoutedEventArgs e)
    {
        SettingsStore.Save(_engine.Settings);
        OpenFile(AppPaths.SettingsFile);
    }

    private static void OpenFile(string path)
    {
        try
        {
            if (!File.Exists(path)) File.WriteAllText(path, string.Empty);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error($"No se pudo abrir {path}", ex);
        }
    }

    // ───────────── Helpers ─────────────

    private void FillCombos()
    {
        foreach (string language in LanguageOptions)
            LanguageCombo.Items.Add(new ComboBoxItem { Content = LanguageLabel(language), Tag = language });

        foreach (var combo in new[] { LidDoneAction, ThermalAction })
            foreach (var action in Enum.GetValues<SystemAction>())
                combo.Items.Add(new ComboBoxItem { Content = Engine.ActionName(action), Tag = action });

        foreach (int m in GraceOptions)
            GraceCombo.Items.Add(new ComboBoxItem { Content = GraceLabel(m), Tag = m });
        foreach (int pct in BatteryOptions)
            BatteryCombo.Items.Add(new ComboBoxItem { Content = Format.Percent(pct), Tag = pct });
    }

    /// <summary>The combo entries in the new language (their values stay; the selection box is refreshed too).</summary>
    private void RelabelCombos()
    {
        foreach (var combo in new[] { LanguageCombo, LidDoneAction, ThermalAction, GraceCombo, BatteryCombo })
        {
            foreach (ComboBoxItem item in combo.Items)
            {
                item.Content = item.Tag switch
                {
                    string language => LanguageLabel(language),
                    SystemAction action => Engine.ActionName(action),
                    int value when combo == BatteryCombo => Format.Percent(value),
                    int value => GraceLabel(value),
                    _ => item.Content,
                };
            }
            var selected = combo.SelectedItem;
            combo.SelectedItem = null;
            combo.SelectedItem = selected;
        }
    }

    /// <summary>Spanish and English in their own language; "auto" says which one Windows gives.</summary>
    private static string LanguageLabel(string language) => language switch
    {
        Loc.Spanish => "Español",
        Loc.English => "English",
        _ => Loc.T("Automático", "Automatic") + (Loc.SystemLanguage == Loc.Spanish ? " (Español)" : " (English)"),
    };

    private static string GraceLabel(int minutes) => minutes == 0 ? Loc.T("Sin margen", "No margin") : $"{minutes} min";

    /// <param name="label">Label for a value edited in settings.json that isn't one of the presets.</param>
    private static void Select<T>(ComboBox combo, T value, Func<T, string>? label = null)
    {
        if (combo.IsDropDownOpen) return;
        foreach (ComboBoxItem item in combo.Items)
        {
            if (item.Tag is T tag && EqualityComparer<T>.Default.Equals(tag, value))
            {
                if (!ReferenceEquals(combo.SelectedItem, item)) combo.SelectedItem = item;
                return;
            }
        }
        if (label is null) return;
        var extra = new ComboBoxItem { Content = label(value), Tag = value };
        combo.Items.Add(extra);
        combo.SelectedItem = extra;
    }

    private static T Selected<T>(ComboBox combo, T fallback) =>
        combo.SelectedItem is ComboBoxItem { Tag: T value } ? value : fallback;
}
