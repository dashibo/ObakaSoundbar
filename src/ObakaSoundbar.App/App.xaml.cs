using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ObakaSoundbar.App.Flyout;
using ObakaSoundbar.App.Options;
using ObakaSoundbar.App.Shell;
using ObakaSoundbar.App.Widget;
using ObakaSoundbar.Core.Mixer;
using ObakaSoundbar.Core.Updates;
using ObakaSoundbar.Ui;

namespace ObakaSoundbar.App;

public partial class App : Application, ISettingsHost
{
    const string InstanceName = @"Local\ObakaSoundbar";
    static readonly TimeSpan LiveRate = TimeSpan.FromMilliseconds(33);     // mixer open: smooth meters
    static readonly TimeSpan WidgetRate = TimeSpan.FromMilliseconds(80);   // something plays: widget equalizer
    static readonly TimeSpan IdleRate = TimeSpan.FromMilliseconds(250);    // silence

    const string CheckGlyph = "";

    Mutex? single;
    EventWaitHandle? openSignal;
    Shell.Settings settings = new();
    ThemeManager? theme;
    MixerService? mixer;
    TrayIcon? tray;
    FlyoutWindow? flyout;
    WidgetViewModel? widgetVm;
    MixerViewModel? mixerVm;
    TaskbarHost? host;
    HotkeyManager? hotkeys;
    OsdWindow? osd;
    SettingsWindow? settingsWindow;
    VolumeMemory volumes = new();
    MixerSnapshot? latest;
    string? coverKey;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // After a self-update the new EXE waits for the old one to exit (before taking the mutex).
        Updater.HandleStartupArgs(e.Args);

        // Second start: ask the running instance to open its mixer, then quit.
        single = new Mutex(true, InstanceName, out bool first);
        openSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Open");
        if (!first)
        {
            openSignal.Set();
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(openSignal, (_, _) => Dispatcher.BeginInvoke(() => OpenMixer()), null, -1, false);

        // A tray app must not vanish silently: log UI exceptions and keep running.
        DispatcherUnhandledException += (_, ex) =>
        {
            ex.Handled = true;
            AppLog.Write($"Fehler: {ex.Exception}");
        };
        AppLog.Write($"Start {Version} · Windows {Environment.OSVersion.Version}");
        if (Updater.IsSingleFile)
            _ = Task.Run(() =>
            {
                try { Autostart.MigrateRunKey(); }
                catch (Exception ex) { AppLog.Write($"Autostart nicht umgestellt: {ex.Message}"); }
            });

        settings = Shell.Settings.Load();
        // "--widget compact|standard|extended": try a size for this run without saving it.
        int sizeArg = Array.IndexOf(e.Args, "--widget");
        if (sizeArg >= 0 && sizeArg + 1 < e.Args.Length && Enum.TryParse<WidgetSize>(e.Args[sizeArg + 1], true, out var trySize))
            settings.WidgetSize = trySize;

        theme = new ThemeManager(Resources);
        theme.Changed += () => { coverKey = null; };   // recompute the cover accent for the new mode
        mixer = new MixerService { Audio = { SampleInterval = IdleRate } };
        mixer.Updated += s => latest = s;
        volumes = new VolumeMemory(settings.Volumes);
        mixerVm = new MixerViewModel(mixer, Dispatcher);

        flyout = new FlyoutWindow(mixerVm, theme);
        flyout.IsVisibleChanged += (_, _) => UpdateSampleRate();
        flyout.MenuRequested += anchor =>
        {
            var menu = BuildMenu();
            menu.PlacementTarget = anchor;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        };

        widgetVm = new WidgetViewModel(mixer, Dispatcher) { Size = settings.WidgetSize };
        widgetVm.PropertyChanged += (_, p) => { if (p.PropertyName == nameof(WidgetViewModel.AnyAudible)) UpdateSampleRate(); };
        host = new TaskbarHost(settings.WidgetMode, CreateWidget);
        if (settings.WidgetEnabled) host.Start();

        tray = new TrayIcon();
        tray.Clicked += () => flyout.Toggle();
        tray.MenuRequested += () => TrayIcon.ShowMenuAtCursor(BuildMenu());
        mixerVm.SummaryChanged += () => tray.Tooltip = $"Obaka Soundbar · {mixerVm.PlayingText}";

        osd = new OsdWindow();
        widgetVm.Feedback += (glyph, text) => osd.ShowMessage(glyph, text);   // the widget shows no volume itself
        hotkeys = new HotkeyManager();
        var taken = ApplyHotkeys();
        if (taken.Count > 0) AppLog.Write($"Tastenkürzel belegt: {string.Join(", ", taken)}");

        // Twice a second: remember volumes, follow the cover colour.
        var slow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        slow.Tick += (_, _) => SlowTick();
        slow.Start();

        // Update check: opt-in, at most every 20 h; a tray app may run for days, so look every 6 h.
        tray.NotificationClicked += OpenSettings;
        var updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        updateTimer.Tick += async (_, _) => await BackgroundUpdateCheckAsync();
        updateTimer.Start();

        await mixer.StartAsync();
        if (e.Args.Contains("--open")) OpenMixer();
        if (e.Args.Contains("--settings")) OpenSettings();
        await BackgroundUpdateCheckAsync();
    }

