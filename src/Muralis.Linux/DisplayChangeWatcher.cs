using Muralis.Services;

namespace Muralis.Linux;

/// <summary>
/// Signale les changements d'écrans probables (dock/undock, écran branché ou retiré,
/// résolution). Sous Wayland, KScreen n'expose aucun signal D-Bus exploitable (son backend
/// tourne dans KWin) : on sonde. Toutes les <see cref="FastInterval"/>, l'état des connecteurs
/// DRM (lecture de quelques fichiers sysfs, sans processus) ; toutes les
/// <see cref="SlowInterval"/>, un signal inconditionnel pour rattraper ce que les connecteurs
/// ne montrent pas (résolution, disposition). L'abonné compare lui-même les dispositions
/// (<see cref="ScreenMatcher.SameLayout"/>) et attend le calme (debounce) avant d'agir.
/// </summary>
public sealed class DisplayChangeWatcher : IDisposable
{
    public static readonly TimeSpan FastInterval = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan SlowInterval = TimeSpan.FromMinutes(1);

    private readonly Func<string> _fingerprint;
    private readonly RecurringTimer _fast;
    private readonly RecurringTimer _slow;
    private string _last;

    public DisplayChangeWatcher(TimeProvider time, SynchronizationContext? context)
        : this(time, context, () => ConnectorFingerprint("/sys/class/drm"))
    {
    }

    internal DisplayChangeWatcher(TimeProvider time, SynchronizationContext? context, Func<string> fingerprint)
    {
        _fingerprint = fingerprint;
        _last = SafeFingerprint();
        _fast = new RecurringTimer(time, context, FastInterval, CheckConnectors);
        _slow = new RecurringTimer(time, context, SlowInterval, () => MaybeChanged?.Invoke());
    }

    /// <summary>La disposition a peut-être changé. Levé sur le contexte fourni.</summary>
    public event Action? MaybeChanged;

    public void Start()
    {
        _fast.Start();
        _slow.Start();
    }

    private void CheckConnectors()
    {
        string current = SafeFingerprint();
        if (current == _last)
            return;
        _last = current;
        MaybeChanged?.Invoke();
    }

    private string SafeFingerprint()
    {
        try
        {
            return _fingerprint();
        }
        catch (Exception ex)
        {
            Log.Warn("Display connector probe failed", ex);
            return _last ?? string.Empty;
        }
    }

    /// <summary>Connecteurs DRM et leur état (<c>connected</c>, <c>enabled</c>).</summary>
    internal static string ConnectorFingerprint(string drmRoot)
    {
        if (!Directory.Exists(drmRoot))
            return string.Empty;

        var parts = new List<string>();
        foreach (string connector in Directory.EnumerateDirectories(drmRoot, "card*-*").Order(StringComparer.Ordinal))
        {
            parts.Add($"{Path.GetFileName(connector)}={Read(connector, "status")}/{Read(connector, "enabled")}");
        }
        return string.Join(';', parts);

        static string Read(string dir, string file)
        {
            try
            {
                return File.ReadAllText(Path.Combine(dir, file)).Trim();
            }
            catch (IOException)
            {
                return "?";
            }
            catch (UnauthorizedAccessException)
            {
                return "?";
            }
        }
    }

    public void Dispose()
    {
        _fast.Dispose();
        _slow.Dispose();
    }
}
