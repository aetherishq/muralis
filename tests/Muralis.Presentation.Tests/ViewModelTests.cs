using Microsoft.Extensions.Time.Testing;
using Muralis.Models;
using Muralis.Services;
using Muralis.Services.Sources;
using Muralis.ViewModels;

namespace Muralis.Presentation.Tests;

/// <summary>Logique des ViewModels partagés, plateforme simulée.</summary>
public sealed class ViewModelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "muralis-tests-" + Guid.NewGuid().ToString("N"));

    public ViewModelTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private ConfigService Config() => new(Path.Combine(_dir, "data"));

    private ScreenSettingsViewModel NewEditor(FakeFileDialogs? dialogs = null)
    {
        var sources = new SourcesViewModel(Config());
        return new ScreenSettingsViewModel(new ScreenConfig(), sources.EditorRandomOptions, sources.EditorDailyOptions,
            dialogs ?? new FakeFileDialogs(), new FakeThumbnailLoader());
    }

    private string Folder(string name, int images)
    {
        string folder = Path.Combine(_dir, name);
        Directory.CreateDirectory(folder);
        for (int i = 0; i < images; i++)
            File.WriteAllBytes(Path.Combine(folder, $"{i}.png"), []);
        return folder;
    }

    // ---- Textes de l'UI ----

    [Fact]
    public void FetchFailureText_IsLocalizedFromTheCause()
    {
        Assert.Contains("401", FetchFailureText.Describe(new FetchFailure(FetchFailureKind.Http, 401)));
        Assert.NotEqual(FetchFailureText.Describe(FetchFailure.Other), FetchFailureText.Describe(FetchFailure.InvalidImage));
    }

    // ---- « Appliquer » une fois dédocké (#42) ----

    [Fact]
    public void Apply_KeepsDisconnectedScreens_ButReplacesAdoptedOnes()
    {
        var merged = SettingsViewModel.MergeScreens(
            edited: [new ScreenConfig { DeviceId = "laptop" }, new ScreenConfig { DeviceId = "new-port" }],
            persisted: [new ScreenConfig { DeviceId = "docked" }, new ScreenConfig { DeviceId = "old-port" }, new ScreenConfig { DeviceId = "laptop" }],
            connected: new HashSet<string> { "laptop", "new-port" },
            adopted: new HashSet<string> { "old-port" });

        Assert.Equal(["laptop", "new-port", "docked"], merged.Select(s => s.DeviceId));
    }

    // ---- Miniatures (#49), via IThumbnailLoader ----

    [Fact]
    public async Task FolderPreview_KeepsOnlyTheLastSelectedFolder()
    {
        string first = Folder("first", images: 3);
        string second = Folder("second", images: 1);
        var vm = NewEditor();

        vm.FolderPath = first;
        var firstLoading = vm.PreviewLoading;
        vm.FolderPath = second;
        await Task.WhenAll(firstLoading, vm.PreviewLoading);

        Assert.Equal([Path.Combine(second, "0.png")], vm.PreviewThumbnails);
    }

    [Fact]
    public async Task CurrentWallpaper_MissingFile_ShowsNothing()
    {
        var vm = NewEditor();

        await vm.SetCurrentWallpaper(Path.Combine(_dir, "absent.png"));

        Assert.Null(vm.CurrentWallpaper);
    }

    // ---- Dialogues de fichier ----

    [Fact]
    public async Task Browse_SetsTheChosenImage_AndKeepsItOnCancel()
    {
        var dialogs = new FakeFileDialogs { NextFile = "/images/a.png" };
        var vm = NewEditor(dialogs);

        await vm.BrowseCommand.ExecuteAsync(null);
        Assert.Equal("/images/a.png", vm.ImagePath);

        dialogs.NextFile = null;
        await vm.BrowseCommand.ExecuteAsync(null);
        Assert.Equal("/images/a.png", vm.ImagePath);
        Assert.All(dialogs.Titles, t => Assert.Contains(vm.DisplayLabel, t));
    }

    [Fact]
    public async Task BrowseFolder_SetsTheChosenFolder()
    {
        string folder = Folder("slides", images: 0);
        var vm = NewEditor(new FakeFileDialogs { NextFolder = folder });

        await vm.BrowseFolderCommand.ExecuteAsync(null);

        Assert.Equal(folder, vm.FolderPath);
    }

    // ---- Paramètres de l'app ----

    /// <summary>Construit sans contexte de synchronisation (xUnit en installe un) : les
    /// ticks du délai de sauvegarde s'exécutent alors sur place, à l'avance de l'horloge.</summary>
    private AppSettingsViewModel NewAppSettings(ConfigService config, FakeTimeProvider time, FakeAutostart? autostart = null,
        FakeFileDialogs? dialogs = null, List<ThemePreference>? themes = null)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            return new(config, new FakeSecretProtector(), autostart ?? new FakeAutostart(), dialogs ?? new FakeFileDialogs(),
                t => themes?.Add(t), _ => { }, time);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    [Fact]
    public void ApiKey_IsSavedOnceTypingStops_Encrypted()
    {
        var config = Config();
        var time = new FakeTimeProvider();
        var vm = NewAppSettings(config, time);

        vm.WallhavenApiKey = "a";
        time.Advance(TimeSpan.FromMilliseconds(300));
        vm.WallhavenApiKey = "abc ";
        time.Advance(TimeSpan.FromMilliseconds(300));
        Assert.False(config.Load().ApiKeys.ContainsKey("wallhaven")); // délai relancé par la frappe

        time.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal("enc:abc", config.Load().ApiKeys["wallhaven"]);
    }

    [Fact]
    public void ApiKey_BeingTyped_IsSavedOnDispose()
    {
        var config = Config();
        var vm = NewAppSettings(config, new FakeTimeProvider());

        vm.WallhavenApiKey = "key";
        vm.Dispose();

        Assert.Equal("enc:key", config.Load().ApiKeys["wallhaven"]);
    }

    [Fact]
    public void Autostart_IsReadFromAndWrittenToThePlatform()
    {
        var autostart = new FakeAutostart { Enabled = true };
        var vm = NewAppSettings(Config(), new FakeTimeProvider(), autostart);
        Assert.True(vm.StartWithWindows);

        vm.StartWithWindows = false;
        Assert.False(autostart.Enabled);

        autostart.Enabled = true;
        vm.Refresh();
        Assert.True(vm.StartWithWindows);
    }

    [Fact]
    public void Theme_IsAppliedAndPersisted()
    {
        var config = Config();
        var themes = new List<ThemePreference>();
        var vm = NewAppSettings(config, new FakeTimeProvider(), themes: themes);

        vm.SelectedTheme = vm.ThemeOptions.Single(o => o.Value == ThemePreference.Light);

        Assert.Equal([ThemePreference.Light], themes);
        Assert.Equal(ThemePreference.Light, config.Load().Theme);
    }

    [Fact]
    public async Task SaveDirectory_ChosenFolder_IsPersisted_CancelChangesNothing()
    {
        var config = Config();
        var dialogs = new FakeFileDialogs();
        var vm = NewAppSettings(config, new FakeTimeProvider(), dialogs: dialogs);
        string before = vm.SaveDirectory;

        await vm.BrowseSaveDirectoryCommand.ExecuteAsync(null);
        Assert.Equal(before, vm.SaveDirectory);

        dialogs.NextFolder = "/home/me/Pictures/walls";
        await vm.BrowseSaveDirectoryCommand.ExecuteAsync(null);
        Assert.Equal("/home/me/Pictures/walls", vm.SaveDirectory);
        Assert.Equal("/home/me/Pictures/walls", config.Load().SaveDirectory);
    }
}
