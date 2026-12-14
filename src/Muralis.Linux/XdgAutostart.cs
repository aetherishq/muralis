using Muralis.Services;

namespace Muralis.Linux;

/// <summary>
/// Démarrage avec la session : entrée <c>~/.config/autostart/muralis.desktop</c> (spécification
/// XDG Autostart, suivie par KDE, GNOME et les autres). L'état se lit sur le fichier lui-même,
/// jamais sur une valeur miroir dans la config (même règle que le registre sous Windows).
/// L'icône est copiée à côté de la config et citée par chemin absolu : une AppImage n'installe
/// rien dans le thème d'icônes, où un simple <c>Icon=muralis</c> irait la chercher.
/// </summary>
public sealed class XdgAutostart : IAutostart
{
    private readonly string _path;
    private readonly Func<string?> _executable;
    private readonly string _iconPath;

    public XdgAutostart()
        : this(DefaultPath(), CurrentExecutable, DefaultIconPath())
    {
    }

    internal XdgAutostart(string path, Func<string?> executable, string iconPath)
    {
        _path = path;
        _executable = executable;
        _iconPath = iconPath;
    }

    public bool IsEnabled() => File.Exists(_path);

    public void SetEnabled(bool enable)
    {
        if (!enable)
        {
            File.Delete(_path); // sans effet si absent
            File.Delete(_iconPath);
            return;
        }

        string exe = _executable()
            ?? throw new InvalidOperationException("Cannot determine the Muralis executable path.");
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, DesktopEntry(exe, WriteIcon() ? _iconPath : "muralis"));
    }

    /// <summary>Copie l'icône embarquée (réécrite à chaque activation : elle suit les mises à
    /// jour de l'app). Un échec n'empêche pas le démarrage auto, l'entrée cite alors le nom
    /// d'icône du thème.</summary>
    private bool WriteIcon()
    {
        try
        {
            using var source = typeof(XdgAutostart).Assembly.GetManifestResourceStream(IconResource)
                ?? throw new InvalidOperationException($"Missing resource {IconResource}.");
            Directory.CreateDirectory(Path.GetDirectoryName(_iconPath)!);
            using var target = File.Create(_iconPath);
            source.CopyTo(target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Autostart icon not written ({_iconPath})", ex);
            return false;
        }
    }

    private const string IconResource = "Muralis.Linux.muralis.png";

    internal static string DesktopEntry(string executable, string icon) =>
        $"""
        [Desktop Entry]
        Type=Application
        Name=Muralis
        Comment=Multi-monitor wallpaper manager
        Exec={QuoteExec(executable)} --minimized
        Icon={icon.Replace("\\", "\\\\")}
        Terminal=false
        X-GNOME-Autostart-enabled=true

        """;

    /// <summary>Argument de la clé Exec : entre guillemets, avec les échappements de la
    /// spécification Desktop Entry (<c>"</c>, <c>`</c>, <c>$</c>, <c>\</c>, et <c>%</c> doublé).</summary>
    internal static string QuoteExec(string value)
    {
        var escaped = new System.Text.StringBuilder(value.Length + 2).Append('"');
        foreach (char c in value)
        {
            if (c is '"' or '`' or '$' or '\\')
                escaped.Append('\\');
            else if (c == '%')
                escaped.Append('%');
            escaped.Append(c);
        }
        return escaped.Append('"').ToString();
    }

    private static string DefaultPath()
    {
        string config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } xdg
            ? xdg
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Combine(config, "autostart", "muralis.desktop");
    }

    private static string DefaultIconPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Muralis", "muralis.png");

    /// <summary>Une AppImage s'exécute depuis un montage temporaire : son vrai chemin est dans
    /// <c>APPIMAGE</c>.</summary>
    private static string? CurrentExecutable() =>
        Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } appImage ? appImage : Environment.ProcessPath;
}
