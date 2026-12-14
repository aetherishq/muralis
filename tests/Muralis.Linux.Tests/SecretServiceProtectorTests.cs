using Muralis.Linux;

namespace Muralis.Linux.Tests;

/// <summary>secret-tool simulé : un trousseau en mémoire.</summary>
public sealed class SecretServiceProtectorTests
{
    private sealed class FakeKeyring
    {
        public Dictionary<string, string> Items { get; } = [];
        public List<IReadOnlyList<string>> Calls { get; } = [];
        public bool Locked { get; set; }

        public (int, string) Run(IReadOnlyList<string> args, string? input)
        {
            Calls.Add(args);
            if (Locked)
                return (1, string.Empty);
            string key = string.Join(' ', args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).Skip(1));
            switch (args[0])
            {
                case "store":
                    Items[key] = input!;
                    return (0, string.Empty);
                case "lookup":
                    return Items.TryGetValue(key, out var secret) ? (0, secret) : (1, string.Empty);
                default:
                    throw new InvalidOperationException(args[0]);
            }
        }
    }

    [Fact]
    public void Protect_StoresTheKeyInTheKeyring_AndReturnsAReferenceOnly()
    {
        var keyring = new FakeKeyring();
        var protector = new SecretServiceProtector(keyring.Run);

        string blob = protector.Protect("my-api-key");

        Assert.StartsWith(SecretServiceProtector.BlobPrefix, blob);
        Assert.DoesNotContain("my-api-key", blob);
        Assert.DoesNotContain(keyring.Calls[0], a => a.Contains("my-api-key")); // jamais en argument
        Assert.Equal("my-api-key", protector.Unprotect(blob));
    }

    [Fact]
    public void Unprotect_TrimsTheTrailingNewline()
    {
        var keyring = new FakeKeyring();
        var protector = new SecretServiceProtector(keyring.Run);
        string blob = protector.Protect("abc");
        keyring.Items[keyring.Items.Keys.Single()] = "abc\n";

        Assert.Equal("abc", protector.Unprotect(blob));
    }

    [Theory]
    [InlineData("AQAAANCMnd8BFdERjHoAwE/Cl+sBAAAA")] // blob DPAPI venu de Windows
    [InlineData("secret-service:")]
    [InlineData("secret-service:unknown")]
    public void Unprotect_ReturnsNull_ForUnreadableBlobs(string blob) =>
        Assert.Null(new SecretServiceProtector(new FakeKeyring().Run).Unprotect(blob));

    [Fact]
    public void Protect_Throws_WhenTheKeyringRefuses()
    {
        var protector = new SecretServiceProtector(new FakeKeyring { Locked = true }.Run);

        Assert.Throws<InvalidOperationException>(() => protector.Protect("abc"));
    }

    [Fact]
    public void Unprotect_ReturnsNull_WhenSecretToolFails()
    {
        var protector = new SecretServiceProtector((_, _) => throw new TimeoutException());

        Assert.Null(protector.Unprotect("secret-service:abc"));
    }
}
