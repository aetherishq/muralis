using System.Windows.Media.Imaging;

namespace Muralis.Services;

/// <summary>Miniatures WPF : <see cref="BitmapImage"/> décodée à largeur réduite, chargée
/// en entier (fichier libéré aussitôt) puis gelée, donc utilisable depuis l'UI thread
/// quel que soit le thread de décodage.</summary>
public sealed class WpfThumbnailLoader : IThumbnailLoader
{
    public object? Load(string path, int decodeWidth)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = decodeWidth;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception)
        {
            return null; // Image illisible : pas d'aperçu, sans casser l'UI.
        }
    }
}