    async Task BackgroundUpdateCheckAsync()
    {
        if (!settings.CheckUpdates || Updater.Repo == null) return;
        if (settings.LastUpdateCheck is { } last && DateTime.Now - last < TimeSpan.FromHours(20)) return;
        await CheckForUpdateAsync();
        if (AvailableUpdate is { } r)
            tray?.Notify("Update verfügbar", $"Obaka Soundbar {r.Version.ToString(3)} ist da. Klicken, um es in den Einstellungen zu installieren.", false);
    }

    Window CreateWidget()
    {
        var widget = new WidgetWindow(widgetVm!, () => host?.Reposition());
        widget.Clicked += () => flyout?.Toggle(WidgetRightEdge());
        widget.MenuRequested += () => Dispatcher.BeginInvoke(ShowNativeMenu);   // after the mouse-up has been handled
        return widget;
    }

    /// <summary>Opens the mixer above the widget when it is shown, else in the screen corner.</summary>
    void OpenMixer() => flyout?.ShowFlyout(WidgetRightEdge());

    double? WidgetRightEdge() =>
        host is { IsRunning: true, WidgetRect.Right: > 0 } ? host.WidgetRect.Right / host.Scale : null;

    void UpdateSampleRate()
    {
        if (mixer == null) return;
        mixer.Audio.SampleInterval =
            flyout?.IsVisible == true ? LiveRate
            : host?.IsRunning == true && widgetVm?.AnyAudible == true ? WidgetRate
            : IdleRate;
    }

    void SlowTick()
    {
        if (latest is not { } s || mixer == null) return;

        if (settings.RememberVolumes)
        {
            foreach (var (key, value) in volumes.Observe(s.Apps.Select(a => a.Audio).ToList(), DateTime.Now))
            {
                mixer.Audio.SetVolume(key, value.Volume);
                mixer.Audio.SetMute(key, value.Muted);
                AppLog.Write($"Lautstärke wiederhergestellt: {key} → {value.Volume:P0}{(value.Muted ? " stumm" : "")}");
            }
            if (volumes.IsDirty)
            {
                settings.Volumes = new Dictionary<string, RememberedVolume>(volumes.Saved);
                settings.Save();
                volumes.MarkSaved();
            }
        }

        // Accent from the cover of what is playing (only decoded when the cover changes).
        var playing = settings.AccentFromCover
            ? s.Apps.FirstOrDefault(a => a.Media is { IsPlaying: true, Thumbnail: not null })?.Media
            : null;
        var newCover = playing?.ThumbnailKey ?? "";
        if (newCover != coverKey)
        {
            coverKey = newCover;
            theme!.SetAccentOverride(CoverAccent.From(playing?.Thumbnail, theme.IsLight));
        }
    }

    // ---- Hotkey actions ---------------------------------------------------------------------

    void ToggleMic()
    {
        if (latest?.Mic is not { } mic) { osd?.ShowMessage("", "Kein Mikrofon gefunden"); return; }
        mixer!.Audio.SetMicMute(!mic.Muted);
        osd?.ShowMessage(mic.Muted ? "" : "", mic.Muted ? "Mikrofon an" : "Mikrofon stumm");
    }

    void MuteAll()
    {
        bool muted = latest?.Master?.Muted ?? false;
        mixer!.Audio.SetMasterMute(!muted);
        osd?.ShowMessage(muted ? "" : "", muted ? "Ton an" : "Alles stumm");
    }

    void NextDevice()
    {
        var devices = latest?.Devices ?? [];
        if (devices.Count < 2) { osd?.ShowMessage("", "Nur ein Ausgabegerät vorhanden"); return; }
        int current = devices.ToList().FindIndex(d => d.IsDefault);
        var next = devices[(current + 1) % devices.Count];
        mixer!.Audio.SetDefaultDevice(next.Id);
        osd?.ShowMessage("", $"Ausgabe: {MixerViewModel.ShortDeviceName(next.Name)}");
    }

