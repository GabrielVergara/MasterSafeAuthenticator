// File:    KeyFileTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Text;
using FluentAssertions;
using MasterSafe.Core;
using MasterSafe.Crypto;
using Xunit;

namespace MasterSafe.Tests;

public sealed class KeyFileTests : IDisposable
{
    private const string Password = "a long test master password";

    private static readonly Argon2Parameters FastKdf = new()
    {
        MemorySizeKib = 8192,
        Iterations = 1,
        DegreeOfParallelism = 1,
        KeyLength = 32,
    };

    private readonly string _root = Path.Combine(Path.GetTempPath(), "ms-keyfile-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string VaultPath => Path.Combine(_root, "vault.json");

    private VaultService NewService()
        => new(new FileVaultRepository(VaultPath), new AesGcmEncryptionService(), new MasterPasswordService(), FastKdf);

    private static KeyFile Copy(KeyFile file) => KeyFile.Parse(file.ToFileBytes());

    private async Task<(VaultService Vault, byte[] FileBytes)> VaultWithKeyFileAsync()
    {
        var vault = NewService();
        await vault.CreateAsync(Password);
        await vault.SaveAsync(Password, [new OtpAccount { Issuer = "GitHub", Label = "a@b.c", Secret = "JBSWY3DPEHPK3PXP" }]);
        var keyFile = KeyFile.Create();
        var bytes = keyFile.ToFileBytes();
        await vault.SetKeyFileAsync(Password, keyFile);
        return (vault, bytes);
    }

    [Fact]
    public void A_key_file_reads_back_the_same()
    {
        using var file = KeyFile.Create();
        var bytes = file.ToFileBytes();
        using var again = KeyFile.Parse(bytes);
        again.ToFileBytes().Should().Equal(bytes);
        Encoding.UTF8.GetString(bytes).Should().StartWith("MasterSafe key file 1\n");
    }

    [Fact]
    public void Windows_line_ends_are_read_too()
    {
        using var file = KeyFile.Create();
        var crlf = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(file.ToFileBytes()).Replace("\n", "\r\n"));
        using var again = KeyFile.Parse(crlf);
        again.ToFileBytes().Should().Equal(file.ToFileBytes());
    }

    [Theory]
    [InlineData("MasterSafe key file 12\nAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=\n")]
    [InlineData("")]
    [InlineData("MasterSafe key file 1\n")]
    [InlineData("MasterSafe key file 1\nAAAA\n")]
    [InlineData("MasterSafe key file 2\nAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=\n")]
    [InlineData("hello")]
    public void Other_files_are_refused(string content)
    {
        var act = () => KeyFile.Parse(Encoding.UTF8.GetBytes(content));
        act.Should().Throw<InvalidKeyFileException>();
    }

    [Fact]
    public void A_large_file_is_refused()
    {
        var act = () => KeyFile.Parse(new byte[KeyFile.MaxFileSize + 1]);
        act.Should().Throw<InvalidKeyFileException>();
    }

    [Fact]
    public async Task The_password_alone_no_longer_opens_the_vault()
    {
        var (_, _) = await VaultWithKeyFileAsync();

        var fresh = NewService();
        (await fresh.RequiresKeyFileAsync()).Should().BeTrue();
        var act = () => fresh.OpenAsync(Password);
        await act.Should().ThrowAsync<KeyFileRequiredException>();
    }

    [Fact]
    public async Task Password_and_key_file_open_the_vault()
    {
        var (_, bytes) = await VaultWithKeyFileAsync();

        var fresh = NewService();
        fresh.UseKeyFile(KeyFile.Parse(bytes));
        var accounts = await fresh.OpenAsync(Password);
        accounts.Should().ContainSingle(a => a.Issuer == "GitHub");
    }

    [Fact]
    public async Task Another_key_file_is_reported_as_wrong()
    {
        await VaultWithKeyFileAsync();

        var fresh = NewService();
        fresh.UseKeyFile(KeyFile.Create());
        var act = () => fresh.OpenAsync(Password);
        await act.Should().ThrowAsync<InvalidKeyFileException>();
    }

    [Fact]
    public async Task A_wrong_password_with_the_right_file_is_still_a_wrong_password()
    {
        var (_, bytes) = await VaultWithKeyFileAsync();

        var fresh = NewService();
        fresh.UseKeyFile(KeyFile.Parse(bytes));
        var act = () => fresh.OpenAsync("not the password");
        await act.Should().ThrowAsync<InvalidPasswordException>();
    }

    [Fact]
    public async Task Removing_the_check_value_does_not_skip_the_key_file()
    {
        await VaultWithKeyFileAsync();
        var json = await File.ReadAllTextAsync(VaultPath);
        json.Should().Contain("KeyFileCheck");
        var stripped = System.Text.RegularExpressions.Regex.Replace(json, "\"[Kk]eyFileCheck\"\\s*:\\s*\"[^\"]*\"\\s*,?", string.Empty);
        await File.WriteAllTextAsync(VaultPath, stripped);

        var fresh = NewService();
        (await fresh.RequiresKeyFileAsync()).Should().BeFalse();
        var act = () => fresh.OpenAsync(Password);
        await act.Should().ThrowAsync<InvalidPasswordException>();
    }

    [Fact]
    public async Task Changing_the_password_keeps_the_key_file()
    {
        var (vault, bytes) = await VaultWithKeyFileAsync();
        var rotation = await vault.RotateMasterPasswordAsync(Password, "another long master password");
        System.Security.Cryptography.CryptographicOperations.ZeroMemory(rotation.DataKey);

        var fresh = NewService();
        var act = () => fresh.OpenAsync("another long master password");
        await act.Should().ThrowAsync<KeyFileRequiredException>();
        fresh.UseKeyFile(KeyFile.Parse(bytes));
        (await fresh.OpenAsync("another long master password")).Should().ContainSingle();
    }

    [Fact]
    public async Task The_key_file_can_be_turned_off_again()
    {
        var (vault, _) = await VaultWithKeyFileAsync();
        await vault.SetKeyFileAsync(Password, null);

        var fresh = NewService();
        (await fresh.RequiresKeyFileAsync()).Should().BeFalse();
        (await fresh.OpenAsync(Password)).Should().ContainSingle();
    }

    [Fact]
    public async Task The_key_file_can_be_replaced()
    {
        var (vault, oldBytes) = await VaultWithKeyFileAsync();
        using var replacement = KeyFile.Create();
        var newBytes = replacement.ToFileBytes();
        await vault.SetKeyFileAsync(Password, Copy(replacement));

        var withOld = NewService();
        withOld.UseKeyFile(KeyFile.Parse(oldBytes));
        var act = () => withOld.OpenAsync(Password);
        await act.Should().ThrowAsync<InvalidKeyFileException>();

        var withNew = NewService();
        withNew.UseKeyFile(KeyFile.Parse(newBytes));
        (await withNew.OpenAsync(Password)).Should().ContainSingle();
    }

    [Fact]
    public async Task Forgetting_the_key_file_on_lock_needs_it_again()
    {
        var (vault, _) = await VaultWithKeyFileAsync();
        vault.UseKeyFile(null);
        var act = () => vault.OpenAsync(Password);
        await act.Should().ThrowAsync<KeyFileRequiredException>();
    }

    [Fact]
    public async Task A_vault_without_a_key_file_ignores_one_given()
    {
        var vault = NewService();
        await vault.CreateAsync(Password);
        (await vault.RequiresKeyFileAsync()).Should().BeFalse();
        vault.UseKeyFile(KeyFile.Create());
        (await vault.OpenAsync(Password)).Should().BeEmpty();
    }
}
