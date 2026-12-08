using Muralis.Linux;
using Muralis.Models;
using Muralis.Services;
using SkiaSharp;

namespace Muralis.Linux.Tests;

public sealed class SkiaImageComposerTests : IDisposable
{
    private static readonly SKColor Red = new(220, 30, 30);
    private static readonly SKColor Black = SKColors.Black;

    private readonly string _dir = Directory.CreateTempSubdirectory("muralis-skia-").FullName;
    private readonly SkiaImageComposer _composer;

    public SkiaImageComposerTests() => _composer = new SkiaImageComposer(new ConfigService(_dir));

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>Image source unie, ou damier de deux couleurs par moitié gauche/droite.</summary>
    private string Source(int width, int height, SKColor left, SKColor? right = null, string name = "source.png")
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(left);
            if (right is { } color)
            {
                using var paint = new SKPaint { Color = color };
                canvas.DrawRect(width / 2f, 0, width / 2f, height, paint);
            }
        }
        string path = Path.Combine(_dir, name);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private static SKBitmap Load(string path) => SKBitmap.Decode(path);

    [Fact]
    public void Fit_KeepsTheWholeImageWithBlackBands()
    {
        // 400×200 dans un écran portrait 200×400 : image réduite à 200×100, centrée.
        using var result = Load(_composer.Compose(Source(400, 200, Red), 200, 400, DesktopWallpaperPosition.Fit));

        Assert.Equal((200, 400), (result.Width, result.Height));
        Assert.Equal(Black, result.GetPixel(100, 10));
        Assert.Equal(Black, result.GetPixel(100, 140));
        Assert.Equal(Red, result.GetPixel(5, 200));
        Assert.Equal(Red, result.GetPixel(195, 200));
        Assert.Equal(Black, result.GetPixel(100, 260));
        Assert.Equal(Black, result.GetPixel(100, 390));
    }

    [Fact]
    public void Fill_CoversTheScreenAndCropsTheOverflow()
    {
        // Moitié gauche rouge, moitié droite bleue : à 800×400 centré, il reste le milieu.
        using var result = Load(_composer.Compose(Source(400, 200, Red, SKColors.Blue), 200, 400, DesktopWallpaperPosition.Fill));

        Assert.Equal(Red, result.GetPixel(10, 0));
        Assert.Equal(Red, result.GetPixel(90, 399));
        Assert.Equal(SKColors.Blue, result.GetPixel(110, 0));
        Assert.Equal(SKColors.Blue, result.GetPixel(190, 399));
    }

    [Fact]
    public void Stretch_FillsTheScreenByDeforming()
    {
        using var result = Load(_composer.Compose(Source(400, 200, Red, SKColors.Blue), 200, 400, DesktopWallpaperPosition.Stretch));

        Assert.Equal(Red, result.GetPixel(0, 0));
        Assert.Equal(Red, result.GetPixel(90, 399));
        Assert.Equal(SKColors.Blue, result.GetPixel(199, 0));
        Assert.Equal(SKColors.Blue, result.GetPixel(110, 399));
    }

    [Fact]
    public void Center_KeepsTheOriginalSize()
    {
        using var small = Load(_composer.Compose(Source(100, 100, Red), 300, 300, DesktopWallpaperPosition.Center));
        Assert.Equal(Black, small.GetPixel(50, 150));
        Assert.Equal(Red, small.GetPixel(105, 105));
        Assert.Equal(Red, small.GetPixel(195, 195));
        Assert.Equal(Black, small.GetPixel(250, 150));

        using var large = Load(_composer.Compose(Source(400, 400, Red, name: "large.png"), 300, 300, DesktopWallpaperPosition.Center));
        Assert.Equal(Red, large.GetPixel(0, 0));
        Assert.Equal(Red, large.GetPixel(299, 299));
    }

    [Fact]
    public void Tile_RepeatsTheImageFromTheTopLeftCorner()
    {
        using var result = Load(_composer.Compose(Source(100, 50, Red, SKColors.Blue), 250, 120, DesktopWallpaperPosition.Tile));

        Assert.Equal(Red, result.GetPixel(10, 10));
        Assert.Equal(SKColors.Blue, result.GetPixel(60, 10));
        Assert.Equal(Red, result.GetPixel(110, 60));
        Assert.Equal(SKColors.Blue, result.GetPixel(160, 110));
        Assert.Equal(Red, result.GetPixel(240, 110));
    }

    [Fact]
    public void SameRequest_IsServedFromTheCache()
    {
        string source = Source(400, 200, Red);
        string first = _composer.Compose(source, 200, 400, DesktopWallpaperPosition.Fit);
        File.SetLastWriteTimeUtc(first, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        string second = _composer.Compose(source, 200, 400, DesktopWallpaperPosition.Fit);
        string otherMode = _composer.Compose(source, 200, 400, DesktopWallpaperPosition.Fill);

        Assert.Equal(first, second);
        Assert.NotEqual(first, otherMode);
        // Resservi et « touché » : il redevient jeune pour l'éviction du cache.
        Assert.True(File.GetLastWriteTimeUtc(first) > DateTime.UtcNow.AddMinutes(-1));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(first)!, "*.tmp"));
    }

    [Fact]
    public async Task UndecodableImage_ThrowsInvalidData()
    {
        string path = Path.Combine(_dir, "broken.jpg");
        File.WriteAllText(path, "this is not an image");

        await Assert.ThrowsAsync<InvalidDataException>(
            () => _composer.ComposeAsync(path, 200, 200, DesktopWallpaperPosition.Fill));
        Assert.False(Directory.Exists(Path.Combine(_dir, "composed")) && Directory.GetFiles(Path.Combine(_dir, "composed")).Length > 0);
    }
}
