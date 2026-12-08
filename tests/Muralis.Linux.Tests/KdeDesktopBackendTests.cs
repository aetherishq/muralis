using Muralis.Linux;
using Muralis.Models;
using Muralis.Services;
using Tmds.DBus.Protocol;

namespace Muralis.Linux.Tests;

public class EdidTests
{
    /// <summary>EDID minimal : en-tête, fabricant « FUS », produit 0x0852, série donnée.</summary>
    internal static byte[] Edid(string manufacturer = "FUS", ushort product = 0x0852, uint serial = 0x1EEF)
    {
        var edid = new byte[128];
        new byte[] { 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00 }.CopyTo(edid, 0);
        int packed = ((manufacturer[0] - 'A' + 1) << 10) | ((manufacturer[1] - 'A' + 1) << 5) | (manufacturer[2] - 'A' + 1);
        edid[8] = (byte)(packed >> 8);
        edid[9] = (byte)packed;
        edid[10] = (byte)product;
        edid[11] = (byte)(product >> 8);
        BitConverter.GetBytes(serial).CopyTo(edid, 12);
        return edid;
    }

    [Fact]
    public void Parse_ReadsManufacturerProductAndSerial()
    {
        var id = EdidIdentity.Parse(Edid());

        Assert.Equal(new EdidIdentity("FUS", 0x0852, 0x1EEF), id);
        Assert.Equal("FUS0852", id!.Value.HardwareId);
    }

    [Fact]
    public void Parse_RejectsWhatIsNotAnEdid()
    {
        Assert.Null(EdidIdentity.Parse([]));
        Assert.Null(EdidIdentity.Parse(new byte[128]));
        Assert.Null(EdidIdentity.Parse(Edid().AsSpan(0, 12)));
    }
}

public class LinuxDeviceIdsTests
{
    private static readonly EdidIdentity WithSerial = new("FUS", 0x0852, 0x1EEF);
    private static readonly EdidIdentity NoSerial = new("CMN", 0x151B, 0);

    [Fact]
    public void SerialMakesTheIdIndependentOfThePort()
    {
        Assert.Equal(["DISPLAY#FUS0852#00001EEF"], LinuxDeviceIds.For([("DP-7", WithSerial)]));
        Assert.Equal(["DISPLAY#FUS0852#00001EEF"], LinuxDeviceIds.For([("DP-2", WithSerial)]));
    }

    [Fact]
    public void WithoutSerialOrEdid_TheIdIsBoundToThePort()
    {
        Assert.Equal(
            ["DISPLAY#CMN151B#eDP-1", "CONNECTOR#HDMI-A-1"],
            LinuxDeviceIds.For([("eDP-1", NoSerial), ("HDMI-A-1", null)]));
    }

    [Fact]
    public void TwinScreensWithTheSameSerial_FallBackToThePort()
    {
        Assert.Equal(
            ["DISPLAY#FUS0852#DP-5", "DISPLAY#FUS0852#DP-7"],
            LinuxDeviceIds.For([("DP-5", WithSerial), ("DP-7", WithSerial)]));
    }

    [Fact]
    public void IdsCarryAHardwareIdUnderstoodByScreenMatcher()
    {
        Assert.Equal("FUS0852", ScreenMatcher.HardwareId("DISPLAY#FUS0852#00001EEF"));
        Assert.Null(ScreenMatcher.HardwareId("CONNECTOR#HDMI-A-1"));
    }
}

public class ParsingTests
{
    internal const string KScreenJson = """
        {"outputs":[
          {"connected":true,"enabled":true,"name":"DP-7","pos":{"x":2946,"y":494},"size":{"width":1920,"height":1200},"scale":1},
          {"connected":true,"enabled":true,"name":"DP-5","pos":{"x":0,"y":0},"size":{"width":1200,"height":1920},"scale":1},
          {"connected":true,"enabled":true,"name":"eDP-1","pos":{"x":1200,"y":614},"size":{"width":1920,"height":1080},"scale":1.1},
          {"connected":true,"enabled":false,"name":"HDMI-A-1","pos":{"x":0,"y":0},"size":{"width":1920,"height":1080},"scale":1},
          {"connected":false,"enabled":false,"name":"DP-1","pos":{"x":0,"y":0},"size":{"width":0,"height":0}}
        ],"screen":{}}
        """;

    [Fact]
    public void KScreen_KeepsOnlyActiveOutputs()
    {
        var outputs = KScreenOutputs.Parse(KScreenJson);

        Assert.Equal(["DP-7", "DP-5", "eDP-1"], outputs.Select(o => o.Connector));
        Assert.Equal(new KScreenOutput("eDP-1", 1200, 614, 1920, 1080, 1.1), outputs[2]);
    }

    [Fact]
    public void Plasma_IgnoresInactiveActivitiesDuplicatesAndGarbage()
    {
        var screens = PlasmaScreens.Parse("1|0|0\n2|2946|494\n0|1200|614\n-1|0|0\n1|0|0\nnonsense\n");

        Assert.Equal([new PlasmaScreen(1, 0, 0), new PlasmaScreen(2, 2946, 494), new PlasmaScreen(0, 1200, 614)], screens);
    }

