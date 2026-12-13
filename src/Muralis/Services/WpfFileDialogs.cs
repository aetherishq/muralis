using Microsoft.Win32;
using Muralis.Resources;

namespace Muralis.Services;

/// <summary>Dialogues de fichier et de dossier natifs de Windows (modaux, donc synchrones :
/// la tâche rendue est déjà terminée).</summary>
public sealed class WpfFileDialogs : IFileDialogs
{
    public Task<string?> PickImageFileAsync(string title)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = $"{Strings.Dialog_ImagesFilter}|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp|{Strings.Dialog_AllFilesFilter}|*.*",
            CheckFileExists = true,
        };
        return Task.FromResult(dialog.ShowDialog() == true ? dialog.FileName : null);
    }

    public Task<string?> PickFolderAsync(string title)
    {
        var dialog = new OpenFolderDialog { Title = title };
        return Task.FromResult(dialog.ShowDialog() == true ? dialog.FolderName : null);
    }
}
