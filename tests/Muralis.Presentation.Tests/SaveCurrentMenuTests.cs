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