    [Fact]
    public void WallpaperParameters_GiveAPathOnlyForTheImagePlugin()
    {
        var image = new Dictionary<string, VariantValue>
        {
            ["wallpaperPlugin"] = VariantValue.String("org.kde.image"),
            ["Image"] = VariantValue.String("file:///home/me/Images/mon%20fond.png"),
        };
        var potd = new Dictionary<string, VariantValue>
        {
            ["wallpaperPlugin"] = VariantValue.String("org.kde.potd"),
            ["Provider"] = VariantValue.String("bing"),
        };

        Assert.Equal("/home/me/Images/mon fond.png", PlasmaShellDBus.ImagePathFrom(image));
        Assert.Null(PlasmaShellDBus.ImagePathFrom(potd));
    }
}

public class KdeDesktopBackendTests
{
    private sealed class FakeShell : IPlasmaShell
    {
        public List<PlasmaScreen> Screens { get; } = [new(1, 0, 0), new(2, 2946, 494), new(0, 1200, 614)];
        public List<(uint Screen, string Path, int FillMode)> Sets { get; } = [];
        public uint? FailingScreen { get; set; }

        public IReadOnlyList<PlasmaScreen> GetScreens() => Screens;

        public void SetImage(uint screen, string imagePath, int fillMode)
        {
            if (screen == FailingScreen)
                throw new InvalidOperationException("plasmashell said no");
            Sets.Add((screen, imagePath, fillMode));
        }

        public string? GetImage(uint screen) => $"/img/{screen}.png";
    }

    private const string Internal = "DISPLAY#CMN151B#eDP-1";
    private const string Portrait = "DISPLAY#FUS0854#0003C60B";
    private const string Landscape = "DISPLAY#FUS0852#00001EEF";

    private static byte[]? ReadEdid(string connector) => connector switch
    {
        "DP-7" => EdidTests.Edid("FUS", 0x0852, 0x1EEF),
        "DP-5" => EdidTests.Edid("FUS", 0x0854, 0x3C60B),
        "eDP-1" => EdidTests.Edid("CMN", 0x151B, 0),
        _ => null,
    };

    private static KdeDesktopBackend Backend(FakeShell shell) =>
        new(shell, () => ParsingTests.KScreenJson, ReadEdid);

    [Fact]
    public void GetMonitors_IdentifiesScreensByEdidWithPhysicalSize()
    {
        var monitors = Backend(new FakeShell()).GetMonitors();

        Assert.Equal([Landscape, Portrait, Internal], monitors.Select(m => m.DeviceId));
        // Écran à 110 % : la taille reste celle de la dalle, pas la taille logique.
        Assert.Equal(new PixelRect(1200, 614, 3120, 1694), monitors[2].Bounds);
        Assert.Equal((1200, 1920), (monitors[1].Width, monitors[1].Height));
    }

    [Fact]
    public async Task ApplyPoses_TargetsThePlasmaIndexFoundByPosition()
    {
        var shell = new FakeShell();
        var internalScreen = new PoseRequest(Internal, "/c/a.png", DesktopWallpaperPosition.Fill);
        var portrait = new PoseRequest(Portrait, "/c/b.png", DesktopWallpaperPosition.Fit);

        Backend(shell).ApplyPoses([internalScreen, portrait]);

        await internalScreen.Completion.Task;
        await portrait.Completion.Task;
        Assert.Equal([(0u, "/c/a.png", 2), (1u, "/c/b.png", 1)], shell.Sets);
    }

    [Fact]
    public async Task ApplyPoses_IsolatesFailures()
    {
        var shell = new FakeShell { FailingScreen = 1 };
        var refused = new PoseRequest(Portrait, "/c/b.png", DesktopWallpaperPosition.Fill);
        var unplugged = new PoseRequest("DISPLAY#DEL0001#00000001", "/c/x.png", DesktopWallpaperPosition.Fill);
        var span = new PoseRequest(null, "/c/s.png", DesktopWallpaperPosition.Span);
        var ok = new PoseRequest(Landscape, "/c/c.png", DesktopWallpaperPosition.Fill);

        Backend(shell).ApplyPoses([refused, unplugged, span, ok]);

        await Assert.ThrowsAsync<InvalidOperationException>(() => refused.Completion.Task);
        await Assert.ThrowsAsync<InvalidOperationException>(() => unplugged.Completion.Task);
        await Assert.ThrowsAsync<PlatformNotSupportedException>(() => span.Completion.Task);
        await ok.Completion.Task;
        Assert.Equal([(2u, "/c/c.png", 2)], shell.Sets);
    }

    [Fact]
    public void GetWallpaper_ReadsTheScreenByDeviceId()
    {
        var backend = Backend(new FakeShell());

        Assert.Equal("/img/2.png", backend.GetWallpaper(Landscape));
        Assert.Null(backend.GetWallpaper("DISPLAY#DEL0001#00000001"));
    }

    [Theory]
    [InlineData(DesktopWallpaperPosition.Stretch, 0)]
    [InlineData(DesktopWallpaperPosition.Fit, 1)]
    [InlineData(DesktopWallpaperPosition.Fill, 2)]
    [InlineData(DesktopWallpaperPosition.Tile, 3)]
    [InlineData(DesktopWallpaperPosition.Center, 6)]
    public void FillMode_MapsToQmlImageFillMode(DesktopWallpaperPosition position, int expected) =>
        Assert.Equal(expected, KdeDesktopBackend.FillMode(position));
}
