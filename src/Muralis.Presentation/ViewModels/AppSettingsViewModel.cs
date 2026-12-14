using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Muralis.Models;
using Muralis.Resources;
using Muralis.Services;

namespace Muralis.ViewModels;

/// <summary>
/// Paramètres de base de l'application (page « Paramètres »).
/// Application immédiate : le thème et la langue sont appliqués + sauvés dans config.json
/// au changement (thème et langue passent par les callbacks fournis par l'app, la langue
/// reconstruisant l'UI), le démarrage automatique est écrit directement dans la plateforme
/// via <see cref="IAutostart"/> (jamais dans config.json, cf. AGENTS.md).
/// </summary>
public partial class AppSettingsViewModel : ObservableObject, IDisposable
{
    /// <summary>Choix de thème présentable dans un ComboBox.</summary>
    public sealed record ThemeOption(ThemePreference Value, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>Choix de langue (<c>null</c> = suivre Windows). Les noms de langues
    /// s'affichent chacun dans leur propre langue, convention d'usage.</summary>
    public sealed record LanguageOption(string? Code, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly ConfigService _configService;
    private readonly ISecretProtector _secrets;
    private readonly IAutostart _autostart;
    private readonly IFileDialogs _dialogs;
    private readonly Action<ThemePreference> _applyTheme;
    private readonly Action<string?> _applyLanguage;
    private readonly RecurringTimer _apiKeySaveTimer;
    private readonly bool _initialized;

    /// <param name="time">Horloge du délai de sauvegarde de la clé API ; ses ticks sont
    /// postés sur le contexte de synchronisation du constructeur (l'UI thread dans l'app).</param>
    public AppSettingsViewModel(
        ConfigService configService,
        ISecretProtector secrets,
        IAutostart autostart,
        IFileDialogs dialogs,
        Action<ThemePreference> applyTheme,
        Action<string?> applyLanguage,
        TimeProvider time)
    {
        _configService = configService;
        _secrets = secrets;
        _autostart = autostart;
        _dialogs = dialogs;
        _applyTheme = applyTheme;
        _applyLanguage = applyLanguage;
        _apiKeySaveTimer = new RecurringTimer(time, SynchronizationContext.Current, ApiKeySaveDelay, SaveWallhavenApiKey);

        var config = configService.Load();
        selectedTheme = ThemeOptions.FirstOrDefault(o => o.Value == config.Theme) ?? ThemeOptions[0];
        selectedLanguage = LanguageOptions.FirstOrDefault(o => o.Code == config.Language) ?? LanguageOptions[0];
        startWithWindows = ReadStartupState();
        pauseDuringFullscreen = config.PauseDuringFullscreen;
        wallhavenApiKey = LoadApiKey(config, WallhavenPresetId);
        saveDirectory = ResolveSaveDirectory(config);
        _initialized = true;
    }

    private const string WallhavenPresetId = "wallhaven";

    public IReadOnlyList<ThemeOption> ThemeOptions { get; } =
    [
        new(ThemePreference.System, PlatformText.Option_System),
        new(ThemePreference.Dark, Strings.Theme_Dark),
        new(ThemePreference.Light, Strings.Theme_Light),
    ];

    public IReadOnlyList<LanguageOption> LanguageOptions { get; } =
    [
        new(null, PlatformText.Option_System),
        new("fr", "Français"),
        new("en", "English"),
    ];

    [ObservableProperty]
    private ThemeOption selectedTheme;

    [ObservableProperty]
    private LanguageOption selectedLanguage;

    [ObservableProperty]
    private bool startWithWindows;

    /// <summary>Report des changements de fond pendant un jeu plein écran (#41) : lu à
    /// chaque pose, donc effectif sans relancer les diaporamas.</summary>
    [ObservableProperty]
    private bool pauseDuringFullscreen;

    partial void OnPauseDuringFullscreenChanged(bool value)
    {
        if (!_initialized)
            return;

        var config = _configService.Load();
        config.PauseDuringFullscreen = value;
        _configService.Save(config);
    }

    /// <summary>Clé API Wallhaven (partagée par toutes les instances Wallhaven).
    /// Persistée chiffrée (<see cref="ISecretProtector"/>) dans <see cref="AppConfig.ApiKeys"/>, sauvée peu après la
    /// fin de la saisie ; utilisée à la prochaine requête (aucun redémarrage nécessaire).</summary>
    [ObservableProperty]
    private string wallhavenApiKey;

    /// <summary>Délai de calme avant sauvegarde de la clé : une seule écriture de config
    /// par saisie (au lieu d'une par frappe), et aucune requête partie avec une clé
    /// partielle (issue #43).</summary>
    private static readonly TimeSpan ApiKeySaveDelay = TimeSpan.FromMilliseconds(600);

    partial void OnWallhavenApiKeyChanged(string value)
    {
        if (!_initialized)
            return;

        // Start relance le délai complet : seule la dernière frappe compte.
        _apiKeySaveTimer.Start();
    }

    /// <summary>Clé en cours de saisie lors d'une reconstruction de l'UI (bascule de
    /// langue) : sauvegardée tout de suite plutôt que perdue avec le timer.</summary>
    public void Dispose()
    {
        if (_apiKeySaveTimer.IsEnabled)
            SaveWallhavenApiKey();
        _apiKeySaveTimer.Dispose();
    }

    private void SaveWallhavenApiKey()
    {
        _apiKeySaveTimer.Stop();

        var config = _configService.Load();
        if (string.IsNullOrWhiteSpace(WallhavenApiKey))
            config.ApiKeys.Remove(WallhavenPresetId);
        else
            config.ApiKeys[WallhavenPresetId] = _secrets.Protect(WallhavenApiKey.Trim());
        _configService.Save(config);
    }

    /// <summary>Dossier où « Enregistrer le fond actuel » copie les images (affiché dans la
    /// card ; défaut Images\Muralis).</summary>
    [ObservableProperty]
    private string saveDirectory;

    [RelayCommand]
    private async Task BrowseSaveDirectory()
    {
        if (await _dialogs.PickFolderAsync(Strings.Settings_SaveDirTitle) is not { } folder)
            return;

        var config = _configService.Load();
        config.SaveDirectory = folder;
        _configService.Save(config);
        SaveDirectory = folder;
    }

    [RelayCommand]
    private void OpenSaveDirectory()
    {
        try
        {
            Directory.CreateDirectory(SaveDirectory);
            Process.Start(new ProcessStartInfo(SaveDirectory) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // Dossier inaccessible (lecteur débranché…) : ne pas faire planter la page.
        }
    }

    private static string ResolveSaveDirectory(AppConfig config) =>
        config.SaveDirectory is { Length: > 0 } dir ? dir : ImageSaveService.DefaultDirectory;

    private string LoadApiKey(AppConfig config, string presetId) =>
        config.ApiKeys.TryGetValue(presetId, out string? blob)
            ? _secrets.Unprotect(blob) ?? string.Empty
            : string.Empty;

    /// <summary>Relit l'état réel de la plateforme (appelé quand la page redevient visible).</summary>
    public void Refresh() => StartWithWindows = ReadStartupState();

    partial void OnSelectedThemeChanged(ThemeOption value)
    {
        if (!_initialized)
            return;

        _applyTheme(value.Value);
        var config = _configService.Load();
        config.Theme = value.Value;
        _configService.Save(config);
    }

    partial void OnSelectedLanguageChanged(LanguageOption value)
    {
        if (!_initialized)
            return;

        // Persistance + bascule à chaud (App reconstruit fenêtre, tray et ViewModels —
        // ce ViewModel compris : ne rien faire d'autre après cet appel).
        _applyLanguage(value.Code);
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (!_initialized)
            return;

        try
        {
            _autostart.SetEnabled(value);
        }
        catch (Exception)
        {
            // Plateforme inaccessible : l'état réel sera relu au prochain affichage de la page.
        }
    }

    private bool ReadStartupState()
    {
        try
        {
            return _autostart.IsEnabled();
        }
        catch (Exception)
        {
            return false;
        }
    }
}
