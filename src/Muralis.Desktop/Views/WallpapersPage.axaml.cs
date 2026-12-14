using Avalonia;
using Avalonia.Controls;
using Muralis.ViewModels;

namespace Muralis.Desktop.Views;

/// <summary>Page « Fonds d'écran » : configuration des cibles (par écran ou unifiée).</summary>
public partial class WallpapersPage : UserControl
{
    public WallpapersPage() => InitializeComponent();

    /// <summary>ViewModel retenu à l'affichage : au détachement, le DataContext hérité est
    /// déjà retombé.</summary>
    private SettingsViewModel? _shownFor;

    // Le ViewModel ne rafraîchit les miniatures après une pose que si la page est affichée.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _shownFor = DataContext as SettingsViewModel;
        if (_shownFor is not null)
            _shownFor.IsWallpapersPageActive = true;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_shownFor is not null)
            _shownFor.IsWallpapersPageActive = false;
        _shownFor = null;
    }
}
