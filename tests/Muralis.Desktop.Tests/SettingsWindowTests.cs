using System.Net.Http;
using Point = Avalonia.Point;
using Thickness = Avalonia.Thickness;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
using Muralis.Desktop.Services;
using Muralis.Desktop.Views;
using Muralis.Models;
using Muralis.Services;
using Muralis.Services.Sources;
using Muralis.ViewModels;
using Avalonia.VisualTree;
using SkiaSharp;

namespace Muralis.Desktop.Tests;

/// <summary>Fenêtre de paramètres rendue hors écran sur la disposition d'arkham (un écran
/// portrait et deux paysage décalés).</summary>
public sealed class SettingsWindowTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "muralis-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>Fichiers que la fenêtre a demandé de montrer dans le gestionnaire de fichiers.</summary>
    private List<string> ShownInFolder { get; } = [];

    public SettingsWindowTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private sealed class FakeDesktop(IReadOnlyList<MonitorInfo> monitors, string wallpaper) : IDesktopBackend
    {
        public IReadOnlyList<MonitorInfo> GetMonitors() => monitors;

        public void ApplyPoses(IReadOnlyList<PoseRequest> batch)
        {
            foreach (var request in batch)
                request.Succeed();
        }

        public string? GetWallpaper(string deviceId) => wallpaper;
    }

    private sealed class FakeComposer : IImageComposer
    {
        public Task<string> ComposeAsync(string sourcePath, int targetWidth, int targetHeight, DesktopWallpaperPosition mode) =>
            Task.FromResult(sourcePath);
    }

    private sealed class FakeSecrets : ISecretProtector
    {
        public string Protect(string plain) => "enc:" + plain;

        public string? Unprotect(string blob) => blob.StartsWith("enc:", StringComparison.Ordinal) ? blob[4..] : null;
    }

    private sealed class FakeAutostart : IAutostart
    {
        public bool Enabled { get; private set; }

        public bool IsEnabled() => Enabled;

        public void SetEnabled(bool enable) => Enabled = enable;
    }

    /// <summary>Dégradé 1920×1080 : la miniature du sélecteur doit le montrer recadré.</summary>
    private string Wallpaper()
    {
        string path = Path.Combine(_dir, "wallpaper.png");
        using var bitmap = new SKBitmap(1920, 1080);
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint())
        {
            paint.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(1920, 1080),
                [new SKColor(0x1E, 0x3A, 0x8A), new SKColor(0xF5, 0x9E, 0x0B)], SKShaderTileMode.Clamp);
            canvas.DrawRect(0, 0, 1920, 1080, paint);
        }
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 90);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private (SettingsWindow Window, SettingsViewModel ViewModel, ConfigService Config) NewWindow()
    {
        var monitors = new[]
        {
            new MonitorInfo("DISPLAY#ACI24A5#01010101", new PixelRect(0, 0, 1080, 1920)),
            new MonitorInfo("DISPLAY#ACR06F5#93101884", new PixelRect(1080, 346, 3000, 1426)),
            new MonitorInfo("DISPLAY#DELD04A#304C4454", new PixelRect(3000, 684, 4920, 1764)),
        };
        var config = new ConfigService(Path.Combine(_dir, "data"));
        var desktop = new FakeDesktop(monitors, Wallpaper());
        var wallpapers = new WallpaperService(new FakeComposer(), desktop);
        var secrets = new FakeSecrets();
        var fetcher = new WebWallpaperFetcher(new HttpClient(), config, secrets);
        var slideshow = new SlideshowService(wallpapers, fetcher);
        var dialogs = new AvaloniaFileDialogs(() => null);
        var appSettings = new AppSettingsViewModel(config, secrets, new FakeAutostart(), dialogs, _ => { }, _ => { }, TimeProvider.System);
        var vm = new SettingsViewModel(config, desktop, wallpapers, slideshow, new ImageSaveService(config, slideshow, fetcher),
            appSettings, new SourcesViewModel(config), dialogs, new AvaloniaThumbnailLoader(),
            file => ShownInFolder.Add(file), supportsSpan: false);
        var window = new SettingsWindow(vm, () => true);
        return (window, vm, config);
    }

    private static void Navigate(SettingsWindow window, string tag)
    {
        var navigation = window.FindControl<FANavigationView>("Navigation")!;
        navigation.SelectedItem = navigation.MenuItems.Concat(navigation.FooterMenuItems)
            .OfType<FANavigationViewItem>()
            .Single(i => (string?)i.Tag == tag);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Exporte la page affichée si <c>MURALIS_UI_SNAPSHOTS</c> désigne un dossier.</summary>
    private static void Snapshot(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        var frame = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window);
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("MURALIS_UI_SNAPSHOTS") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            frame!.Save(Path.Combine(dir, name + ".png"));
        }
    }

    [AvaloniaFact]
    public void EveryPage_Renders()
    {
        var (window, _, _) = NewWindow();
        window.Show();

        Snapshot(window, "wallpapers");
        Navigate(window, "sources");
        Assert.IsType<SourcesPage>(window.FindControl<ContentControl>("PageHost")!.Content);
        Snapshot(window, "sources");
        Navigate(window, "settings");
        Assert.IsType<AppSettingsPage>(window.FindControl<ContentControl>("PageHost")!.Content);
        Snapshot(window, "settings");
        window.Close();
    }

    [AvaloniaFact]
    public void WallpapersPage_TracksItsVisibility()
    {
        var (window, vm, _) = NewWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.IsWallpapersPageActive);

        Navigate(window, "sources");
        Assert.False(vm.IsWallpapersPageActive);
        window.Close();
    }

    [AvaloniaFact]
    public void Selector_ShowsEveryScreen_AndTheSlideshowEditor()
    {
        var (window, vm, _) = NewWindow();
        window.Show();
        Assert.Equal(3, vm.Screens.Count);

        window.Height = 1100;
        vm.SelectedScreen = vm.Screens[2];
        vm.SelectedScreen.IsSlideshow = true;
        Snapshot(window, "wallpapers-slideshow");

        vm.UnifiedMode = true;
        Snapshot(window, "wallpapers-unified");
        Assert.DoesNotContain(vm.UnifiedScreen!.AvailableModes, m => m.Value == DesktopWallpaperPosition.Span);
        window.Close();
    }

    /// <summary>#81 : les états de repos sont des styles, pas des valeurs locales, sinon le
    /// survol et la sélection ne peuvent pas les changer (le bouton « Enregistrer » restait
    /// caché).</summary>
    [AvaloniaFact]
    public void Selector_HoverShowsTheSaveButton_AndSelectionThickensTheBorder()
    {
        var (window, vm, _) = NewWindow();
        window.Show();
        vm.Screens[0].CanSaveCurrent = true;
        vm.SelectedScreen = vm.Screens[0];
        Dispatcher.UIThread.RunJobs();

        // Miniatures du sélecteur seulement (la page a d'autres listes).
        var items = window.GetVisualDescendants().OfType<ListBoxItem>()
            .Where(i => i.GetVisualDescendants().OfType<Border>().Any(b => b.Classes.Contains("rect")))
            .ToList();
        Assert.Equal(3, items.Count);
        Panel Overlay(ListBoxItem item) => item.GetVisualDescendants().OfType<Panel>().Single(p => p.Classes.Contains("saveOverlay"));
        Border Rect(ListBoxItem item) => item.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("rect"));

        Assert.False(Overlay(items[0]).IsVisible);
        Assert.Equal(new Thickness(2), Rect(items[0]).BorderThickness);
        Assert.Equal(new Thickness(1), Rect(items[1]).BorderThickness);

        var center = Avalonia.VisualExtensions.TranslatePoint(items[0], new Point(items[0].Bounds.Width / 2, items[0].Bounds.Height / 2), window)!.Value;
        Avalonia.Headless.HeadlessWindowExtensions.MouseMove(window, center, Avalonia.Input.RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Overlay(items[0]).IsVisible);
        Assert.True(Overlay(items[0]).GetVisualDescendants().OfType<Button>().Single().IsEffectivelyVisible);
        Snapshot(window, "wallpapers-hover-save");

        // Écran sans image web : le survol ne montre pas de bouton.
        center = Avalonia.VisualExtensions.TranslatePoint(items[1], new Point(items[1].Bounds.Width / 2, items[1].Bounds.Height / 2), window)!.Value;
        Avalonia.Headless.HeadlessWindowExtensions.MouseMove(window, center, Avalonia.Input.RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.False(Overlay(items[0]).IsVisible);
        Assert.False(Overlay(items[1]).GetVisualDescendants().OfType<Button>().Single().IsEffectivelyVisible);
        window.Close();
    }

    /// <summary>#79 : après un enregistrement depuis une miniature, la barre d'état propose
    /// d'ouvrir le dossier ; tout nouveau message retire le lien.</summary>
    [AvaloniaFact]
    public void StatusBar_OffersToOpenTheSavedFolder()
    {
        var (window, vm, _) = NewWindow();
        window.Show();
        var link = window.GetVisualDescendants().OfType<HyperlinkButton>()
            .Single(b => (b.Content as string) == Muralis.Resources.Strings.Status_OpenSavedFolder);
        Assert.False(link.IsEffectivelyVisible);

        string saved = Path.Combine(_dir, "saved", "image.jpg");
        vm.StatusMessage = "Image saved: image.jpg";
        vm.SavedFile = saved;
        Dispatcher.UIThread.RunJobs();
        Assert.True(link.IsEffectivelyVisible);
        Snapshot(window, "wallpapers-saved-link");

        link.Command!.Execute(link.CommandParameter);
        Assert.Equal([saved], ShownInFolder);

        vm.StatusMessage = "Applied to 3 screen(s).";
        Dispatcher.UIThread.RunJobs();
        Assert.Null(vm.SavedFile);
        Assert.False(link.IsEffectivelyVisible);
        window.Close();
    }

    /// <summary>« Appliquer à tous les écrans » recopie le mode d'affichage sans rien poser ;
    /// le lien n'existe qu'en mode par écran. Un écran jamais configuré démarre en Fit.</summary>
    [AvaloniaFact]
    public void DisplayMode_ApplyToAllScreens_CopiesTheModeOnly()
    {
        var (window, vm, config) = NewWindow();
        window.Height = 1100;
        window.Show();
        Assert.All(vm.Screens, s => Assert.Equal(DesktopWallpaperPosition.Fit, s.SelectedMode.Value));

        vm.SelectedScreen = vm.Screens[1];
        vm.Screens[1].SelectedMode = vm.Screens[1].AvailableModes.Single(m => m.Value == DesktopWallpaperPosition.Stretch);
        Dispatcher.UIThread.RunJobs();
        var link = window.GetVisualDescendants().OfType<HyperlinkButton>()
            .Single(b => (b.Content as string) == Muralis.Resources.Strings.Wallpapers_ApplyModeToAll && b.IsEffectivelyVisible);
        Snapshot(window, "wallpapers-mode-to-all");

        link.Command!.Execute(link.CommandParameter);
        Assert.All(vm.Screens, s => Assert.Equal(DesktopWallpaperPosition.Stretch, s.SelectedMode.Value));
        Assert.Contains(vm.Screens[1].SelectedMode.Label, vm.StatusMessage);
        Assert.Empty(config.Load().Screens); // rien d'enregistré avant « Appliquer »

        vm.UnifiedMode = true;
        Dispatcher.UIThread.RunJobs();
        Assert.False(vm.CanApplyModeToAll);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<HyperlinkButton>(),
            b => (b.Content as string) == Muralis.Resources.Strings.Wallpapers_ApplyModeToAll && b.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void SourcesPage_ShowsTheWallhavenForm()
    {
        var (window, vm, _) = NewWindow();
        window.Height = 1100;
        window.Show();
        vm.Sources.SelectedPreset = vm.Sources.AvailablePresets.Single(p => p.Name == "Wallhaven");
        vm.Sources.AddPresetCommand.Execute(null);
        Assert.Single(vm.Sources.Sources);
        Navigate(window, "sources");

        var card = window.GetVisualDescendants().OfType<FASettingsExpander>().First();
        card.IsExpanded = true;
        Snapshot(window, "sources-wallhaven");

        // Commandes de la page atteintes depuis la card (et non depuis la card elle-même,
        // qui est aussi un ItemsControl).
        var remove = window.GetVisualDescendants().OfType<Button>()
            .Single(b => (b.Content as string) == Muralis.Resources.Strings.Sources_Remove);
        Assert.True(remove.IsEffectivelyEnabled);
        remove.Command!.Execute(remove.CommandParameter);
        Assert.Empty(vm.Sources.Sources);
        window.Close();
    }

    [AvaloniaFact]
    public void Closing_HidesTheWindow_UnlessClosingForReal()
    {
        var (window, vm, _) = NewWindow();
        bool forReal = false;
        var hiding = new SettingsWindow(vm, () => forReal);
        hiding.Show();

        hiding.Close();
        Assert.True(hiding.IsVisible is false);
        hiding.Show();
        forReal = true;
        hiding.Close();
        window.Close();
    }

    [Theory]
    [InlineData(WindowCloseReason.WindowClosing, false, true)]
    [InlineData(WindowCloseReason.WindowClosing, true, false)]
    [InlineData(WindowCloseReason.OSShutdown, false, false)]
    [InlineData(WindowCloseReason.ApplicationShutdown, false, false)]
    [InlineData(WindowCloseReason.OwnerWindowClosing, false, false)]
    public void OnlyTheCloseButtonHidesTheWindow(WindowCloseReason reason, bool mayClose, bool hides) =>
        Assert.Equal(hides, SettingsWindow.HidesInsteadOfClosing(reason, mayClose));

    /// <summary>
    /// Fenêtre ouverte puis masquée par le X : à la fin de session, Avalonia la ferme avec la
    /// raison <see cref="WindowCloseReason.OSShutdown"/>. Si elle refusait, il annulerait le
    /// logout (#83). Chemin interne d'Avalonia (<c>CloseCore</c>), appelé par réflexion.
    /// </summary>
    [AvaloniaFact]
    public void SessionEnd_ClosesAHiddenWindow()
    {
        var (_, vm, _) = NewWindow();
        var window = new SettingsWindow(vm, () => false);
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        window.Close();
        Assert.False(window.IsVisible);
        Assert.False(closed);

        var closeCore = typeof(Window).GetMethod("CloseCore",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        closeCore.Invoke(window, [WindowCloseReason.OSShutdown, false, false]);

        Assert.True(closed);
    }
}
