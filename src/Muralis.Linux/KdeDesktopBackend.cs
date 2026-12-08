using System.Diagnostics;
using Muralis.Models;
using Muralis.Services;

namespace Muralis.Linux;

/// <summary>
/// Bureau KDE Plasma 6 : un fond par écran via plasmashell (D-Bus). Les écrans sont
/// identifiés par leur EDID (<see cref="LinuxDeviceIds"/>), jamais par l'index Plasma qui
/// change avec la priorité des écrans ; l'index est retrouvé à chaque opération en
/// rapprochant la position des sorties KScreen de celle des bureaux Plasma.
/// <para>
/// <see cref="MonitorInfo.Bounds"/> : origine en coordonnées logiques du compositeur,
/// taille en pixels physiques — c'est la taille à laquelle composer l'image pour qu'elle
/// soit nette sur un écran mis à l'échelle (ex. 1920×1080 à 110 %).
/// </para>
/// </summary>
public sealed class KdeDesktopBackend : IDesktopBackend
{
    private readonly IPlasmaShell _shell;
    private readonly Func<string> _kscreenJson;
    private readonly Func<string, byte[]?> _readEdid;

    public KdeDesktopBackend()
        : this(new PlasmaShellDBus(), RunKScreenDoctor, ReadSysfsEdid)
    {
    }

    internal KdeDesktopBackend(IPlasmaShell shell, Func<string> kscreenJson, Func<string, byte[]?> readEdid)
    {
        _shell = shell;
        _kscreenJson = kscreenJson;
        _readEdid = readEdid;
    }

    public IReadOnlyList<MonitorInfo> GetMonitors() => Enumerate().Select(s => s.Monitor).ToList();

    /// <summary>Chaque pose est isolée : un écran débranché entre-temps ou refusé par
    /// plasmashell n'empêche pas les autres.</summary>
    public void ApplyPoses(IReadOnlyList<PoseRequest> batch)
    {
        var timer = Stopwatch.StartNew();
        int failed = 0;
        IReadOnlyList<Screen>? screens = null;

        foreach (var request in batch)
        {
            try
            {
                if (request.DeviceId is null)
                {
                    // Plasma n'a pas de mode « étendre » natif : il faudra découper l'image
                    // par écran (à faire avec le compositeur d'images Linux).
                    throw new PlatformNotSupportedException("Span is not supported on KDE Plasma yet.");
                }

                screens ??= Enumerate();
                var screen = screens.FirstOrDefault(s => s.Monitor.DeviceId == request.DeviceId)
                    ?? throw new InvalidOperationException($"Screen '{request.DeviceId}' is not connected.");
                uint index = screen.PlasmaIndex
                    ?? throw new InvalidOperationException($"Screen '{request.DeviceId}' has no Plasma desktop.");

                _shell.SetImage(index, request.Path, FillMode(request.Position));
                request.Succeed();
            }
            catch (Exception ex)
            {
                failed++;
                request.Fail(ex);
            }
        }

        Log.Info($"Wallpaper pose (KDE): {batch.Count} image(s){(failed > 0 ? $", {failed} failed" : "")}, {timer.ElapsedMilliseconds} ms");
    }

    public string? GetWallpaper(string deviceId) =>
        Enumerate().FirstOrDefault(s => s.Monitor.DeviceId == deviceId) is { PlasmaIndex: { } index }
            ? _shell.GetImage(index)
            : null;

    /// <summary>Valeurs de <c>Image.fillMode</c> (QML) attendues par le plugin image de Plasma.</summary>
    internal static int FillMode(DesktopWallpaperPosition position) => position switch
    {
        DesktopWallpaperPosition.Stretch => 0, // Stretch
        DesktopWallpaperPosition.Fit => 1,     // PreserveAspectFit
        DesktopWallpaperPosition.Tile => 3,    // Tile
        DesktopWallpaperPosition.Center => 6,  // Pad
        _ => 2,                                // PreserveAspectCrop (Fill)
    };

    private sealed record Screen(MonitorInfo Monitor, uint? PlasmaIndex);

    private IReadOnlyList<Screen> Enumerate()
    {
        var outputs = KScreenOutputs.Parse(_kscreenJson());
        var ids = LinuxDeviceIds.For(outputs
            .Select(o => (o.Connector, _readEdid(o.Connector) is { } edid ? EdidIdentity.Parse(edid) : null))
            .ToList());
        var plasma = _shell.GetScreens();

        return outputs.Select((o, i) =>
        {
            var bounds = new PixelRect(o.X, o.Y, o.X + o.Width, o.Y + o.Height);
            var match = plasma.Where(p => p.X == o.X && p.Y == o.Y).Select(p => (uint?)p.Index).FirstOrDefault();
            return new Screen(new MonitorInfo(ids[i], bounds), match);
        }).ToList();
    }

    private static string RunKScreenDoctor()
    {
        var start = new ProcessStartInfo("kscreen-doctor", "-j")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("Could not start kscreen-doctor.");
        process.ErrorDataReceived += static (_, _) => { };
        process.BeginErrorReadLine();
        string output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(TimeSpan.FromSeconds(5)))
        {
            process.Kill();
            throw new TimeoutException("kscreen-doctor did not answer within 5 s.");
        }
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"kscreen-doctor exited with code {process.ExitCode}.");
        return output;
    }

    /// <summary>EDID d'un connecteur (<c>/sys/class/drm/card*-DP-7/edid</c>), null si absent.</summary>
    private static byte[]? ReadSysfsEdid(string connector)
    {
        try
        {
            foreach (string dir in Directory.EnumerateDirectories("/sys/class/drm", $"card*-{connector}"))
            {
                string path = Path.Combine(dir, "edid");
                if (File.Exists(path) && File.ReadAllBytes(path) is { Length: > 0 } bytes)
                    return bytes;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // EDID illisible : l'écran sera identifié par son connecteur.
        }
        return null;
    }
}
