using Muralis.Linux;
using Muralis.Services;

namespace Muralis.Desktop;

/// <summary>Choix du backend de bureau au lancement (un <see cref="IDesktopBackend"/> par
/// bureau, voir AGENTS.md « Portage Linux »).</summary>
internal static class DesktopEnvironment
{
    /// <summary>Bureaux reconnus dans <c>XDG_CURRENT_DESKTOP</c> (liste séparée par « : »).</summary>
    internal static bool IsKde(string? xdgCurrentDesktop) =>
        (xdgCurrentDesktop ?? string.Empty)
            .Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(d => string.Equals(d, "KDE", StringComparison.OrdinalIgnoreCase));

    /// <summary>Backend du bureau courant, ou null si aucun n'est encore pris en charge.</summary>
    public static IDesktopBackend? CreateBackend()
    {
        if (OperatingSystem.IsLinux() && IsKde(Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")))
            return new KdeDesktopBackend();
        return null;
    }
}
