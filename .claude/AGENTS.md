# AGENTS.md — Muralis

Gestionnaire de fonds d'écran multi-moniteurs pour Windows, en WPF/.NET.
Ce fichier cadre les décisions déjà prises pour que Claude Code n'ait pas à les redemander ou à les remettre en question sans raison.

## Résumé du projet

Muralis permet de configurer, écran par écran, un fond d'écran fixe, un slideshow local (répertoire), ou un slideshow depuis une source web (Bing, Wallhaven, ou toute source personnalisée), avec un mode d'affichage indépendant par écran (stretch/fit/fill/tile/center/span).

## Stack & décisions déjà tranchées (ne pas rediscuter sans raison forte)

- **.NET 10 (LTS), WPF** (pas WinUI 3) — choisi pour : packaging simple en single-file self-contained, aucun runtime externe à déployer, modèle "app tray sans fenêtre principale" natif, gros corpus de doc/exemples. .NET 10 est LTS jusqu'en novembre 2028 ; .NET 8 (utilisé un temps dans les brouillons de ce projet) sort de support en novembre 2026, ne pas partir dessus. `TargetFramework` du `.csproj` : `net10.0-windows`. **Portage Linux en cours (depuis V1.3)** : l'UI Linux se fait en **Avalonia** ; le WPF reste l'app Windows jusqu'à parité (voir « Portage Linux »).
- **WPF-UI** (lepoco/wpfui) pour le look Fluent (Mica, thèmes clair/sombre, contrôles style Windows 11) sans les contraintes MSIX/App SDK.
- **H.NotifyIcon** pour l'icône de tray (fork maintenu de Hardcodet.NotifyIcon.Wpf).
- **System.Text.Json** pour la config, stockée dans `%LocalAppData%\Muralis\config.json` — **Local, pas Roaming** : pas de sémantique de sync domaine nécessaire, et c'est aussi là que vivra le cache d'images de slideshow (fichiers potentiellement volumineux, jamais dans Roaming). LocalLow n'a pas lieu d'être ici : c'est réservé aux process à intégrité Windows réduite (sandbox type ancien IE Protected Mode), pas à une app WPF standard.
- **Inno Setup** pour l'installeur — un seul `.exe` de sortie. Pas de MSIX, pas de WiX sauf besoin futur explicite. Proposer les deux modes d'install via `PrivilegesRequiredOverridesAllowed=dialog` : "pour tout le monde" (Program Files, admin requis) ou "pour moi seulement" (`%LocalAppData%\Programs`, pas d'admin). Utiliser systématiquement les constantes `{autopf}` / `{autoprograms}` / `{autostartmenu}` dans le script `.iss`, jamais `{pf}` en dur, sinon le mode "moi seulement" plante en accès refusé.
- Pas de tâche planifiée pour le démarrage auto : une entrée registre `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` suffit et ne nécessite pas de droits admin.

## Architecture

### Application windowless / tray-first
L'app ne montre **jamais** de `MainWindow` au démarrage par défaut. Elle démarre dans le tray (icône + menu contextuel). La fenêtre de settings s'ouvre à la demande (double-clic tray ou item de menu) et se cache (pas se ferme) sur `Closing` pour éviter de tuer le process.

Lancement avec `--minimized` : ne montre rien, juste le tray. Sans argument (double-clic sur le raccourci) : ouvre directement les settings.

### Modèle de configuration par écran

```csharp
public class ScreenConfig
{
    public string DeviceId { get; set; }        // device path du moniteur, pas juste un index
    public WallpaperMode Mode { get; set; }     // Fixed | Slideshow
    public string SourceType { get; set; }      // "LocalFile" | "LocalFolder" | Id d'une WallpaperSourceConfig
    public string SourcePath { get; set; }      // chemin local (image fixe ou dossier de diaporama)
    public TimeSpan SlideshowInterval { get; set; }
    public bool Shuffle { get; set; }           // diaporama : ordre aléatoire (true) ou alphabétique
    public DesktopWallpaperPosition DisplayMode { get; set; } // voir mapping natif ci-dessous
}
```

Depuis la config V2, les sources web sont référencées par l'**`Id` de leur `WallpaperSourceConfig`** (jamais par nom — le nom est renommable). `"LocalFile"` (const `ScreenConfig.LocalFileSourceType`) désigne une image fixe locale, `"LocalFolder"` un diaporama de dossier local.

Toujours identifier les écrans par leur **device path** (via `IDesktopWallpaper.GetMonitorDevicePathAt`), jamais par un index d'écran — l'ordre peut changer entre deux sessions Windows (reconnexion, changement de résolution, etc.).

**Mode unifié** : `AppConfig.Unified` + `AppConfig.UnifiedConfig` appliquent une même `ScreenConfig` à tous les écrans (c'est aussi le seul mode où `span` a un sens). `Unified = false` : chaque écran a son entrée dans `AppConfig.Screens`.

La config est versionnée (`AppConfig.Version`, schéma courant = `AppConfig.CurrentVersion`, **3** à ce jour) ; `ConfigMigrations.Apply` tourne au démarrage avant toute lecture par les services/ViewModels — toute évolution de schéma passe par une migration, jamais par un breaking change silencieux.

### Interop natif — API Windows à utiliser en priorité

Utiliser `IDesktopWallpaper` (COM, dispo depuis Windows 8) plutôt que `SystemParametersInfo` — c'est l'API qui gère nativement le multi-écran et le mode d'affichage par moniteur.

Mapping direct avec les modes demandés en V1 :

| Spec V1  | `DESKTOP_WALLPAPER_POSITION` |
|----------|-------------------------------|
| stretch  | `DWPOS_STRETCH`               |
| fit      | `DWPOS_FIT`                    |
| fill     | `DWPOS_FILL`                   |
| tile     | `DWPOS_TILE`                    |
| center   | `DWPOS_CENTER`                  |
| span     | `DWPOS_SPAN`                    |

`span` traite tous les moniteurs comme une seule surface — le combiner avec un choix "séparé par écran" n'a pas de sens fonctionnel ; désactiver/masquer les autres réglages par écran dans l'UI quand `span` est sélectionné sur un écran.

### Abstraction des sources web

```csharp
public interface IWallpaperSource
{
    string Name { get; }
    Task<Uri> GetImageUrlAsync(CancellationToken ct);
}
```

Chaque source a un `SourceKind` : `Random` (chaque requête → image différente, proposée en **diaporama**) ou `Daily` (image du jour, ex. Bing, proposée dans la **card Image** en mode fixe — re-vérifiée en interne toutes les heures et re-posée uniquement si l'URL d'image change ; le cache web est nommé par hash d'URL).

Implémentation générique config-driven pour toute source qui renvoie du JSON avec une URL d'image dedans (évite de coder une classe par source). **Exception assumée (V1.2) : Wallhaven** — formulaire typé (`WallhavenSourceOptions` : tags stricts `+tag`, catégories, purity, adaptation auto à l'écran destinataire via `atleast`/`ratios` calculés à la requête), URL construite par `WallhavenUrlBuilder`, et récupération d'une **page de 24 résultats** piochée localement (cache mémoire par couple source/écran, ~1 h) pour respecter le quota API (~45 req/min) :

```csharp
// Les champs (Name, RequestUrl, ImageUrlJsonPath, ApiKeyHeader, ApiKey) vivent dans
// WallpaperSourceConfig (persistée) ; la source n'en est qu'une vue exécutable.
public class HttpJsonSource : IWallpaperSource
{
    public HttpJsonSource(HttpClient http, WallpaperSourceConfig config, string? apiKey = null);
    public string Name { get; }
    public Task<Uri> GetImageUrlAsync(CancellationToken ct);
}
```

L'utilisateur doit pouvoir ajouter une source custom (URL + JsonPath) sans recompilation, en plus des sources préconfigurées.

### Sources préconfigurées

**Isolation par profil : déjà acquise gratuitement.** `%LocalAppData%` est per-profil Windows par définition, donc `config.json` (et par extension les sources qu'un utilisateur a ajoutées) est automatiquement isolé d'un profil à l'autre, que l'app soit installée per-user ou pour tous les utilisateurs (voir section Build & packaging pour le choix du mode d'install). Pas besoin de fichier de config séparé ou de logique de catégorisation applicative pour ça.

Une seule liste de presets, proposés dans l'UI "Ajouter une source" (catalogue statique embarqué dans l'app, pas dans `config.json`). Catalogue final (V1.2) : **Bing** (image du jour, pas de clé) et **Wallhaven** (`purity` sfw/sketchy/nsfw, clé requise pour le NSFW). Tout le reste (boorus, Unsplash…) passe par la **source personnalisée** (URL + JsonPath + en-tête libre), sous la responsabilité de l'utilisateur — historique : Gelbooru/Rule34 retirés car auth `api_key/user_id` devenue obligatoire, Danbooru/e621 retirés au resserrage du catalogue, Unsplash jamais embarqué (EULA restrictive). Un preset peut être instancié plusieurs fois (identité = `Id`, pas le nom).

`config.json` d'un profil donné ne contient que les sources que **cet utilisateur** a choisi d'ajouter depuis ce catalogue (+ éventuelles sources custom). Rien d'autre à gérer côté code.

**Clés API** : jamais en clair sur disque. `AppConfig.ApiKeys` mappe `WallpaperSourceConfig.PresetId` → blob DPAPI base64 (chiffrement/déchiffrement via `ISecretProtector`, implémenté par `DpapiSecretProtector` avec une entropie propre à Muralis ; les blobs antérieurs sans entropie sont ré-chiffrés au démarrage) — une clé **partagée par toutes les instances d'un même preset**, saisie une fois dans Settings. Les sources personnalisées, elles, gardent leur clé **par instance** dans `WallpaperSourceConfig.ApiKey` (en clair dans config.json — limite assumée, sous la responsabilité de l'utilisateur).

### Démarrage avec Windows

```csharp
private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
private const string AppName = "Muralis";

public void SetEnabled(bool enable) // IAutostart
{
    using var key = Registry.CurrentUser.CreateSubKey(RunKey); // CreateSubKey, pas OpenSubKey (peut renvoyer null)
    if (enable)
    {
        string exePath = Process.GetCurrentProcess().MainModule?.FileName
            ?? Environment.ProcessPath
            ?? throw new InvalidOperationException(...);
        key.SetValue(AppName, $"\"{exePath}\" --minimized");
    }
    else
    {
        key.DeleteValue(AppName, throwOnMissingValue: false);
    }
}
```

Implémentation de référence : `src/Muralis/Services/StartupService.cs`, qui implémente `IAutostart` (abstraction du cœur) : les ViewModels ne voient que l'interface. Équivalent Linux : `XdgAutostart` (`~/.config/autostart/muralis.desktop`).

La checkbox "Start when Windows starts" dans les settings doit lire son état depuis le registre directement (`key.GetValue(AppName) != null`), jamais depuis une valeur miroir dans `config.json` — sinon désync possible si l'utilisateur modifie le registre à la main.

### Services transverses

- **`ImageSaveService`** — « Enregistrer le fond actuel » (tray ou sélecteur de moniteur) : copie l'image web affichée, avec son nom de fichier d'origine, vers `AppConfig.SaveDirectory` (null/vide = `Images\Muralis`). Depuis le tray, un clic sur la notification montre le fichier dans son dossier (#79) ; depuis le sélecteur, c'est un lien « Ouvrir le dossier » dans la barre d'état (callback `showInFolder` de `SettingsViewModel`). Sous Windows : `TrayBalloonTipClicked` de H.NotifyIcon, puis `explorer /select`. Sous Linux : action `default` de la notification D-Bus, puis `FileManager1.ShowItems`, avec `xdg-open` en repli.
- **`CacheMaintenanceService`** — entretien des caches d'images dans `%LocalAppData%\Muralis` : nettoyage des reliquats d'anciennes versions + plafonnement au démarrage, puis passe de plafond throttlée après chaque pose de fond (abonnée à `SlideshowService.WallpaperApplied`).

### Robustesse runtime (V1.2.3 → V1.3)

- **Config** (`ConfigService`) : écriture atomique avec copie `config.json.bak` ; un fichier illisible est mis de côté en `config.corrupt-<date>.json`, jamais écrasé ; une config d'une version de schéma **supérieure** à `CurrentVersion` (downgrade) n'est jamais réécrite.
- **Journal** (`Log`, statique) : `%LocalAppData%\Muralis\logs\muralis.log`, initialisé en premier dans `App.OnStartup` avec les gestionnaires d'exceptions globaux. Tout échec de fetch/pose y est tracé.
- **Plein écran** (#41) : `AppConfig.PauseDuringFullscreen` (vrai par défaut) + `FullscreenDetector` — les poses prévues attendent la sortie du plein écran (jeu, vidéo, présentation) ; les poses multi-écrans sont regroupées (`PoseBatcher`, `IDesktopBackend.ApplyPoses`).
- **Dock/undock** (#42) : changements d'écrans pris à chaud (debounce 2 s dans `App`). `ScreenMatcher` reprend la config d'un écran vu par un autre port via son identifiant matériel EDID ; un écran réellement inconnu branché en cours de session reçoit le fond Windows par défaut.
- **Mode d'affichage** : Fit par défaut pour un écran jamais configuré (`ScreenConfig.DisplayMode`). En mode par écran, le lien « Appliquer à tous les écrans » de la carte recopie le mode sur les autres écrans (action ponctuelle, pas d'état persisté), posé au prochain « Appliquer ».
- **Intervalle de diaporama** : borné par `ScreenConfig.MinSlideshowInterval` (5 s) et `MaxSlideshowInterval` (24 j) — toute UI de saisie doit respecter ces bornes.

## Fichiers de pilotage (`.claude/`)

- `DESIGN.md` — règles visuelles (voir ci-dessous).
- `review.md` — revue de code du 2026-11-17 ; tous les constats sont soldés (tableau de suivi en tête). Référence historique : ne pas re-signaler ces points.
- `plan-signpath.md` — plan de signature de code, **gelé** (voir Build & packaging).

## Design de l'UI

**Toute modification de XAML ou création de fenêtre/page doit respecter `.claude/DESIGN.md`** (règles Fluent 2 / WPF-UI : cards, espacements, typographie, patterns par page). Lire ce fichier avant tout travail visuel. En cas de pattern incertain, consulter les articles Microsoft Learn listés dans DESIGN.md via le MCP Microsoft Learn plutôt qu'improviser. Ne pas proposer de migration vers WinUI 3 : décision déjà tranchée (voir Stack), le niveau de finition visé est atteignable en WPF-UI.

## Conventions de code

- MVVM (CommunityToolkit.Mvvm pour `[ObservableProperty]` / `[RelayCommand]`, pas de framework MVVM plus lourd).
- Un `ScreenSettingsViewModel` par écran détecté, liste bindée dans la fenêtre de settings.
- Toute couche réseau (fetch de source web) doit être async, annulable (`CancellationToken`), et ne jamais bloquer l'UI thread — le slideshow tourne via `TimeProvider` (`RecurringTimer`) dont les ticks sont postés sur le `SynchronizationContext` de l'UI ; la composition d'image tourne sur un thread STA dédié ; seul l'appel `IDesktopWallpaper` reste sur l'UI thread.
- **Projets** (#52) : `src/Muralis.Core` (`net10.0`, **aucune dépendance Windows/WPF** — modèles, config, sources web, diaporama, cache, poses) et `src/Muralis` (app WPF : UI, et implémentations Windows des abstractions du cœur : `IDesktopBackend` → `WindowsDesktopBackend` (COM), `IImageComposer` → `WallpaperComposer` (WPF), `ISecretProtector` → `DpapiSecretProtector`). Le cœur ne produit aucun texte d'UI (ex. `FetchFailure` est traduit par `FetchFailureText`, dans `Muralis.Presentation`). Tout nouveau code sans dépendance Windows va dans le cœur ; la CI le construit et le teste sous Linux (`tests/Muralis.Core.Tests`), les tests WPF/Windows restent dans `tests/Muralis.Tests`. S'y ajoutent `src/Muralis.Linux` (`net10.0`, implémentations Linux, tests dans `tests/Muralis.Linux.Tests`) — voir « Portage Linux » — et `src/Muralis.Presentation` (voir ci-dessous).
- **Présentation partagée** : `src/Muralis.Presentation` (`net10.0`, sans dépendance d'UI) porte les ViewModels, `Strings.resx` et `FetchFailureText`, pour l'app WPF comme pour l'app Avalonia, ainsi que la logique de tray commune (`SaveCurrentMenu`). Ce qui touche à la plateforme arrive par `Services/PlatformAbstractions.cs` : `IFileDialogs` (asynchrone, modèle imposé par Avalonia), `IThumbnailLoader` (miniatures décodées hors UI thread, typées `object` : l'image que la vue sait afficher, gelée sous WPF) ; `IAutostart`, sans dépendance d'UI, est dans le cœur ; le thème et la langue passent par des callbacks fournis par l'app. Implémentations WPF : `WpfFileDialogs`, `WpfThumbnailLoader`, `StartupService`. Aucun `using System.Windows` dans ce projet ; ses tests tournent sous Linux (`tests/Muralis.Presentation.Tests`, plateforme simulée). Dans le XAML WPF, les namespaces `res`/`vm` portent `;assembly=Muralis.Presentation`.
- Pas de dépendance à un framework DI lourd pour une V1 aussi petite — injection manuelle simple dans `App.xaml.cs` suffit.

## Localisation (depuis V1.1)

L'UI est multilingue : `src/Muralis.Presentation/Resources/Strings.resx` (**anglais = langue neutre**) + `Strings.fr.resx`. **Toute nouvelle chaîne visible passe par ces deux fichiers** — jamais de littéral UI en dur (XAML : `{x:Static res:Strings.Clé}` ; C# : `Strings.Clé` / `string.Format(Strings.CléFormat, …)`), puis régénérer l'accessor avec `tools\gen-strings.ps1`. La langue (`AppConfig.Language`, null = Windows) s'applique **avant** toute construction d'UI ; un changement à chaud reconstruit fenêtre + tray + ViewModels (`App.ApplyLanguage`). Ne jamais traduire les identités persistées : `SourceType` (« LocalFolder »), noms des sources/presets.

## Documentation publique (depuis V1.2.1)

Le repo a un `README.md` (anglais) avec captures (`assets/screenshots/`) et une licence **GPL-3.0** (`LICENSE`). **Toute feature visible utilisateur doit être reflétée dans README.md** (section Features, captures si le visuel change significativement). **Les notes de release GitHub sont rédigées en anglais** (cohérence avec le README ; l'installeur, lui, reste bilingue).

## Portage Linux (en cours, depuis V1.3)

Décisions tranchées (2026-12) — ne pas rediscuter sans raison forte :

- **UI : Avalonia** (12.x), construite comme app **multiplateforme** dès le départ, pas comme « l'app Linux ». Le WPF reste l'app Windows livrée tant que l'app Avalonia n'est pas à parité ; la bascule de Windows sur Avalonia se décidera sur pièce (rendu Windows 11 à valider). Les ViewModels et `Strings.resx` sont dans le projet partagé `Muralis.Presentation` (voir Conventions de code).
- **Pas de mécanisme indépendant du bureau** : aucune API Linux commune ne pose un fond par écran (le portail XDG `org.freedesktop.portal.Wallpaper` ne prend qu'une image pour tous les écrans). L'indépendance est au niveau de l'architecture : un `IDesktopBackend` par bureau, choisi au lancement selon `XDG_CURRENT_DESKTOP`. Ordre : **KDE Plasma 6 d'abord**, GNOME ensuite (image unique « spanned » composée), portail XDG en repli (mode unifié seulement).
- **`src/Muralis.Linux`** (`net10.0`, sans UI) :
  - `KdeDesktopBackend` — `org.kde.PlasmaShell` en D-Bus (`setWallpaper` / `wallpaper` par écran, via `Tmds.DBus.Protocol`). Écrans énumérés par `kscreen-doctor -j`, rapprochés de l'index Plasma **par position** (l'index Plasma suit la priorité des écrans : jamais une clé).
  - **Identité d'écran = EDID** (`/sys/class/drm/*/edid`), au format compris par `ScreenMatcher` : `DISPLAY#<modèle>#<série>` (suit l'écran quel que soit le port), `DISPLAY#<modèle>#<connecteur>` si l'EDID n'a pas de série ou en cas de doublon, `CONNECTOR#<connecteur>` sans EDID.
  - `MonitorInfo.Bounds` : origine en coordonnées logiques du compositeur, **taille en pixels physiques** (un écran 1920×1080 à 110 % se compose en 1920×1080).
  - `SkiaImageComposer` — même contrat et même rendu que le compositeur WPF ; la géométrie des modes est partagée dans le cœur (`WallpaperLayout`). SkiaSharp est **calé sur la version qu'embarque Avalonia** (3.119.4 pour Avalonia 12.2) : ne pas le monter seul.
- **Écarts fonctionnels assumés sous Linux** :
  - **Pas de span sur KDE** (pas d'équivalent natif) : le backend refuse la pose, l'UI masquera l'option. Non prioritaire ; le mode qui compte est **fit**.
  - **Pas de pause en plein écran** : le gel qui la justifie est propre à Windows. L'app Linux ne passe pas de `shouldDefer` à `SlideshowService` et masque l'option ; `PauseDuringFullscreen` reste dans le schéma, ignoré.
- **`src/Muralis.Linux`, suite** : `SecretServiceProtector` (clés API dans le trousseau de session, KWallet/GNOME Keyring, via `secret-tool` ; la config ne garde que `secret-service:<id>`), `XdgAutostart`, `DisplayChangeWatcher` (sous Wayland, KScreen n'expose aucun signal D-Bus : sondage des connecteurs DRM toutes les 3 s + vérification complète chaque minute, l'app compare les dispositions après un debounce de 2 s), `DesktopNotifications` (`org.freedesktop.Notifications`).
- **`src/Muralis.Desktop`** (app Avalonia 12.2, exécutable `muralis`) : tray-first comme l'app WPF (menu : paramètres, image suivante, enregistrer le fond actuel, quitter ; clic sur l'icône = paramètres), diaporamas et reprise de config au démarrage, changements d'écrans à chaud, fenêtre de paramètres aux trois pages (mêmes ViewModels que le WPF), démarrage auto via `XdgAutostart`. Sans `--minimized`, ouvre les paramètres.
- **Contrôles : FluentAvalonia** (3.1, MIT, `FA*`) pour le rendu Windows 11 de DESIGN.md : `FASettingsExpander`/`FASettingsExpanderItem` tiennent lieu de `CardControl`/`CardExpander`, `FANavigationView` du pane gauche, `FASymbolIconSource` (Fluent System Icons, embarquées) des glyphes Segoe, styles typographiques en `Theme="{StaticResource BodyTextBlockStyle}"`. Barre de titre native (dessinée par le gestionnaire de fenêtres). Libellés qui nomment Windows : via `PlatformText` (variantes « Linux » de `Strings.resx`). Écarts visibles : pas de card « pause en plein écran », pas de span (`SettingsViewModel(..., supportsSpan: false)`).
- **Tests d'UI** : `tests/Muralis.Desktop.Tests` (Avalonia.Headless, xunit v3, rendu Skia réel, bureau simulé à la disposition d'arkham). `MURALIS_UI_SNAPSHOTS=<dossier> dotnet test tests/Muralis.Desktop.Tests` exporte chaque page en PNG : **c'est le moyen de vérifier un changement visuel**, sans ouvrir de fenêtre sur le bureau de l'utilisateur.
- **Test en réel (accord d'Alexis requis)** : piloter l'app sans souris par l'accessibilité (AT-SPI, `python3-gobject` : boutons, interrupteurs, sélection d'écran) et par D-Bus (`Activate` du StatusNotifierItem = clic sur l'icône, `com.canonical.dbusmenu Event` = entrées du menu tray). Limite : le changement de page n'est pas atteignable par AT-SPI (`FANavigationView` ignore la sélection d'accessibilité). Ne capturer la fenêtre active que si l'AT-SPI confirme que c'est Muralis ; remettre les fonds par défaut et supprimer la config de test après coup.
- **Accessibilité** : la page est hébergée **à côté** du `FANavigationView`, pas dans son `Content` (FluentAvalonia n'expose pas ce contenu à AT-SPI) ; tout contrôle sans libellé visible (interrupteur, liste d'une card) porte un `AutomationProperties.Name`. Backend choisi par `DesktopEnvironment` selon `XDG_CURRENT_DESKTOP` ; bureau non pris en charge → notification puis arrêt. Lancement en dev : `dotnet run --project src/Muralis.Desktop -- --minimized` (config dans `~/.local/share/Muralis`).
- **Distribution : AppImage** (`packaging/linux/build-appimage.sh` → `dist/Muralis-x.y.z-x86_64.AppImage`) : publication autonome non « single-file » (les `.so` Skia/HarfBuzz restent à côté de l'exécutable), `.desktop` et métadonnées AppStream sous l'identifiant `io.github.aetherishq.Muralis`, icône `muralis` (SVG de `assets/` + `packaging/linux/muralis.png` en 256 px, à régénérer depuis le SVG s'il change : `magick -background none -density 96 assets/muralis.svg -resize 256x256 -depth 8 packaging/linux/muralis.png`). `appimagetool` est téléchargé à une version figée et vérifié par SHA-256. `WM_CLASS` de la fenêtre = `muralis` (`StartupWMClass`). Flatpak éventuellement plus tard (son bac à sable bloque par défaut plasmashell et `kscreen-doctor` : permissions à déclarer).
- **Fin de session** (#83) : l'app tourne via XWayland et Avalonia l'enregistre auprès de ksmserver (XSMP). Au logout, Avalonia ferme toutes les fenêtres de l'app et **annule le logout s'il en reste une**, masquée comprise. La fenêtre de paramètres ne se masque donc que sur le bouton X (`WindowCloseReason.WindowClosing`) ; `App` arrête ses services sur `ShutdownRequested` (journal : « Exiting (session end) »).
- **Icône hors thème** : une AppImage n'installe rien dans le thème d'icônes, donc un `Icon=muralis` n'y trouverait rien (les outils d'intégration type AppImageLauncher renomment l'icône). `XdgAutostart` copie l'icône embarquée (`packaging/linux/muralis.png`, ressource de `Muralis.Linux`) dans `~/.local/share/Muralis/muralis.png` et la cite par chemin absolu ; repli sur `Icon=muralis` si l'écriture échoue.
- **Reste à faire** : backends GNOME/portail.

## Hors scope V1 (ne pas implémenter sans qu'on en discute)

- Mise à jour auto de l'app
- Association de type de fichier
- Wallpapers vidéo/animés
- Sync cloud de la config

## Environnement de dev

### Captures d'écran des itérations

Les captures de validation visuelle sont déposées dans `%UserProfile%\Pictures\Screenshots` (éventuellement un sous-dossier par sujet, ex. `muralis\`). Quand l'utilisateur dit « screenshot 3 » / « capture 3 », cela désigne le fichier `3.png` le plus récent de ce dossier — pas besoin qu'il re-précise le chemin.

**App Windows (WPF)** : terminal Windows natif (PowerShell 7+ recommandé, `cmd.exe` fonctionne aussi) — **pas WSL** pour l'exécuter ou la tester. WPF dépend d'API Win32/COM natives (`IDesktopWallpaper`, registre `HKCU`, rendu DirectX/PresentationCore) qui n'existent pas sous Linux. Inno Setup est également un outil Windows natif.

**Poste Linux** (Fedora : `sudo dnf install dotnet-sdk-10.0`) : `dotnet test Muralis.Linux.slnf` construit et teste tout ce qui tourne sous Linux (cœur, `Muralis.Linux`, `Muralis.Presentation`, l'app Avalonia `Muralis.Desktop` et ses tests d'UI hors écran). L'app WPF et ses tests s'y **compilent** aussi, sans pouvoir s'exécuter : `dotnet build src/Muralis/Muralis.csproj -p:EnableWindowsTargeting=true` — à faire après toute modification du cœur ou de la présentation, pour ne pas casser Windows à l'aveugle ; les tests Windows, eux, ne tournent qu'en CI. Tout nouveau projet constructible sous Linux s'ajoute à `Muralis.Linux.slnf`.

### Prérequis à installer avant de démarrer

```powershell
winget install Microsoft.DotNet.SDK.10
winget install Git.Git
```
Vérifier après réouverture du terminal : `dotnet --version` (doit afficher du `10.x`).

Éditeur : VS Code + extension "C# Dev Kit" suffit pour démarrer (Claude Code fait l'essentiel du code). Visual Studio Community + workload ".NET Desktop" seulement si le XAML à l'aveugle devient pénible (apporte designer visuel + Hot Reload). Inno Setup et Windows SDK : pas nécessaires avant la phase packaging.

## Build & packaging

- Build complet de l'installeur : `installer\build.ps1` (publish + ISCC, sortie dans `dist\`, non versionné). Inno Setup 6 : `winget install -e --id JRSoftware.InnoSetup` (ISCC dans `%LocalAppData%\Programs\Inno Setup 6`).
- Publish : `dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true`
- Installeur : script Inno Setup dans `/installer`, embarque le binaire self-contained.
  - `PrivilegesRequiredOverridesAllowed=dialog` pour laisser le choix "pour tout le monde" (Program Files, admin) vs "pour moi seulement" (`{localappdata}\Programs`, pas d'admin) — constantes `{autopf}` / `{autoprograms}` / `{autostartmenu}` obligatoires dans le script, jamais `{pf}` en dur.
  - Config toujours dans `{localappdata}\Muralis\config.json`, quel que soit le mode d'install choisi.
  - Crée le raccourci menu démarrer et propose la tâche optionnelle « lancer au démarrage » : l'installeur écrit **lui-même** la valeur `HKCU\...\Run` (section `[Registry]`, tâche `startup`, même clé/valeur que `StartupService` — garder les deux alignés). La langue choisie dans l'installeur amorce `AppConfig.Language` au premier lancement (`HKCU\Software\Muralis\PreferredLanguage`).
- **Release** : bumper la version aux **trois** endroits (`<Version>` de `src/Muralis/Muralis.csproj` et de `src/Muralis.Desktop/Muralis.Desktop.csproj`, `MyAppVersion` de `installer/Muralis.iss`), puis pousser un tag `vX.Y.Z` → `.github/workflows/release.yml` vérifie tag = `MyAppVersion`, construit l'installeur et crée une release GitHub **draft** (à publier à la main, notes en anglais). Ensuite : manifeste winget dans `tools/winget/` (voir son README).
- **Linux** : `packaging/linux/build-appimage.sh` (SDK .NET 10, `curl`) ; en release, le job `linux` vérifie tag = `<Version>` de `Muralis.Desktop.csproj` et joint l'AppImage à la même draft que l'installeur (un seul job `release` crée la draft).
- **CI** (`ci.yml`) : chaque PR et chaque push sur `main` — toute la solution sous Windows, `Muralis.Linux.slnf` sous Linux. Un changement de doc seul ne demande ni bump ni tag.
- **Signature de code** : releases **non signées** pour l'instant — candidature SignPath Foundation **refusée** (2026-08, projet jugé trop peu connu) ; assumé publiquement dans le README (section « A note on SmartScreen »). Le plan `.claude/plan-signpath.md` est gelé avec les pistes de relance (re-candidater avec plus de traction, ou certificat OV payant). Winget reste un canal valable sans signature. L'EV ne bypass plus SmartScreen (2024) : la réputation se construit avec les téléchargements et se transfère entre versions d'un même certificat.
