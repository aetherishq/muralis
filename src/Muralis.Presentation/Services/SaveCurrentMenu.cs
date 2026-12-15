using Muralis.Models;
using Muralis.Resources;

namespace Muralis.Services;

/// <summary>
/// Sous-menu tray « Enregistrer le fond actuel », commun aux apps WPF et Avalonia : une
/// entrée par écran affichant une image web (« Tous les écrans » pour la cible unifiée),
/// et le résultat à notifier (cliquer la notification ouvre le dossier sur le fichier, #79).
/// </summary>
public static class SaveCurrentMenu
{
    public sealed record Entry(string DeviceId, string Label);

    /// <summary>Message à notifier, et fichier à montrer au clic (null : rien d'enregistré).</summary>
    public sealed record Result(string Message, string? SavedFile);

    public static IReadOnlyList<Entry> Entries(
        IReadOnlyList<(string DeviceId, string Path)> webImages, IReadOnlyList<MonitorInfo> monitors)
    {
        var entries = new List<Entry>(webImages.Count);
        foreach (var (deviceId, _) in webImages)
        {
            int index = -1;
            for (int i = 0; i < monitors.Count; i++)
            {
                if (monitors[i].DeviceId == deviceId)
                {
                    index = i;
                    break;
                }
            }

            entries.Add(new Entry(deviceId, deviceId.Length == 0 || index < 0
                ? Strings.Screen_AllScreens
                : string.Format(Strings.Screen_LabelFormat, index + 1)));
        }
        return entries;
    }

    /// <summary>Enregistre le fond web d'un écran ; renvoie le résultat à notifier.</summary>
    public static Result Save(ImageSaveService service, string deviceId)
    {
        try
        {
            return service.SaveCurrent(deviceId) switch
            {
                (SaveOutcome.Saved, var name, var path) => new(string.Format(Strings.Status_ImageSavedFormat, name), path),
                (SaveOutcome.AlreadySaved, var name, var path) => new(string.Format(Strings.Status_ImageAlreadySavedFormat, name), path),
                _ => new(Strings.Status_NothingToSave, null),
            };
        }
        catch (Exception ex)
        {
            Log.Warn($"Save current wallpaper failed (screen '{deviceId}')", ex);
            return new(string.Format(Strings.Status_FailedFormat, ex.Message), null);
        }
    }
}
