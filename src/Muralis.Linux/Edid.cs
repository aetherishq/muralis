namespace Muralis.Linux;

/// <summary>
/// Identité matérielle d'un écran lue dans son EDID (<c>/sys/class/drm/*/edid</c>) :
/// fabricant (3 lettres PNP), code produit, numéro de série. C'est l'équivalent Linux de
/// l'identifiant matériel du device path Windows.
/// </summary>
internal readonly record struct EdidIdentity(string Manufacturer, ushort Product, uint Serial)
{
    private static ReadOnlySpan<byte> Header => [0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00];

    /// <summary>Modèle, ex. <c>FUS0852</c> (même forme que sous Windows : <c>DELA0B5</c>).</summary>
    public string HardwareId => $"{Manufacturer}{Product:X4}";

    /// <summary>Null si le bloc n'est pas un EDID (vide, tronqué, en-tête invalide).</summary>
    public static EdidIdentity? Parse(ReadOnlySpan<byte> edid)
    {
        if (edid.Length < 16 || !edid[..8].SequenceEqual(Header))
            return null;

        // Fabricant : 3 lettres sur 5 bits chacune (1 = 'A'), big-endian sur 2 octets.
        int packed = (edid[8] << 8) | edid[9];
        Span<char> letters = stackalloc char[3];
        for (int i = 0; i < 3; i++)
        {
            int code = (packed >> (10 - 5 * i)) & 0x1F;
            if (code is < 1 or > 26)
                return null;
            letters[i] = (char)('A' + code - 1);
        }

        ushort product = (ushort)(edid[10] | (edid[11] << 8));
        uint serial = (uint)(edid[12] | (edid[13] << 8) | (edid[14] << 16) | (edid[15] << 24));
        return new EdidIdentity(new string(letters), product, serial);
    }
}
