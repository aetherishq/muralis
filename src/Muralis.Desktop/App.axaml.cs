using System.Globalization;
using System.Net.Http;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Muralis.Desktop.Services;
using Muralis.Desktop.Views;
using Muralis.Linux;
using Muralis.Models;
using Muralis.Resources;
using Muralis.Services;
using Muralis.Services.Sources;
using Muralis.ViewModels;

namespace Muralis.Desktop;

/// <summary>
/// App Avalonia, tray-first comme l'app WPF : aucune fenêtre au démarrage, le process ne se
/// termine que sur « Quitter » (ShutdownMode=OnExplicitShutdown, voir <see cref="Program"/>)
/// ou à la fin de la session.
/// Même graphe de services que l'app WPF, avec les implémentations Linux.
/// </summary>
public partial class App : Application
{
    private IClassicDesktopStyleApplicationLifetime? _lifetime;
    private TrayIcon? _tray;
    private NativeMenuItem? _saveItem;
    private ConfigService? _configService;
    private IDesktopBackend? _desktop;
    private WallpaperService? _wallpaperService;
    private SlideshowService? _slideshowService;
    private ImageSaveService? _imageSaveService;
    private SecretServiceProtector? _secrets;
    private SettingsViewModel? _settingsViewModel;
    private SettingsWindow? _settingsWindow;
    private readonly AvaloniaThumbnailLoader _thumbnails = new();

    /// <summary>Vrai pendant « Quitter » ou la reconstruction de l'UI (langue) : la fenêtre
    /// de paramètres se ferme alors pour de bon au lieu de se masquer.</summary>
    private bool _closingForReal;
    private DisplayChangeWatcher? _displayWatcher;
    private DispatcherTimer? _displayDebounce;

    /// <summary>Disposition d'écrans sur laquelle tournent les fonds.</summary>
    private IReadOnlyList<MonitorInfo> _monitors = [];

