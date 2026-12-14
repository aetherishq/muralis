using Muralis.Linux;

namespace Muralis.Linux.Tests;

public sealed class XdgAutostartTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "muralis-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private string EntryPath => Path.Combine(_dir, "autostart", "muralis.desktop");

    [Fact]
    public void SetEnabled_WritesAndRemovesTheDesktopEntry()
    {
        var autostart = new XdgAutostart(EntryPath, () => "/opt/muralis/muralis");
        Assert.False(autostart.IsEnabled());

        autostart.SetEnabled(true);
        Assert.True(autostart.IsEnabled());
        Assert.Contains("Exec=\"/opt/muralis/muralis\" --minimized", File.ReadAllText(EntryPath));

        autostart.SetEnabled(false);
        Assert.False(autostart.IsEnabled());
        autostart.SetEnabled(false); // déjà absent : sans effet
    }

    [Fact]
    public void QuoteExec_EscapesReservedCharacters() =>
        Assert.Equal("\"/home/a b/100%/\\$x\"", XdgAutostart.QuoteExec("/home/a b/100%/$x").Replace("%%", "%"));

    [Fact]
    public void QuoteExec_DoublesPercent() =>
        Assert.Equal("\"/a%%b\"", XdgAutostart.QuoteExec("/a%b"));
}
