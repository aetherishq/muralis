using Avalonia.Media.Imaging;
using Muralis.Services;

namespace Muralis.Desktop.Services;

/// <summary>Miniatures décodées à la largeur demandée : un <see cref="Bitmap"/> Avalonia,
/// utilisable depuis n'importe quel thread.</summary>
internal sealed class AvaloniaThumbnailLoader : IThumbnailLoader
{
    public object? Load(string path, int decodeWidth)
    {
        try
        {
            if (!File.Exists(path))
                return null;
            using var stream = File.OpenRead(path);
            return Bitmap.DecodeToWidth(stream, decodeWidth, BitmapInterpolationMode.MediumQuality);
        }
        catch (Exception)
        {
            return null; // fichier illisible ou format inconnu : pas de miniature
        }
    }
}
