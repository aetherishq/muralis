using Muralis.Services;

namespace Muralis.Linux;

/// <summary>
/// Démarrage avec la session : entrée <c>~/.config/autostart/muralis.desktop</c> (spécification
/// XDG Autostart, suivie par KDE, GNOME et les autres). L'état se lit sur le fichier lui-même,
/// jamais sur une valeur miroir dans la config (même règle que le registre sous Windows).
/// </summary>
public sealed class XdgAutostart : IAutostart
{
    private readonly string _path;
    private readonly Func<string?> _executable;

    public XdgAutostart()
        : this(DefaultPath(), CurrentExecutable)
    {
    }

    internal XdgAutostart(string path, Func<string?> executable)
    {
        _path = path;
        _executable = executable;
    }

    public bool IsEnabled() => File.Exists(_path);

    public void SetEnabled(bool enable)
    {
        if (!enable)
        {
            File.Delete(_path); // sans effet si absent
            return;
        }

        string exe = _executable()
            ?? throw new InvalidOperationException("Cannot determine the Muralis executable path.");
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, DesktopEntry(exe));
    }

    internal static string DesktopEntry(string executable) =>
        $"""
        [Desktop Entry]
        Type=Application
        Name=Muralis
        Comment=Multi-monitor wallpaper manager
        Exec={QuoteExec(executable)} --minimized
        Icon=muralis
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

    /// <summary>Une AppImage s'exécute depuis un montage temporaire : son vrai chemin est dans
    /// <c>APPIMAGE</c>.</summary>
    private static string? CurrentExecutable() =>
        Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } appImage ? appImage : Environment.ProcessPath;
}
