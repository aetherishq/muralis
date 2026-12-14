using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Muralis.Resources;
using Muralis.Services;

namespace Muralis.Desktop.Services;

/// <summary>Dialogues de fichier via le <see cref="IStorageProvider"/> de la fenêtre de
/// paramètres (portail XDG sous Linux : sélecteur natif de KDE ou GNOME).</summary>
internal sealed class AvaloniaFileDialogs(Func<TopLevel?> owner) : IFileDialogs
{
    private static readonly FilePickerFileType Images = new(Strings.Dialog_ImagesFilter)
    {
        Patterns = ["*.jpg", "*.jpeg", "*.png", "*.bmp", "*.gif", "*.webp", "*.tif", "*.tiff"],
        MimeTypes = ["image/*"],
    };

    public async Task<string?> PickImageFileAsync(string title)
    {
        if (owner()?.StorageProvider is not { CanOpen: true } storage)
            return null;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [Images],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        if (owner()?.StorageProvider is not { CanPickFolder: true } storage)
            return null;
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
        });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }
}
