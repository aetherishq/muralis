using Muralis.Models;

namespace Muralis.Services;

/// <summary>Géométrie des modes d'affichage, commune à tous les compositeurs d'images
/// (WPF sous Windows, Skia sous Linux).</summary>
public static class WallpaperLayout
{
    /// <summary>
    /// Rectangle de destination d'une image <paramref name="sw"/>×<paramref name="sh"/> sur un
    /// écran <paramref name="tw"/>×<paramref name="th"/> : Stretch déforme au cadre, Fit tient
    /// entièrement (bandes noires), Fill couvre entièrement (débord découpé), Center à
    /// l'échelle 1. Toujours centré. (Tile est un pavage, hors de cette géométrie.)
    /// </summary>
    public static (double X, double Y, double Width, double Height) ComputeDestRect(
        double sw, double sh, double tw, double th, DesktopWallpaperPosition mode)
    {
        if (mode == DesktopWallpaperPosition.Stretch)
            return (0, 0, tw, th);

        double scale = mode switch
        {
            DesktopWallpaperPosition.Fit => Math.Min(tw / sw, th / sh),
            DesktopWallpaperPosition.Fill => Math.Max(tw / sw, th / sh),
            _ => 1.0,
        };
        double w = sw * scale;
        double h = sh * scale;
        return ((tw - w) / 2.0, (th - h) / 2.0, w, h);
    }
}