    /// <summary>Un dock émet une rafale de changements : on attend le calme avant de ré-énumérer.</summary>
    private static readonly TimeSpan DisplayDebounceDelay = TimeSpan.FromSeconds(2);

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            _lifetime = lifetime;
            lifetime.ShutdownRequested += OnShutdownRequested;
            Start(lifetime.Args ?? []);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void Start(string[] args)
    {
        // Injection manuelle des services (pas de conteneur DI, cf. AGENTS.md).
        var configService = new ConfigService();
        _configService = configService;

        // Journal + filets globaux en premier : tout ce qui suit peut lever.
        Log.Initialize(Path.Combine(configService.DataDirectory, "logs"));
        Log.Info($"Muralis {typeof(App).Assembly.GetName().Version} (Avalonia) starting (args: {string.Join(' ', args)})");
        RegisterGlobalExceptionHandlers();

        var config = configService.Load();
        ApplyCulture(config.Language);
        ApplyTheme(config.Theme);

        _desktop = DesktopEnvironment.CreateBackend();
        if (_desktop is null)
        {
            Log.Error($"Unsupported desktop (XDG_CURRENT_DESKTOP={Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")})");
            DesktopNotifications.Show("Muralis", Strings.Status_UnsupportedDesktop);
            _lifetime?.Shutdown(1);
            return;
        }

        var secrets = new SecretServiceProtector();
        _secrets = secrets;
        _wallpaperService = new WallpaperService(new SkiaImageComposer(configService), _desktop);

        // Client HTTP partagé des sources web : User-Agent explicite, connexions renouvelées
        // toutes les 15 min (suivi des changements DNS d'une app qui tourne des semaines).
        var http = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(15) })
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
        var version = typeof(App).Assembly.GetName().Version;
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Muralis/{version?.ToString(3) ?? "1.0"} (+https://github.com/aetherishq/muralis)");
        var fetcher = new WebWallpaperFetcher(http, configService, secrets);

        // Pas de pause en plein écran sous Linux (écart assumé, AGENTS.md) : pas de shouldDefer.
        // Ticks des diaporamas postés sur l'UI thread.
        _slideshowService = new SlideshowService(_wallpaperService, fetcher, shouldDefer: null,
            TimeProvider.System, SynchronizationContext.Current);
        _imageSaveService = new ImageSaveService(configService, _slideshowService, fetcher);
        var cacheMaintenance = new CacheMaintenanceService(configService, _wallpaperService);

        // Migrations de config (une fois, avant toute lecture par les services).
        if (ConfigMigrations.Apply(config, secrets))
            configService.Save(config);

        var startupMonitors = _desktop.GetMonitors();
        cacheMaintenance.CleanupAtStartup(configService.Load(), startupMonitors);
        _slideshowService.WallpaperApplied += () =>
        {
            cacheMaintenance.PruneComposedIfDue(_desktop.GetMonitors);
            RebuildSaveMenu();
        };

        BuildViewModels();
        _tray = CreateTrayIcon();

        // Reprend les diaporamas persistés ; un écran repris par identifiant matériel (vu
        // par un autre port) reçoit sa config ici.
        _monitors = startupMonitors;
        var runtimeConfig = configService.Load();
        var matched = ScreenMatcher.CompleteForRuntime(runtimeConfig, startupMonitors, _ => null).ToHashSet();
        if (matched.Count > 0)
            _ = _wallpaperService.ApplyAsync(runtimeConfig, startupMonitors.Where(m => matched.Contains(m.DeviceId)).ToList());
        _slideshowService.Restart(runtimeConfig, startupMonitors);

        _displayWatcher = new DisplayChangeWatcher(TimeProvider.System, SynchronizationContext.Current);
        _displayWatcher.MaybeChanged += ScheduleDisplayCheck;
        _displayWatcher.Start();

        // Sans --minimized (lancement depuis le menu) : ouvrir directement les paramètres.
        if (!args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase)))
            ShowSettings();
    }

    /// <summary>(Re)construit le graphe de ViewModels — leurs libellés capturent la culture courante.</summary>
    private void BuildViewModels()
    {
        // L'ancien graphe (bascule de langue) se désabonne des services, qui survivent.
        _settingsViewModel?.Dispose();
        var dialogs = new AvaloniaFileDialogs(() => _settingsWindow);
        var appSettings = new AppSettingsViewModel(_configService!, _secrets!, new XdgAutostart(), dialogs,
            ApplyTheme, ApplyLanguage, TimeProvider.System);
        var sources = new SourcesViewModel(_configService!);
        // Pas de span sur KDE (aucun équivalent natif) : l'option est masquée.
        _settingsViewModel = new SettingsViewModel(_configService!, _desktop!, _wallpaperService!, _slideshowService!,
            _imageSaveService!, appSettings, sources, dialogs, _thumbnails,
            file => _ = FileManager.ShowItemAsync(file), supportsSpan: false);
    }

    private void ShowSettings()
    {
        _settingsWindow ??= new SettingsWindow(_settingsViewModel!, () => _closingForReal);
        _settingsWindow.Show();
        if (_settingsWindow.WindowState == WindowState.Minimized)
            _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

    /// <summary>
    /// Bascule de langue à chaud : persiste le choix, applique la culture puis reconstruit
    /// fenêtre, tray et ViewModels (les services, diaporamas compris, ne sont pas touchés).
    /// Différée : on est appelé depuis un ComboBox de la fenêtre qui va être fermée.
    /// </summary>
    private void ApplyLanguage(string? code)
    {
        var config = _configService!.Load();
        config.Language = code;
        _configService.Save(config);
        ApplyCulture(code);

        Dispatcher.UIThread.Post(() =>
        {
            if (_settingsWindow is not null)
            {
                _closingForReal = true;
                _settingsWindow.Close();
                _closingForReal = false;
                _settingsWindow = null;
            }

            DisposeTray();
            BuildViewModels();
            _tray = CreateTrayIcon();
            ShowSettings();
        });
    }

    private static void RegisterGlobalExceptionHandlers()
    {
        // Sur l'UI thread, l'exception est marquée gérée : une app tray qui meurt sans bruit
        // (le fond cesse simplement de changer) est pire qu'une action ratée.
        Dispatcher.UIThread.UnhandledException += (_, args) =>
        {
            Log.Error("Unhandled exception on the UI thread", args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error($"Unhandled exception (terminating: {args.IsTerminating})", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Unobserved task exception", args.Exception);
            args.SetObserved();
        };
    }

    /// <summary>Langue de l'UI (<c>null</c> : celle de la session, via <c>LANG</c>).</summary>
    private static readonly CultureInfo SystemUiCulture = CultureInfo.CurrentUICulture;

    private static void ApplyCulture(string? code)
    {
        var culture = code is null ? SystemUiCulture : CultureInfo.GetCultureInfo(code);
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
    }

    private void ApplyTheme(ThemePreference theme) => RequestedThemeVariant = theme switch
    {
        ThemePreference.Dark => ThemeVariant.Dark,
        ThemePreference.Light => ThemeVariant.Light,
        _ => ThemeVariant.Default,
    };

    private TrayIcon CreateTrayIcon()
    {
        var settingsItem = new NativeMenuItem(Strings.Tray_Settings);
        settingsItem.Click += (_, _) => ShowSettings();

        var nextItem = new NativeMenuItem(Strings.Tray_NextImage);
        nextItem.Click += (_, _) => _slideshowService?.AdvanceAll();

        // Sous-menu reconstruit à chaque pose et à l'ouverture du menu : les cibles web (et
        // leurs images) changent au fil des diaporamas. Grisé quand rien n'est enregistrable.
        _saveItem = new NativeMenuItem(Strings.Tray_SaveCurrent) { Menu = new NativeMenu() };

        var quitItem = new NativeMenuItem(Strings.Tray_Quit);
        quitItem.Click += (_, _) => ExitApp();

        var menu = new NativeMenu();
        menu.Add(settingsItem);
        menu.Add(nextItem);
        menu.Add(_saveItem);
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(quitItem);
        menu.NeedsUpdate += (_, _) => RebuildSaveMenu();

        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://muralis/Assets/muralis.ico"))),
            ToolTipText = "Muralis",
            Menu = menu,
            IsVisible = true,
        };
        tray.Clicked += (_, _) => ShowSettings();
        TrayIcon.SetIcons(this, [tray]);
        RebuildSaveMenu();
        return tray;
    }

    private void RebuildSaveMenu()
    {
        if (_saveItem?.Menu is not { } submenu || _slideshowService is null || _imageSaveService is null)
            return;

        var entries = SaveCurrentMenu.Entries(_slideshowService.CurrentWebImages(), _monitors);
        submenu.Items.Clear();
        foreach (var entry in entries)
        {
            var item = new NativeMenuItem(entry.Label);
            item.Click += (_, _) =>
            {
                var result = SaveCurrentMenu.Save(_imageSaveService, entry.DeviceId);
                DesktopNotifications.Show("Muralis", result.Message,
                    result.SavedFile is { } file ? () => _ = FileManager.ShowItemAsync(file) : null);
            };
            submenu.Add(item);
        }
        _saveItem.IsEnabled = entries.Count > 0;
    }

    /// <summary>Arrêt volontaire : arrête les diaporamas, retire le tray puis ferme l'app.</summary>
    private void ExitApp()
    {
        Log.Info("Exiting (tray menu)");
        StopServices();
        _settingsWindow?.Close();
        _settingsViewModel?.Dispose();
        _lifetime?.Shutdown();
    }

    /// <summary>
    /// Fin de session (logout, arrêt) relayée par le gestionnaire de session. Avalonia ferme
    /// ensuite lui-même les fenêtres puis quitte : il suffit d'arrêter ce qui tourne. Seule source
    /// de cet évènement : « Quitter » passe par <c>Shutdown()</c>, qui ne le lève pas.
    /// </summary>
    private void OnShutdownRequested(object? sender, ShutdownRequestedEventArgs e)
    {
        Log.Info("Exiting (session end)");
        StopServices();
    }

    private void StopServices()
    {
        _displayWatcher?.Dispose();
        _slideshowService?.Stop();
        DisposeTray();
        _closingForReal = true;
    }

    private void DisposeTray()
    {
        if (_tray is null)
            return;
        _tray.IsVisible = false;
        _tray.Dispose();
        _tray = null;
    }

    /// <summary>(Re)lance le debounce : on n'agit qu'une fois la rafale de changements passée.</summary>
    private void ScheduleDisplayCheck()
    {
        if (_displayDebounce is null)
        {
            _displayDebounce = new DispatcherTimer { Interval = DisplayDebounceDelay };
            _displayDebounce.Tick += (_, _) =>
            {
                _displayDebounce.Stop();
                _ = OnDisplayLayoutMaybeChangedAsync();
            };
        }
        _displayDebounce.Stop();
        _displayDebounce.Start();
    }

    /// <summary>
    /// Ré-énumère les écrans (hors UI thread : <c>kscreen-doctor</c>) ; si la disposition a
    /// changé, re-pose les fonds (composés à la nouvelle résolution) et relance les diaporamas.
    /// Un écran inconnu garde le fond que Plasma lui donne.
    /// </summary>
    private async Task OnDisplayLayoutMaybeChangedAsync()
    {
        try
        {
            var monitors = await Task.Run(_desktop!.GetMonitors);
            if (monitors.Count == 0)
            {
                Log.Warn("Display change: no active monitor reported, ignored");
                return;
            }
            if (ScreenMatcher.SameLayout(monitors, _monitors))
                return;

            Log.Info($"Display layout changed: {_monitors.Count} -> {monitors.Count} monitor(s)");
            _monitors = monitors;

            var config = _configService!.Load();
            ScreenMatcher.CompleteForRuntime(config, monitors, _ => null);
            var report = await _wallpaperService!.ApplyAsync(config, monitors);
            _slideshowService!.Restart(config, monitors);
            if (report.Failed > 0)
                Log.Warn($"Display change: {report.Failed} wallpaper(s) could not be applied");
            RebuildSaveMenu();

            // Le sélecteur d'écrans et « Appliquer » doivent viser la nouvelle disposition.
            _settingsViewModel?.Load();
        }
        catch (Exception ex)
        {
            Log.Error("Display change handling failed", ex);
        }
    }
}
