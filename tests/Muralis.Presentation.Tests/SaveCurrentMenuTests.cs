using Muralis.Models;
using Muralis.Resources;
using Muralis.Services;

namespace Muralis.Presentation.Tests;

public sealed class SaveCurrentMenuTests
{
    private static MonitorInfo Monitor(string id, int left) => new(id, new PixelRect(left, 0, left + 1920, 1080));

    [Fact]
    public void Entries_NameScreensByPosition_AndTheUnifiedTargetAsAllScreens()
    {
        var monitors = new[] { Monitor("A", 0), Monitor("B", 1920) };

        var entries = SaveCurrentMenu.Entries([("B", "/b.jpg"), ("", "/all.jpg"), ("gone", "/x.jpg")], monitors);

        Assert.Equal(
            [
                new SaveCurrentMenu.Entry("B", string.Format(Strings.Screen_LabelFormat, 2)),
                new SaveCurrentMenu.Entry("", Strings.Screen_AllScreens),
                new SaveCurrentMenu.Entry("gone", Strings.Screen_AllScreens),
            ],
            entries);
    }

    [Fact]
    public void Entries_AreEmpty_WithoutWebImages() =>
        Assert.Empty(SaveCurrentMenu.Entries([], [Monitor("A", 0)]));
}

public sealed class PlatformCapabilityTests
{
    [Fact]
    public void UnifiedTarget_HidesSpan_WhenTheDesktopCannotSpan()
    {
        var sources = new ViewModels.SourcesViewModel(new ConfigService(Path.Combine(Path.GetTempPath(), "muralis-tests-" + Guid.NewGuid().ToString("N"))));
        var config = new ScreenConfig { DisplayMode = DesktopWallpaperPosition.Span };

        var withSpan = new ViewModels.ScreenSettingsViewModel(config, sources.EditorRandomOptions, sources.EditorDailyOptions, new FakeFileDialogs(), new FakeThumbnailLoader());
        var withoutSpan = new ViewModels.ScreenSettingsViewModel(config, sources.EditorRandomOptions, sources.EditorDailyOptions, new FakeFileDialogs(), new FakeThumbnailLoader(), includeSpan: false);

        Assert.Contains(withSpan.AvailableModes, m => m.Value == DesktopWallpaperPosition.Span);
        Assert.DoesNotContain(withoutSpan.AvailableModes, m => m.Value == DesktopWallpaperPosition.Span);
        Assert.Equal(DesktopWallpaperPosition.Fill, withoutSpan.SelectedMode.Value); // span persisté : repli sur Fill
    }

    [Fact]
    public void PlatformText_UsesTheNeutralVariant_OutsideWindows()
    {
        if (OperatingSystem.IsWindows())
            Assert.Equal(Strings.Option_System, PlatformText.Option_System);
        else
            Assert.Equal(Strings.Option_SystemLinux, PlatformText.Option_System);
    }
}
