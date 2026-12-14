using Tmds.DBus.Protocol;

namespace Muralis.Linux;

/// <summary>
/// Notifications de bureau via <c>org.freedesktop.Notifications</c> (D-Bus), commun à KDE,
/// GNOME et la plupart des bureaux Linux. Sans retour : une notification perdue (pas de
/// démon, bus indisponible) est journalisée, jamais remontée.
/// </summary>
public static class DesktopNotifications
{
    private const string Service = "org.freedesktop.Notifications";
    private const string ObjectPath = "/org/freedesktop/Notifications";

    /// <summary>Envoie une notification, sans attendre ni lever.</summary>
    public static void Show(string summary, string body, string appName = "Muralis", string icon = "")
    {
        _ = Task.Run(async () =>
        {
            try
            {
                string address = DBusAddress.Session
                    ?? throw new InvalidOperationException("No D-Bus session bus (DBUS_SESSION_BUS_ADDRESS is not set).");
                using var connection = new DBusConnection(address);
                await connection.ConnectAsync();
                await connection.CallMethodAsync(Notify(connection, appName, icon, summary, body));
            }
            catch (Exception ex)
            {
                Services.Log.Warn("Desktop notification failed", ex);
            }
        });
    }

    private static MessageBuffer Notify(DBusConnection connection, string appName, string icon, string summary, string body)
    {
        var writer = connection.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(
                destination: Service,
                path: ObjectPath,
                @interface: Service,
                member: "Notify",
                signature: "susssasa{sv}i");
            writer.WriteString(appName);
            writer.WriteUInt32(0); // replaces_id : nouvelle notification
            writer.WriteString(icon);
            writer.WriteString(summary);
            writer.WriteString(body);
            writer.WriteArray(Array.Empty<string>()); // actions
            writer.WriteDictionary(new Dictionary<string, VariantValue>()); // hints
            writer.WriteInt32(-1); // délai d'expiration : celui du serveur
            return writer.CreateMessage();
        }
        finally
        {
            writer.Dispose();
        }
    }
}
