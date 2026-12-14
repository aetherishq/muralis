using System.Diagnostics;
using Muralis.Services;

namespace Muralis.Linux;

/// <summary>
/// Clés API dans le trousseau de la session (Secret Service : KWallet, GNOME Keyring…) via
/// <c>secret-tool</c> (libsecret). La config ne garde qu'une référence
/// <c>secret-service:&lt;id&gt;</c>, jamais la clé. La clé passe par l'entrée standard, jamais
/// par la ligne de commande (visible dans <c>ps</c>).
/// <para>Limite assumée : une clé remplacée laisse son ancienne entrée dans le trousseau
/// (<see cref="ISecretProtector"/> n'a pas d'opération de suppression).</para>
/// </summary>
public sealed class SecretServiceProtector : ISecretProtector
{
    internal const string BlobPrefix = "secret-service:";
    private const string Label = "Muralis API key";

    /// <summary>Lance <c>secret-tool</c> : (arguments, entrée standard) → (code de sortie, sortie standard).</summary>
    internal delegate (int ExitCode, string Output) ToolRunner(IReadOnlyList<string> arguments, string? input);

    private readonly ToolRunner _run;

    public SecretServiceProtector()
        : this(RunSecretTool)
    {
    }

    internal SecretServiceProtector(ToolRunner run) => _run = run;

    public string Protect(string plain)
    {
        string id = Guid.NewGuid().ToString("N");
        var (exitCode, _) = _run(["store", $"--label={Label}", .. Attributes(id)], plain);
        if (exitCode != 0)
            throw new InvalidOperationException($"secret-tool store failed (exit code {exitCode}): is a keyring (KWallet, GNOME Keyring) running?");
        return BlobPrefix + id;
    }

    public string? Unprotect(string blob)
    {
        if (!blob.StartsWith(BlobPrefix, StringComparison.Ordinal))
            return null; // blob DPAPI d'une config Windows : illisible ici
        string id = blob[BlobPrefix.Length..];
        if (id.Length == 0)
            return null;

        try
        {
            var (exitCode, output) = _run(["lookup", .. Attributes(id)], null);
            // secret-tool n'ajoute un saut de ligne que vers un terminal : par prudence.
            string secret = output.TrimEnd('\r', '\n');
            return exitCode == 0 && secret.Length > 0 ? secret : null;
        }
        catch (Exception ex)
        {
            Log.Warn("Keyring lookup failed", ex);
            return null;
        }
    }

    private static string[] Attributes(string id) => ["application", "muralis", "key-id", id];

    /// <summary>Le déverrouillage du trousseau peut demander une saisie à l'utilisateur.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    private static (int, string) RunSecretTool(IReadOnlyList<string> arguments, string? input)
    {
        var psi = new ProcessStartInfo("secret-tool")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (string argument in arguments)
            psi.ArgumentList.Add(argument);

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("secret-tool could not be started (package libsecret / libsecret-tools).");
        if (input is not null)
            process.StandardInput.Write(input);
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(Timeout))
        {
            process.Kill();
            throw new TimeoutException("secret-tool did not answer (keyring locked?).");
        }
        if (process.ExitCode != 0 && error.Result.Length > 0)
            Log.Warn($"secret-tool {arguments[0]}: {error.Result.Trim()}");
        return (process.ExitCode, output.Result);
    }
}
