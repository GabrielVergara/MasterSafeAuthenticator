// File:    MobileTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using FluentAssertions;
using MasterSafe.Core;
using MasterSafe.Crypto;
using MasterSafe.Mobile.Services;
using MasterSafe.Mobile.ViewModels;
using Xunit;

namespace MasterSafe.Tests;

public sealed class MobileTests : IDisposable
{
    private const string Password = "correct horse battery staple";
    private static readonly Argon2Parameters FastKdf = new() { MemorySizeKib = 8192, Iterations = 1, DegreeOfParallelism = 1, KeyLength = 32 };
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 10, TimeSpan.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "ms-mobile-" + Guid.NewGuid().ToString("N"));
    private readonly Phone _phone;
    private readonly Picker _picker = new();

    public MobileTests()
    {
        Directory.CreateDirectory(_root);
        _phone = new Phone(Path.Combine(_root, "phone"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static OtpAccount GitHub() => new() { Issuer = "GitHub", Label = "a@b.c", Secret = "JBSWY3DPEHPK3PXP" };

    private async Task<string> SyncedVaultAsync(KeyFile? keyFile = null)
    {
        var path = Path.Combine(_root, "synced", "vault.sauth");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var vault = new VaultService(new FileVaultRepository(path), new AesGcmEncryptionService(), new MasterPasswordService(), FastKdf);
        await vault.CreateAsync(Password);
        await vault.SaveAsync(Password, [GitHub(), new OtpAccount { Issuer = "Bank", Label = "me", Secret = "GEZDGNBVGY3TQOJQ", Type = OtpType.Hotp }]);
        if (keyFile is not null)
        {
            await vault.SetKeyFileAsync(Password, keyFile);
        }

        _picker.Files["vault"] = path;
        _picker.Next = "vault";
        return path;
    }

    private MainViewModel NewApp() => new(_phone, _picker, () => Now);

    private async Task<MainViewModel> AppWithVaultAsync()
    {
        var app = NewApp();
        await app.ChooseVaultCommand.ExecuteAsync(null);
        app.HasVault.Should().BeTrue(app.Message);
        return app;
    }

    [Fact]
    public async Task The_synced_vault_opens_and_shows_its_codes()
    {
        await SyncedVaultAsync();
        var app = await AppWithVaultAsync();
        app.VaultName.Should().Be("vault.sauth");

        app.Password = Password;
        await app.UnlockCommand.ExecuteAsync(null);

        app.IsUnlocked.Should().BeTrue(app.Message);
        var github = app.Codes.Single(c => c.Issuer == "GitHub");
        var expected = GitHub().GenerateCode(Now);
        github.Code.Replace(" ", string.Empty).Should().Be(expected);
        app.Password.Should().BeEmpty();
        app.Codes.Single(c => c.Issuer == "Bank").IsCounterBased.Should().BeTrue();
    }

    [Fact]
    public async Task A_wrong_password_does_not_unlock()
    {
        await SyncedVaultAsync();
        var app = await AppWithVaultAsync();
        app.Password = "not the password";
        await app.UnlockCommand.ExecuteAsync(null);
        app.IsUnlocked.Should().BeFalse();
        app.Message.Should().Be("Incorrect master password.");
    }

    [Fact]
    public async Task Another_file_is_not_taken_as_a_vault()
    {
        var other = Path.Combine(_root, "photo.jpg");
        await File.WriteAllBytesAsync(other, [1, 2, 3]);
        _picker.Files["vault"] = other;
        _picker.Next = "vault";

        var app = NewApp();
        await app.ChooseVaultCommand.ExecuteAsync(null);
        app.HasVault.Should().BeFalse();
        app.Message.Should().NotBeNull();
    }

    [Fact]
    public async Task Copying_leaves_no_spaces_and_locking_forgets_the_codes()
    {
        await SyncedVaultAsync();
        var app = await AppWithVaultAsync();
        app.Password = Password;
        await app.UnlockCommand.ExecuteAsync(null);

        var github = app.Codes.Single(c => c.Issuer == "GitHub");
        app.CopyCommand.Execute(github);
        _phone.Clipboard.Should().Be(GitHub().GenerateCode(Now));

        app.OnBackground();
        app.IsUnlocked.Should().BeFalse();
        app.Codes.Should().BeEmpty();
        _phone.Clipboard.Should().BeNull();
        app.ShowUnlock.Should().BeTrue();
    }

    [Fact]
    public async Task Offline_the_copy_from_last_time_opens()
    {
        await SyncedVaultAsync();
        var app = await AppWithVaultAsync();
        _picker.Offline = true;

        app.Password = Password;
        await app.UnlockCommand.ExecuteAsync(null);
        app.IsUnlocked.Should().BeTrue();
        app.Message.Should().Contain("copy from last time");
    }

    [Fact]
    public async Task A_vault_with_a_key_file_needs_it_on_the_phone_too()
    {
        using var keyFile = KeyFile.Create();
        var keyPath = Path.Combine(_root, "MasterSafe.mskey");
        await File.WriteAllBytesAsync(keyPath, keyFile.ToFileBytes());
        await SyncedVaultAsync(KeyFile.Parse(await File.ReadAllBytesAsync(keyPath)));

        var app = await AppWithVaultAsync();
        app.Password = Password;
        await app.UnlockCommand.ExecuteAsync(null);
        app.IsUnlocked.Should().BeFalse();
        app.RequiresKeyFile.Should().BeTrue();
        app.Message.Should().Contain("needs its key file");

        _picker.Files["key"] = keyPath;
        _picker.Next = "key";
        await app.ChooseKeyFileCommand.ExecuteAsync(null);
        app.Password = Password;
        await app.UnlockCommand.ExecuteAsync(null);
        app.IsUnlocked.Should().BeTrue(app.Message);
    }

    [Fact]
    public async Task The_phone_remembers_the_vault_but_no_secret()
    {
        await SyncedVaultAsync();
        var app = await AppWithVaultAsync();
        app.Password = Password;
        await app.UnlockCommand.ExecuteAsync(null);

        var settings = await File.ReadAllTextAsync(Path.Combine(_phone.DataFolder, "mobile-settings.json"));
        settings.Should().NotContain(Password).And.NotContain("JBSWY3DPEHPK3PXP");

        var again = NewApp();
        await Task.Delay(50);
        again.ShowUnlock.Should().BeTrue();
    }

    private sealed class Phone(string folder) : IMobilePlatform
    {
        public string DataFolder { get; } = folder;
        public string? Clipboard { get; private set; }
        public void CopySecret(string text) => Clipboard = text;
        public void ClearClipboard() => Clipboard = null;
    }

    private sealed class Picker : IFilePicker
    {
        public Dictionary<string, string> Files { get; } = [];
        public string? Next { get; set; }
        public bool Offline { get; set; }

        public Task<PickedFile?> PickAsync(string title)
            => Task.FromResult(Next is null ? null : new PickedFile(Path.GetFileName(Files[Next]), Next));

        public async Task<byte[]?> ReadAsync(string bookmark, long maxBytes)
            => Offline || !Files.TryGetValue(bookmark, out var path) ? null : await File.ReadAllBytesAsync(path);
    }
}