    // ---- Menu ------------------------------------------------------------------------------

    /// <summary>One entry of the app menu; no action means a separator.</summary>
    readonly record struct MenuEntry(string Glyph, string Header, Action? Action, bool Checked = false);

    List<MenuEntry> MenuEntries()
    {
        var list = new List<MenuEntry>();
        void Add(string glyph, string header, Action action, bool isChecked = false) => list.Add(new(glyph, header, action, isChecked));
        void Separator() => list.Add(new("", "", null));

        Add("\uE767", "Mixer öffnen", OpenMixer);
        if (latest?.Mic is { } mic)
            Add(mic.Muted ? "\uE720" : "\uEC54", mic.Muted ? "Mikrofon einschalten" : "Mikrofon stummschalten", ToggleMic);

        // Output devices: the Windows default has a check mark.
        var devices = latest?.Devices ?? [];
        if (devices.Count > 1)
        {
            Separator();
            foreach (var d in devices)
            {
                var id = d.Id;
                Add("", MixerViewModel.ShortDeviceName(d.Name), () => mixer!.Audio.SetDefaultDevice(id), d.IsDefault);
            }
        }

        Separator();
        Add("", "Widget: Kompakt", () => SetWidget(true, WidgetSize.Compact), settings.WidgetEnabled && settings.WidgetSize == WidgetSize.Compact);
        Add("", "Widget: Standard", () => SetWidget(true, WidgetSize.Standard), settings.WidgetEnabled && settings.WidgetSize == WidgetSize.Standard);
        Add("", "Widget: Erweitert", () => SetWidget(true, WidgetSize.Extended), settings.WidgetEnabled && settings.WidgetSize == WidgetSize.Extended);
        Add("", "Widget ausblenden", () => SetWidget(false, settings.WidgetSize), !settings.WidgetEnabled);
        Separator();
        Add("\uE713", "Einstellungen …", OpenSettings);
        Add("\uE9E9", "Lautstärkemixer von Windows", () => OpenUri("ms-settings:apps-volume"));
        Separator();
        Add("\uE711", "Beenden", Quit);
        return list;
    }

    /// <summary>Fluent-styled WPF menu for the tray icon and the mixer.</summary>
    ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        foreach (var e in MenuEntries())
        {
            if (e.Action is not { } action) { menu.Items.Add(new Separator()); continue; }
            var item = new MenuItem
            {
                Header = e.Header,
                Icon = new TextBlock { Text = e.Checked ? CheckGlyph : e.Glyph, FontFamily = (System.Windows.Media.FontFamily)FindResource("IconFont"), FontSize = 14 },
            };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        return menu;
    }

    /// <summary>Plain Windows menu for the taskbar widget (see <see cref="NativeMenu"/>).</summary>
    void ShowNativeMenu()
    {
        var menu = new NativeMenu();
        foreach (var e in MenuEntries())
            if (e.Action is { } action) menu.Add(e.Header, action, e.Checked);
            else menu.Separator();
        menu.ShowAtCursor();
    }

    void SetWidget(bool enabled, WidgetSize size)
    {
        settings.WidgetEnabled = enabled;
        settings.WidgetSize = size;
        settings.Save();
        ApplyWidget();
    }

    void OpenSettings()
    {
        if (settingsWindow == null)
        {
            settingsWindow = new SettingsWindow(new SettingsViewModel(this), theme!);
            settingsWindow.Closed += (_, _) => settingsWindow = null;
            settingsWindow.Show();
        }
        settingsWindow.Activate();
    }

    static void OpenUri(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (Exception) { /* settings page not available */ }
    }

    void Quit()
    {
        AppLog.Write("Beendet");
        settingsWindow?.Close();
        hotkeys?.Dispose();
        host?.Stop();
        tray?.Dispose();
        flyout?.Close();
        osd?.Close();
        mixer?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        tray?.Dispose();
        single?.Dispose();
        openSignal?.Dispose();
        base.OnExit(e);
    }

    // ---- ISettingsHost ---------------------------------------------------------------------

    Shell.Settings ISettingsHost.Settings => settings;

    public string Version => typeof(App).Assembly.GetName().Version?.ToString(3) ?? "";

    void ISettingsHost.Save() => settings.Save();

