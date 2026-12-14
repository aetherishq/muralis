using Avalonia;
using Avalonia.Controls;
using Muralis.ViewModels;

namespace Muralis.Desktop.Views;

/// <summary>Page « Paramètres » : réglages de l'application.</summary>
public partial class AppSettingsPage : UserControl
{
    public AppSettingsPage() => InitializeComponent();

    /// <summary>Le démarrage auto peut changer hors de l'app (fichier autostart retiré à la
    /// main) : relu à chaque affichage de la page.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is SettingsViewModel vm)
            vm.AppSettings.Refresh();
    }
}
