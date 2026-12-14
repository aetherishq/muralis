using Tmds.DBus.Protocol;

namespace Muralis.Linux;

/// <summary>
/// Notifications de bureau via <c>org.freedesktop.Notifications</c> (D-Bus), commun à KDE,
/// GNOME et la plupart des bureaux Linux. Sans retour : une notification perdue (pas de
/// démon, bus indisponible) est journalisée, jamais remontée. Avec <c>onClick</c>, la
/// notification porte l'action <c>default</c> (clic sur son corps) : la connexion reste
/// ouverte jusqu'à sa fermeture pour en recevoir le signal <c>ActionInvoked</c>.
/// </summary>
public static class DesktopNotifications
{
    private const string Service = "org.freedesktop.Notifications";
    private const string ObjectPath = "/org/freedesktop/Notifications";
    internal const string DefaultAction = "default";

    /// <summary>Au-delà, on cesse d'attendre le clic : certains démons ne signalent jamais la
    /// fermeture d'une notification restée dans leur historique.</summary>
    private static readonly TimeSpan ClickWindow = TimeSpan.FromMinutes(10);

    /// <summary>Envoie une notification, sans attendre ni lever. <paramref name="onClick"/>
    /// est appelé (hors UI thread) si l'utilisateur clique la notification.</summary>
    public static void Show(string summary, string body, Action? onClick = null, string appName = "Muralis", string icon = "")
    {
        _ = Task.Run(async () =>
        {
            try
            {
                string address = DBusAddress.Session
                    ?? throw new InvalidOperationException("No D-Bus session bus (DBUS_SESSION_BUS_ADDRESS is not set).");
                using var connection = new DBusConnection(address);
                await connection.ConnectAsync();
                if (onClick is null)
                {
                    await connection.CallMethodAsync(Notify(connection, appName, icon, summary, body, withAction: false));
                    return;
                }

                // Abonnement AVANT l'envoi : un clic très rapide ne doit pas être perdu.
                var outcome = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
                uint id = 0;
                var pending = new List<(uint Id, string? Action)>();
                void Signal(uint signalId, string? action)
                {
                    lock (pending)
                    {
                        if (id == 0)
                            pending.Add((signalId, action));
                        else if (signalId == id)
                            outcome.TrySetResult(action);
                    }
                }

                using var invoked = await connection.AddMatchAsync(
                    SignalRule("ActionInvoked"),
                    static (Message m, object? _) => { var r = m.GetBodyReader(); return (r.ReadUInt32(), (string?)r.ReadString()); },
                    n => { if (n.HasValue) Signal(n.Value.Item1, n.Value.Item2); },
                    emitOnCapturedContext: false);
                using var closed = await connection.AddMatchAsync(
                    SignalRule("NotificationClosed"),
                    static (Message m, object? _) => m.GetBodyReader().ReadUInt32(),
                    n => { if (n.HasValue) Signal(n.Value, null); },
                    emitOnCapturedContext: false);

                uint sent = await connection.CallMethodAsync(
                    Notify(connection, appName, icon, summary, body, withAction: true),
                    static (Message m, object? _) => m.GetBodyReader().ReadUInt32());
                lock (pending)
                {
                    id = sent;
                    foreach (var (signalId, action) in pending)
                        if (signalId == id)
                            outcome.TrySetResult(action);
                }

                string? clicked = await outcome.Task.WaitAsync(ClickWindow).ConfigureAwait(false);
                if (clicked == DefaultAction)
                    onClick();
            }
            catch (TimeoutException)
            {
                // Notification ni cliquée ni fermée à temps : on n'attend plus.
            }
            catch (Exception ex)
            {
                Services.Log.Warn("Desktop notification failed", ex);
            }
        });
    }

    private static MatchRule SignalRule(string member) => new()
    {
        Type = MessageType.Signal,
        Sender = Service, // seul le démon de notifications fait foi
        Interface = Service,
        Path = ObjectPath,
        Member = member,
    };

    private static MessageBuffer Notify(DBusConnection connection, string appName, string icon, string summary, string body, bool withAction)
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
            // Actions : paires (clé, libellé) ; « default » = clic sur le corps, sans bouton.
            writer.WriteArray(withAction ? [DefaultAction, ""] : Array.Empty<string>());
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
