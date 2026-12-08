using System.Globalization;

namespace Muralis.Linux;

/// <summary>Un écran vu par plasmashell : son index (instable : il suit la priorité des
/// écrans) et sa position logique, qui sert à le rapprocher d'une sortie KScreen.</summary>
internal readonly record struct PlasmaScreen(uint Index, int X, int Y);

internal static class PlasmaScreens
{
    /// <summary>Script exécuté par <c>org.kde.PlasmaShell.evaluateScript</c> : une ligne
    /// <c>index|x|y</c> par bureau. Lecture seule.</summary>
    public const string ListScript =
        "desktops().forEach(function(d){var g=screenGeometry(d.screen);" +
        "print(d.screen+'|'+g.x+'|'+g.y+'\\n');});";

    /// <summary>Les bureaux d'activités inactives (écran -1) et les doublons sont ignorés.</summary>
    public static IReadOnlyList<PlasmaScreen> Parse(string scriptOutput)
    {
        var screens = new List<PlasmaScreen>();
        foreach (string line in scriptOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = line.Split('|');
            if (parts.Length != 3
                || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
                || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
                || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y)
                || index < 0
                || screens.Any(s => s.Index == index))
            {
                continue;
            }
            screens.Add(new PlasmaScreen((uint)index, x, y));
        }
        return screens;
    }
}
