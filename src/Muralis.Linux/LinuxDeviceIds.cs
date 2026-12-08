namespace Muralis.Linux;

/// <summary>
/// Identifiants stables des écrans sous Linux, à la forme attendue par
/// <c>ScreenMatcher.HardwareId</c> (<c>DISPLAY#&lt;modèle&gt;#&lt;instance&gt;</c>) :
/// <list type="bullet">
/// <item>EDID avec numéro de série : <c>DISPLAY#FUS0852#00001EEF</c> — suit l'écran quel
/// que soit le port ;</item>
/// <item>EDID sans série (dalles de portable) : <c>DISPLAY#CMN151B#eDP-1</c> — lié au
/// port, le rapprochement par modèle de <c>ScreenMatcher</c> couvre le changement de port ;</item>
/// <item>pas d'EDID lisible : <c>CONNECTOR#DP-7</c>.</item>
/// </list>
/// Deux écrans qui produiraient le même identifiant (même modèle, même série ou série
/// absente côté fabricant) retombent tous sur la forme liée au port.
/// </summary>
internal static class LinuxDeviceIds
{
    public static IReadOnlyList<string> For(IReadOnlyList<(string Connector, EdidIdentity? Edid)> screens)
    {
        var ids = screens.Select(s => Preferred(s.Connector, s.Edid)).ToList();
        var duplicated = ids.GroupBy(id => id).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        if (duplicated.Count == 0)
            return ids;

        return screens
            .Select((s, i) => duplicated.Contains(ids[i]) ? ByConnector(s.Connector, s.Edid) : ids[i])
            .ToList();
    }

    private static string Preferred(string connector, EdidIdentity? edid) =>
        edid is { Serial: not 0 } e ? $"DISPLAY#{e.HardwareId}#{e.Serial:X8}" : ByConnector(connector, edid);

    private static string ByConnector(string connector, EdidIdentity? edid) =>
        edid is { } e ? $"DISPLAY#{e.HardwareId}#{connector}" : $"CONNECTOR#{connector}";
}
