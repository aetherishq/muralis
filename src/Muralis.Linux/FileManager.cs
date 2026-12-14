using System.Diagnostics;
using Muralis.Services;
using Tmds.DBus.Protocol;

namespace Muralis.Linux;

/// <summary>
/// Montre un fichier dans le gestionnaire de fichiers : <c>org.freedesktop.FileManager1</c>
/// (Dolphin, Nautilus… ouvrent le dossier avec le fichier sélectionné), sinon
/// <c>xdg-open</c> sur le dossier.
/// </summary>
public static class FileManager
{
    public static async Task ShowItemAsync(string path)
    {
        try
        {
            string address = DBusAddress.Session
                ?? throw new InvalidOperationException("No D-Bus session bus (DBUS_SESSION_BUS_ADDRESS is not set).");
            using var connection = new DBusConnection(address);
            await connection.ConnectAsync();
            await connection.CallMethodAsync(ShowItems(connection, new Uri(path).AbsoluteUri));
        }
        catch (Exception ex)
        {
            Log.Warn("FileManager1.ShowItems failed, falling back to xdg-open", ex);
            OpenFolder(Path.GetDirectoryName(path) ?? path);
        }
    }

    private static void OpenFolder(string folder)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { folder }, UseShellExecute = false });
        }
        catch (Exception ex)
        {
            Log.Warn($"Cannot open folder '{folder}'", ex);
        }
    }

    private static MessageBuffer ShowItems(DBusConnection connection, string uri)
    {
        var writer = connection.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(
                destination: "org.freedesktop.FileManager1",
                path: "/org/freedesktop/FileManager1",
                @interface: "org.freedesktop.FileManager1",
                member: "ShowItems",
                signature: "ass");
            writer.WriteArray(new[] { uri });
            writer.WriteString(""); // startup_id
            return writer.CreateMessage();
        }
        finally
        {
            writer.Dispose();
        }
    }
}
