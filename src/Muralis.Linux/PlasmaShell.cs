using Tmds.DBus.Protocol;

namespace Muralis.Linux;

/// <summary>Ce que le backend KDE demande à plasmashell (abstrait pour les tests).</summary>
internal interface IPlasmaShell
{
    IReadOnlyList<PlasmaScreen> GetScreens();

    /// <summary>Pose une image sur un écran avec le plugin « image » de Plasma.</summary>
    void SetImage(uint screen, string imagePath, int fillMode);

    /// <summary>Chemin de l'image posée, ou null si l'écran utilise un autre plugin
    /// (image du jour, couleur unie, fond animé…).</summary>
    string? GetImage(uint screen);
}

/// <summary>
/// plasmashell via D-Bus (<c>org.kde.PlasmaShell</c>, Plasma 6) : <c>setWallpaper</c> /
/// <c>wallpaper</c> par écran. Une connexion par opération, comme la session COM côté
/// Windows : tolérant à un redémarrage de plasmashell. Les appels sont synchrones pour
/// l'appelant (<c>IDesktopBackend</c>) mais exécutés hors de son contexte de
/// synchronisation, donc sans risque d'interblocage sur l'UI thread.
/// </summary>
internal sealed class PlasmaShellDBus : IPlasmaShell
{
    private const string Service = "org.kde.plasmashell";
    private const string ObjectPath = "/PlasmaShell";
    private const string Interface = "org.kde.PlasmaShell";
    private const string ImagePlugin = "org.kde.image";

    public IReadOnlyList<PlasmaScreen> GetScreens() => Run(async connection =>
    {
        string output = await connection.CallMethodAsync(
            Call(connection, "evaluateScript", "s", (ref MessageWriter w) => w.WriteString(PlasmaScreens.ListScript)),
            static (Message m, object? _) => m.GetBodyReader().ReadString());
        return PlasmaScreens.Parse(output);
    });

    public void SetImage(uint screen, string imagePath, int fillMode) => Run(async connection =>
    {
        var parameters = new Dictionary<string, VariantValue>
        {
            ["Image"] = VariantValue.String(new Uri(imagePath).AbsoluteUri),
            ["FillMode"] = VariantValue.Int32(fillMode),
        };
        await connection.CallMethodAsync(Call(connection, "setWallpaper", "sa{sv}u", (ref MessageWriter w) =>
        {
            w.WriteString(ImagePlugin);
            w.WriteDictionary(parameters);
            w.WriteUInt32(screen);
        }));
        return true;
    });

    public string? GetImage(uint screen) => Run(async connection =>
    {
        var parameters = await connection.CallMethodAsync(
            Call(connection, "wallpaper", "u", (ref MessageWriter w) => w.WriteUInt32(screen)),
            static (Message m, object? _) => m.GetBodyReader().ReadDictionaryOfStringToVariantValue());
        return ImagePathFrom(parameters);
    });

    /// <summary>Extrait le chemin local des paramètres renvoyés par <c>wallpaper(u)</c>.</summary>
    internal static string? ImagePathFrom(IReadOnlyDictionary<string, VariantValue> parameters)
    {
        if (!parameters.TryGetValue("wallpaperPlugin", out var plugin)
            || plugin.Type != VariantValueType.String
            || plugin.GetString() != ImagePlugin
            || !parameters.TryGetValue("Image", out var image)
            || image.Type != VariantValueType.String)
        {
            return null;
        }

        string value = image.GetString();
        if (value.Length == 0)
            return null;
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : value;
    }

    private delegate void BodyWriter(ref MessageWriter writer);

    private static MessageBuffer Call(DBusConnection connection, string member, string signature, BodyWriter body)
    {
        var writer = connection.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(
                destination: Service,
                path: ObjectPath,
                @interface: Interface,
                member: member,
                signature: signature);
            body(ref writer);
            return writer.CreateMessage();
        }
        finally
        {
            writer.Dispose();
        }
    }

    private static T Run<T>(Func<DBusConnection, Task<T>> operation) =>
        Task.Run(async () =>
        {
            string address = DBusAddress.Session
                ?? throw new InvalidOperationException("No D-Bus session bus (DBUS_SESSION_BUS_ADDRESS is not set).");
            using var connection = new DBusConnection(address);
            await connection.ConnectAsync();
            return await operation(connection);
        }).GetAwaiter().GetResult();
}
