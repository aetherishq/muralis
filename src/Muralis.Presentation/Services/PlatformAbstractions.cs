namespace Muralis.Services;

/// <summary>Dialogues de sélection de fichier et de dossier. Asynchrones : c'est le seul
/// modèle offert par Avalonia ; l'implémentation WPF rend une tâche déjà terminée.</summary>
public interface IFileDialogs
{
    /// <summary>Choix d'une image ; null si l'utilisateur annule.</summary>
    Task<string?> PickImageFileAsync(string title);

    /// <summary>Choix d'un dossier ; null si l'utilisateur annule.</summary>
    Task<string?> PickFolderAsync(string title);
}

/// <summary>
/// Décodage des miniatures affichées par les ViewModels (fond actuel d'un écran, aperçu d'un
/// dossier). Appelé hors de l'UI thread : l'objet rendu doit être utilisable depuis
/// n'importe quel thread (image gelée sous WPF, <c>Bitmap</c> sous Avalonia). Le type est
/// celui que la vue de la plateforme sait afficher, d'où <see cref="object"/>.
/// </summary>
public interface IThumbnailLoader
{
    /// <summary>Miniature de <paramref name="path"/> réduite à <paramref name="decodeWidth"/>
    /// pixels de large ; null si le fichier est absent ou illisible (jamais d'exception).</summary>
    object? Load(string path, int decodeWidth);
}

/// <summary>Démarrage automatique de l'app à l'ouverture de session (registre Run sous
/// Windows, <c>~/.config/autostart</c> sous Linux). L'état est toujours relu de la
/// plateforme, jamais mis en miroir dans config.json.</summary>
public interface IAutostart
{
    bool IsEnabled();

    void SetEnabled(bool enable);
}
