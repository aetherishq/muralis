using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Muralis.Models;
using Muralis.Services;
using SkiaSharp;

namespace Muralis.Linux;

/// <summary>
/// Compose une image source vers un PNG aux pixels exacts d'un écran, selon le mode
/// d'affichage (Fill/Fit/Stretch/Center/Tile), avec Skia. Même contrat et même rendu que le
/// compositeur WPF de Windows : fond noir derrière Fit/Center/Tile, image centrée, cache par
/// combinaison source/taille/mode dans <see cref="ConfigService.ComposedDirectory"/>.
/// Skia n'a pas d'affinité de thread : la composition tourne sur le pool.
/// </summary>
public sealed class SkiaImageComposer(ConfigService config) : IImageComposer
{
    public Task<string> ComposeAsync(string sourcePath, int targetWidth, int targetHeight, DesktopWallpaperPosition mode) =>
        Task.Run(() => Compose(sourcePath, targetWidth, targetHeight, mode));

    public string Compose(string sourcePath, int targetWidth, int targetHeight, DesktopWallpaperPosition mode)
    {
        Directory.CreateDirectory(config.ComposedDirectory);
        string outputPath = Path.Combine(
            config.ComposedDirectory,
            CacheKey(sourcePath, targetWidth, targetHeight, mode) + ".png");

        if (File.Exists(outputPath))
        {
            // « Touch » : les composés du cycle actif restent jeunes pour l'éviction du cache.
            try { File.SetLastWriteTimeUtc(outputPath, DateTime.UtcNow); }
            catch (Exception) { /* meilleur effort */ }
            return outputPath;
        }

        var stopwatch = Stopwatch.StartNew();
        using var source = Decode(sourcePath);
        using var surface = SKSurface.Create(new SKImageInfo(targetWidth, targetHeight, SKColorType.Rgba8888, SKAlphaType.Opaque))
            ?? throw new InvalidOperationException($"Could not create a {targetWidth}x{targetHeight} surface.");
        Render(surface.Canvas, source, targetWidth, targetHeight, mode);

        using var snapshot = surface.Snapshot();
        using var png = snapshot.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new InvalidOperationException($"Could not encode '{sourcePath}' as PNG.");
        SaveAtomically(png, outputPath);

        Log.Info($"Composed {targetWidth}x{targetHeight} ({mode}) in {stopwatch.ElapsedMilliseconds} ms: '{Path.GetFileName(sourcePath)}'");
        return outputPath;
    }

    /// <summary>Décodage strict : contrat d'<see cref="IImageComposer"/>, une image
    /// indécodable (format inconnu, fichier tronqué) lève <see cref="InvalidDataException"/>.</summary>
    private static SKImage Decode(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var data = SKData.Create(stream);
        return (data is null ? null : SKImage.FromEncodedData(data)?.ToRasterImage(ensurePixelData: true))
            ?? throw new InvalidDataException($"Undecodable image '{path}'.");
    }

    private static void Render(SKCanvas canvas, SKImage source, int tw, int th, DesktopWallpaperPosition mode)
    {
        // Fond noir : visible en Fit (bandes), Center et Tile (bords non couverts).
        canvas.Clear(SKColors.Black);

        if (mode == DesktopWallpaperPosition.Tile)
        {
            using var shader = source.ToShader(SKShaderTileMode.Repeat, SKShaderTileMode.Repeat);
            using var paint = new SKPaint { Shader = shader };
            canvas.DrawRect(0, 0, tw, th, paint);
            return;
        }

        // Fill et Center débordent : le canevas découpe au cadre de l'écran.
        var (x, y, w, h) = WallpaperLayout.ComputeDestRect(source.Width, source.Height, tw, th, mode);
        var dest = SKRect.Create((float)x, (float)y, (float)w, (float)h);
        // Mipmaps : réduction nette d'une grande photo ; bilinéaire à l'agrandissement.
        canvas.DrawImage(source, dest, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
    }

    /// <summary>Un kill en pleine écriture ne doit jamais laisser un PNG partiel que le
    /// cache resservirait indéfiniment.</summary>
    private static void SaveAtomically(SKData png, string path)
    {
        string tmp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                png.SaveTo(stream);
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            try { File.Delete(tmp); } catch (Exception) { /* déjà déplacé ou verrouillé */ }
        }
    }

    private static string CacheKey(string sourcePath, int tw, int th, DesktopWallpaperPosition mode)
    {
        long stamp = 0;
        try { stamp = File.GetLastWriteTimeUtc(sourcePath).Ticks; } catch (Exception) { /* source volatile */ }

        // Chemin tel quel : les systèmes de fichiers Linux distinguent la casse.
        string raw = $"skia1|{sourcePath}|{stamp}|{tw}x{th}|{mode}";
        return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(raw)));
    }
}
