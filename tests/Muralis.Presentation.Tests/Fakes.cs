using Muralis.Services;

namespace Muralis.Presentation.Tests;

/// <summary>Dialogues qui rendent la réponse préparée (null = annulé) et notent les titres.</summary>
internal sealed class FakeFileDialogs : IFileDialogs
{
    public string? NextFile { get; set; }

    public string? NextFolder { get; set; }

    public List<string> Titles { get; } = [];

    public Task<string?> PickImageFileAsync(string title)
    {
        Titles.Add(title);
        return Task.FromResult(NextFile);
    }

    public Task<string?> PickFolderAsync(string title)
    {
        Titles.Add(title);
        return Task.FromResult(NextFolder);
    }
}

/// <summary>« Miniature » = le chemin du fichier : assez pour vérifier ce qui est affiché.</summary>
internal sealed class FakeThumbnailLoader : IThumbnailLoader
{
    public object? Load(string path, int decodeWidth) => path;
}

internal sealed class FakeAutostart : IAutostart
{
    public bool Enabled { get; set; }

    public bool IsEnabled() => Enabled;

    public void SetEnabled(bool enable) => Enabled = enable;
}

/// <summary>« Chiffrement » réversible et visible, pour vérifier ce qui est persisté.</summary>
internal sealed class FakeSecretProtector : ISecretProtector
{
    public string Protect(string plain) => "enc:" + plain;

    public string? Unprotect(string blob) => blob.StartsWith("enc:", StringComparison.Ordinal) ? blob[4..] : null;
}