    public void ApplyWidget()
    {
        if (host == null || widgetVm == null) return;
        widgetVm.Size = settings.WidgetSize;
        host.SetMode(settings.WidgetMode);
        if (settings.WidgetEnabled) host.Start(); else host.Stop();
        host.Reposition(force: true);
        UpdateSampleRate();
    }

    public void ApplyAccent() => coverKey = null;   // next tick recomputes (or clears) the cover accent

    public bool SetAutostart(bool enabled)
    {
        try
        {
            Autostart.Set(enabled);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write($"Autostart nicht geändert: {ex.Message}");
            return false;
        }
    }

    public IReadOnlySet<HotkeyAction> ApplyHotkeys()
    {
        var taken = new HashSet<HotkeyAction>();
        if (hotkeys == null) return taken;
        void Register(HotkeyAction action, string text, Action run)
        {
            if (!hotkeys.Register((int)action + 1, Hotkey.Parse(text), run)) taken.Add(action);
        }
        Register(HotkeyAction.Mixer, settings.HotkeyMixer, () => flyout?.Toggle(WidgetRightEdge()));
        Register(HotkeyAction.Mic, settings.HotkeyMic, ToggleMic);
        Register(HotkeyAction.NextDevice, settings.HotkeyNextDevice, NextDevice);
        Register(HotkeyAction.MuteAll, settings.HotkeyMuteAll, MuteAll);
        return taken;
    }

    public void SuspendHotkeys()
    {
        foreach (var action in Enum.GetValues<HotkeyAction>()) hotkeys?.Register((int)action + 1, Hotkey.None, () => { });
    }

    public IReadOnlyDictionary<string, RememberedVolume> SavedVolumes => volumes.Saved;

    public void ForgetVolume(string exe)
    {
        volumes.Forget(exe);
        settings.Volumes = new Dictionary<string, RememberedVolume>(volumes.Saved);
        settings.Save();
        volumes.MarkSaved();
    }

    public void ForgetAllVolumes()
    {
        volumes.Clear();
        settings.Volumes = [];
        settings.Save();
        volumes.MarkSaved();
    }

    public void OpenLogFolder() => OpenUri(AppContext.BaseDirectory);

    // ---- Updates ---------------------------------------------------------------------------

    public ReleaseInfo? AvailableUpdate { get; private set; }

    public async Task<string> CheckForUpdateAsync()
    {
        try
        {
            var latest = await Updater.LatestAsync();
            settings.LastUpdateCheck = DateTime.Now;
            settings.Save();
            AvailableUpdate = latest != null && Releases.IsNewer(latest.Version, Updater.Current) ? latest : null;
            AppLog.Write($"Update-Prüfung: {latest?.Tag ?? "kein Release"} (installiert {Updater.Current.ToString(3)})");
            return latest == null ? "Es wurde noch keine Version veröffentlicht."
                 : AvailableUpdate != null ? $"Version {latest.Version.ToString(3)} ist verfügbar."
                 : $"Du hast die neueste Version ({Updater.Current.ToString(3)}).";
        }
        catch (Exception ex)
        {
            AppLog.Write($"Update-Prüfung fehlgeschlagen: {ex.Message}");
            return $"Prüfung fehlgeschlagen: {ex.Message}";
        }
    }

    public async Task<string?> InstallUpdateAsync(IProgress<int> progress)
    {
        if (AvailableUpdate is not { } release) return "Kein Update verfügbar.";
        if (!Updater.IsSingleFile) return "Updates funktionieren nur mit der fertigen EXE, nicht im Entwicklungs-Build.";
        var answer = MessageBox.Show(
            $"Obaka Soundbar {release.Version.ToString(3)} herunterladen und installieren?\n\nDie App startet danach neu.",
            "Update installieren", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return "Abgebrochen.";
        try
        {
            var exe = await Updater.DownloadAndReplaceAsync(release, progress);
            AppLog.Write($"Update auf {release.Tag} installiert, starte neu");
            Process.Start(new ProcessStartInfo(exe, $"--wait-pid {Environment.ProcessId}") { UseShellExecute = false });
            Quit();
            return null;
        }
        catch (Exception ex)
        {
            AppLog.Write($"Update fehlgeschlagen: {ex.Message}");
            return $"Update fehlgeschlagen: {ex.Message}";
        }
    }

    public void OpenReleasePage()
    {
        if (Releases.IsGitHubUrl(AvailableUpdate?.PageUrl)) OpenUri(AvailableUpdate!.PageUrl);
    }
}
