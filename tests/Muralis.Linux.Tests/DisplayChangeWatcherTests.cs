using Microsoft.Extensions.Time.Testing;
using Muralis.Linux;

namespace Muralis.Linux.Tests;

public sealed class DisplayChangeWatcherTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "muralis-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void ConnectorChange_IsSignalledAtTheNextProbe_Once()
    {
        var time = new FakeTimeProvider();
        string state = "DP-1=connected";
        using var watcher = new DisplayChangeWatcher(time, context: null, () => state);
        int signals = 0;
        watcher.MaybeChanged += () => signals++;
        watcher.Start();

        time.Advance(DisplayChangeWatcher.FastInterval * 3);
        Assert.Equal(0, signals);

        state = "DP-1=disconnected";
        time.Advance(DisplayChangeWatcher.FastInterval);
        Assert.Equal(1, signals);
        time.Advance(DisplayChangeWatcher.FastInterval * 3);
        Assert.Equal(1, signals);
    }

    [Fact]
    public void SlowProbe_SignalsUnconditionally()
    {
        var time = new FakeTimeProvider();
        using var watcher = new DisplayChangeWatcher(time, context: null, () => "same");
        int signals = 0;
        watcher.MaybeChanged += () => signals++;
        watcher.Start();

        time.Advance(DisplayChangeWatcher.SlowInterval);
        Assert.Equal(1, signals);
    }

    [Fact]
    public void ProbeFailure_KeepsTheLastState()
    {
        var time = new FakeTimeProvider();
        bool fail = false;
        using var watcher = new DisplayChangeWatcher(time, context: null, () => fail ? throw new IOException() : "A");
        int signals = 0;
        watcher.MaybeChanged += () => signals++;
        watcher.Start();

        fail = true;
        time.Advance(DisplayChangeWatcher.FastInterval * 2);
        Assert.Equal(0, signals);
    }

    [Fact]
    public void ConnectorFingerprint_ReadsStatusAndEnabled()
    {
        foreach (var (name, status) in new[] { ("card1-DP-2", "disconnected"), ("card1-DP-1", "connected") })
        {
            string dir = Path.Combine(_dir, name);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "status"), status + "\n");
            File.WriteAllText(Path.Combine(dir, "enabled"), "enabled\n");
        }
        Directory.CreateDirectory(Path.Combine(_dir, "renderD128"));

        Assert.Equal("card1-DP-1=connected/enabled;card1-DP-2=disconnected/enabled",
            DisplayChangeWatcher.ConnectorFingerprint(_dir));
    }

    [Fact]
    public void ConnectorFingerprint_IsEmpty_WithoutDrm() =>
        Assert.Equal(string.Empty, DisplayChangeWatcher.ConnectorFingerprint(Path.Combine(_dir, "missing")));
}
