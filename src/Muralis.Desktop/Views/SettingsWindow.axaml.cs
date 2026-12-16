using Avalonia.Controls;
using FluentAvalonia.UI.Controls;
using Muralis.ViewModels;

namespace Muralis.Desktop.Views;

/// <summary>
/// Fenêtre de paramètres : coquille NavigationView hébergeant les trois pages. Ne se ferme
/// pas sur le bouton X : elle se masque, l'app continue de vivre dans le tray.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly Func<bool> _mayClose;
    private readonly Dictionary<string, Control> _pages;

    /// <summary>Constructeur du previewer XAML.</summary>
    public SettingsWindow()
        : this(null!, () => true)
    {
    }

    /// <param name="mayClose">Vrai quand la fermeture est réelle (« Quitter », changement de
    /// langue) plutôt qu'un simple masquage.</param>
    public SettingsWindow(SettingsViewModel viewModel, Func<bool> mayClose)
    {
        InitializeComponent();
        DataContext = viewModel;
        _mayClose = mayClose;
        // Instances conservées : on retrouve l'état d'une page (cards dépliées, saisie) en y revenant.
        _pages = new()
        {
            ["wallpapers"] = new WallpapersPage(),
            ["sources"] = new SourcesPage(),
            ["settings"] = new AppSettingsPage(),
        };

        Navigation.SelectionChanged += OnSelectionChanged;
        Navigation.SelectedItem = Navigation.MenuItems.OfType<FANavigationViewItem>().First();
    }

    private void OnSelectionChanged(object? sender, FANavigationViewSelectionChangedEventArgs e)
    {
        if (e.SelectedItem is FANavigationViewItem { Tag: string tag } && _pages.TryGetValue(tag, out var page))
            PageHost.Content = page;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (HidesInsteadOfClosing(e.CloseReason, _mayClose()))
        {
            // Bouton X : masquer, l'app reste dans le tray.
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    /// <summary>
    /// Seul le bouton X masque la fenêtre. Une fin de session (<see cref="WindowCloseReason.OSShutdown"/>)
    /// ou un arrêt de l'app doit la laisser se fermer : une fenêtre masquée compte encore parmi
    /// les fenêtres ouvertes, et Avalonia annulerait alors le logout demandé par le gestionnaire
    /// de session (XSMP).
    /// </summary>
    internal static bool HidesInsteadOfClosing(WindowCloseReason reason, bool mayClose) =>
        !mayClose && reason == WindowCloseReason.WindowClosing;
}
