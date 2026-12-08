using System.Text.Json;

namespace Muralis.Linux;

/// <summary>Une sortie vidéo active vue par KScreen. Position en coordonnées logiques du
/// compositeur, taille en pixels physiques (rotation déjà appliquée).</summary>
internal sealed record KScreenOutput(string Connector, int X, int Y, int Width, int Height, double Scale);

/// <summary>Lecture de la sortie de <c>kscreen-doctor -j</c>.</summary>
internal static class KScreenOutputs
{
    /// <summary>Sorties connectées et actives ; les autres (port libre, écran éteint dans
    /// les réglages) sont ignorées.</summary>
    public static IReadOnlyList<KScreenOutput> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var outputs = new List<KScreenOutput>();
        if (!doc.RootElement.TryGetProperty("outputs", out var list) || list.ValueKind != JsonValueKind.Array)
            return outputs;

        foreach (var o in list.EnumerateArray())
        {
            if (!Flag(o, "connected") || !Flag(o, "enabled"))
                continue;
            if (!o.TryGetProperty("name", out var name) || name.GetString() is not { Length: > 0 } connector)
                continue;
            if (!o.TryGetProperty("pos", out var pos) || !o.TryGetProperty("size", out var size))
                continue;

            int width = size.GetProperty("width").GetInt32();
            int height = size.GetProperty("height").GetInt32();
            if (width <= 0 || height <= 0)
                continue;

            double scale = o.TryGetProperty("scale", out var s) && s.TryGetDouble(out double value) && value > 0 ? value : 1;
            outputs.Add(new KScreenOutput(connector, pos.GetProperty("x").GetInt32(), pos.GetProperty("y").GetInt32(), width, height, scale));
        }
        return outputs;
    }

    private static bool Flag(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
