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

    private string IconPath => Path.Combine(_dir, "data", "Muralis", "muralis.png");

    [Fact]
    public void SetEnabled_WritesAndRemovesTheDesktopEntryAndItsIcon()
    {
        var autostart = new XdgAutostart(EntryPath, () => "/opt/muralis/muralis", IconPath);
        Assert.False(autostart.IsEnabled());

        autostart.SetEnabled(true);
        Assert.True(autostart.IsEnabled());
        Assert.Contains("Exec=\"/opt/muralis/muralis\" --minimized", File.ReadAllText(EntryPath));
        Assert.Equal(IconPath.Replace("\\", "\\\\"), IconValue()); // \\ est échappé, comme le veut la spécification
        byte[] png = File.ReadAllBytes(IconPath);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], png[..4]);

        autostart.SetEnabled(false);
        Assert.False(autostart.IsEnabled());
        Assert.False(File.Exists(IconPath));
        autostart.SetEnabled(false); // déjà absent : sans effet
    }

    [Fact]
    public void SetEnabled_FallsBackToTheThemeIcon_WhenTheIconCannotBeWritten()
    {
        Directory.CreateDirectory(_dir);
        string blocker = Path.Combine(_dir, "file");
        File.WriteAllText(blocker, ""); // un fichier là où il faudrait un dossier
        var autostart = new XdgAutostart(EntryPath, () => "/opt/muralis/muralis", Path.Combine(blocker, "muralis.png"));

        autostart.SetEnabled(true);

        Assert.Equal("muralis", IconValue());
    }

    private string IconValue() =>
        File.ReadAllLines(EntryPath).Single(l => l.StartsWith("Icon=", StringComparison.Ordinal))["Icon=".Length..];

    [Fact]
    public void QuoteExec_EscapesReservedCharacters() =>
        Assert.Equal("\"/home/a b/100%/\\$x\"", XdgAutostart.QuoteExec("/home/a b/100%/$x").Replace("%%", "%"));

    [Fact]
    public void QuoteExec_DoublesPercent() =>
        Assert.Equal("\"/a%%b\"", XdgAutostart.QuoteExec("/a%b"));
}
