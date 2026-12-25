// File:    MobileTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using FluentAssertions;
using MasterSafe.Backup;
using MasterSafe.Core;
using MasterSafe.Crypto;
using MasterSafe.Mobile.Services;
using MasterSafe.Mobile.ViewModels;
using Xunit;

namespace MasterSafe.Tests;

public sealed class MobileTests : IDisposable
{
    private const string Password = "correct horse battery staple";
    private const string Server = "https://dav.example.com/backups/";
    private static readonly Argon2Parameters FastKdf = new() { MemorySizeKib = 8192, Iterations = 1, DegreeOfParallelism = 1, KeyLength = 32 };
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 10, TimeSpan.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "ms-mobile-" + Guid.NewGuid().ToString("N"));
    private readonly string _syncFolder;
    private readonly Phone _phone;
    private readonly Picker _picker = new();

    public MobileTests()
    {
        Directory.CreateDirectory(_root);
        _syncFolder = Path.Combine(_root, "server");
        Directory.CreateDirectory(_syncFolder);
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

    private MainViewModel NewApp() => new(_phone, _picker, () => Now, _ => new LocalFolderBackupProvider(_syncFolder), FastKdf);

    private async Task<string> ComputerVaultAsync(KeyFile? keyFile = null)
    {
        var path = Path.Combine(_root, "computer", "vault.sauth");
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

    private async Task<MainViewModel> UnlockedAsync(MainViewModel app)
    {
        app.Password = Password;
        await app.UnlockCommand.ExecuteAsync(null);
        app.IsUnlocked.Should().BeTrue(app.Message);
        return app;
    }

    private async Task<MainViewModel> NewPhoneVaultAsync()
    {
        var app = NewApp();
        app.StartCreateCommand.Execute(null);
        app.Password = app.ConfirmPassword = Password;
        await app.CreateVaultCommand.ExecuteAsync(null);
        app.IsUnlocked.Should().BeTrue(app.Message);
        return app;
    }

    // The computer's side of a sync, as MasterSafe on the computer runs it.
    private async Task<VaultContents> ComputerSyncAsync(VaultContents contents)
        => (await new SyncService(new AesGcmEncryptionService()).RunAsync(contents, new LocalFolderBackupProvider(_syncFolder))).Contents;

    [Fact]
    public async Task A_vault_made_on_the_phone_opens_again_with_its_password()
    {
        var app = await NewPhoneVaultAsync();
        app.Codes.Should().BeEmpty();
        app.Password.Should().BeEmpty();
        app.Lock();
        app.ShowUnlock.Should().BeTrue();

        await UnlockedAsync(app);
    }

    [Fact]
    public async Task A_short_or_mistyped_new_password_is_refused()
    {
        var app = NewApp();
        app.Password = app.ConfirmPassword = "short";
        await app.CreateVaultCommand.ExecuteAsync(null);
        app.HasVault.Should().BeFalse();
        app.Message.Should().Contain("at least 12");

        app.Password = Password;
        app.ConfirmPassword = Password + "x";
        await app.CreateVaultCommand.ExecuteAsync(null);
        app.HasVault.Should().BeFalse();
        app.Message.Should().Contain("not the same");
    }

    [Fact]
    public async Task A_vault_file_brought_from_the_computer_opens_and_shows_its_codes()
    {
        await ComputerVaultAsync();
        var app = NewApp();
        await app.ImportVaultCommand.ExecuteAsync(null);
        app.ShowUnlock.Should().BeTrue(app.Message);
        await UnlockedAsync(app);

        app.Codes.Single(c => c.Issuer == "GitHub").Code.Replace(" ", string.Empty).Should().Be(GitHub().GenerateCode(Now));
        app.Codes.Single(c => c.Issuer == "Bank").IsCounterBased.Should().BeTrue();
    }

    [Fact]
    public async Task A_wrong_password_does_not_unlock()
    {
        await ComputerVaultAsync();
        var app = NewApp();
        await app.ImportVaultCommand.ExecuteAsync(null);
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
        await app.ImportVaultCommand.ExecuteAsync(null);
        app.HasVault.Should().BeFalse();
        app.Message.Should().NotBeNull();
    }

    [Fact]
    public async Task Copying_leaves_no_spaces_and_going_to_the_background_locks()
    {
        await ComputerVaultAsync();
        var app = NewApp();
        await app.ImportVaultCommand.ExecuteAsync(null);
        await UnlockedAsync(app);

        app.CopyCommand.Execute(app.Codes.Single(c => c.Issuer == "GitHub"));
        _phone.Clipboard.Should().Be(GitHub().GenerateCode(Now));

        app.OnBackground();
        app.IsUnlocked.Should().BeFalse();
        app.Codes.Should().BeEmpty();
        _phone.Clipboard.Should().BeNull();
    }

    [Fact]
    public async Task A_vault_with_a_key_file_needs_it_on_the_phone_too()
    {
        using var keyFile = KeyFile.Create();
        var keyPath = Path.Combine(_root, "MasterSafe.mskey");
        await File.WriteAllBytesAsync(keyPath, keyFile.ToFileBytes());
        await ComputerVaultAsync(KeyFile.Parse(await File.ReadAllBytesAsync(keyPath)));

        var app = NewApp();
        await app.ImportVaultCommand.ExecuteAsync(null);
        app.Password = Password;
        await app.UnlockCommand.ExecuteAsync(null);
        app.IsUnlocked.Should().BeFalse();
        app.RequiresKeyFile.Should().BeTrue();
        app.Message.Should().Contain("needs its key file");

        _picker.Files["key"] = keyPath;
        _picker.Next = "key";
        await app.ChooseKeyFileCommand.ExecuteAsync(null);
        await UnlockedAsync(app);
    }

    [Fact]
    public async Task Accounts_added_by_link_or_by_hand_are_kept_and_deleted_ones_leave_a_tombstone()
    {
        var app = await NewPhoneVaultAsync();
        app.AddLink = "otpauth://totp/GitHub:a@b.c?secret=JBSWY3DPEHPK3PXP&issuer=GitHub";
        await app.AddAccountCommand.ExecuteAsync(null);
        app.AddIssuer = "Bank";
        app.AddSecret = "GEZDGNBVGY3TQOJQ";
        await app.AddAccountCommand.ExecuteAsync(null);
        app.Codes.Select(c => c.Issuer).Should().BeEquivalentTo("GitHub", "Bank");
        app.AddSecret.Should().BeEmpty();

        app.AddLink = "https://example.com";
        await app.AddAccountCommand.ExecuteAsync(null);
        app.Message.Should().Contain("otpauth");
        app.AddLink = string.Empty;

        var bank = app.Codes.Single(c => c.Issuer == "Bank");
        app.AskDeleteCommand.Execute(bank);
        app.IsAskingDelete.Should().BeTrue();
        await app.ConfirmDeleteCommand.ExecuteAsync(null);

        app.Lock();
        await UnlockedAsync(app);
        app.Codes.Select(c => c.Issuer).Should().Equal("GitHub");
    }

    [Fact]
    public async Task The_phone_joins_the_computers_sync_and_both_get_each_others_accounts()
    {
        var key = SyncCode.NewKey();
        var computer = await ComputerSyncAsync(new VaultContents
        {
            Accounts = [GitHub()],
            Sync = new SyncSettings { Folder = _syncFolder, Key = Convert.ToBase64String(key) },
        });

        var app = await NewPhoneVaultAsync();
        app.WebDavUrl = Server;
        app.JoinCode = SyncCode.Format(key);
        await app.JoinSyncCommand.ExecuteAsync(null);
        app.HasSync.Should().BeTrue(app.SyncStatus);
        app.Codes.Select(c => c.Issuer).Should().Equal("GitHub");

        app.AddIssuer = "Bank";
        app.AddSecret = "GEZDGNBVGY3TQOJQ";
        await app.AddAccountCommand.ExecuteAsync(null);
        await WaitForSyncAsync(app);

        computer = await ComputerSyncAsync(computer);
        computer.Accounts.Select(a => a.Issuer).Should().BeEquivalentTo("GitHub", "Bank");

        // The sync settings stay in the encrypted vault, so the phone syncs again after unlocking.
        app.Lock();
        await UnlockedAsync(app);
        app.HasSync.Should().BeTrue();
    }

    [Fact]
    public async Task A_vault_started_on_the_phone_can_be_sent_to_the_computers()
    {
        var app = await NewPhoneVaultAsync();
        app.AddLink = "otpauth://totp/GitHub:a@b.c?secret=JBSWY3DPEHPK3PXP&issuer=GitHub";
        await app.AddAccountCommand.ExecuteAsync(null);

        app.WebDavUrl = Server;
        await app.StartSyncCommand.ExecuteAsync(null);
        app.HasSync.Should().BeTrue(app.SyncStatus);
        app.ShownCode.Should().NotBeNull();

        var key = SyncCode.TryParse(app.ShownCode)!;
        var computer = await ComputerSyncAsync(new VaultContents { Sync = new SyncSettings { Folder = _syncFolder, Key = Convert.ToBase64String(key) } });
        computer.Accounts.Select(a => a.Issuer).Should().Equal("GitHub");
    }

    [Fact]
    public async Task A_wrong_sync_code_or_address_changes_nothing()
    {
        var other = SyncCode.NewKey();
        await ComputerSyncAsync(new VaultContents
        {
            Accounts = [GitHub()],
            Sync = new SyncSettings { Folder = _syncFolder, Key = Convert.ToBase64String(other) },
        });

        var app = await NewPhoneVaultAsync();
        app.WebDavUrl = "http://dav.example.com/";
        app.JoinCode = SyncCode.Format(SyncCode.NewKey());
        await app.JoinSyncCommand.ExecuteAsync(null);
        app.SyncStatus.Should().Contain("https://");

        app.WebDavUrl = Server;
        await app.JoinSyncCommand.ExecuteAsync(null);
        app.HasSync.Should().BeFalse();
        app.Codes.Should().BeEmpty();
        app.SyncStatus.Should().Contain("not made with this sync code");

        app.JoinCode = "ABCD-EFGH";
        await app.JoinSyncCommand.ExecuteAsync(null);
        app.SyncStatus.Should().Contain("not right");
    }

    [Fact]
    public async Task The_phone_keeps_no_secret_outside_the_vault()
    {
        await ComputerVaultAsync();
        var app = NewApp();
        await app.ImportVaultCommand.ExecuteAsync(null);
        await UnlockedAsync(app);
        app.WebDavUrl = Server;
        app.WebDavPassword = "server password";
        await app.StartSyncCommand.ExecuteAsync(null);

        foreach (var file in Directory.GetFiles(_phone.DataFolder))
        {
            var text = await File.ReadAllTextAsync(file);
            text.Should().NotContain(Password).And.NotContain("JBSWY3DPEHPK3PXP").And.NotContain("server password").And.NotContain("dav.example");
        }

        NewApp().ShowUnlock.Should().BeTrue();
    }

    [Fact]
    public async Task An_unexpected_error_is_kept_and_shown_on_the_next_start()
    {
        var app = await NewPhoneVaultAsync();
        app.OnUnexpectedError(new InvalidOperationException("boom"));
        app.Message.Should().Contain("boom");
        app.HasCrashReport.Should().BeTrue();

        var again = NewApp();
        again.CrashReport.Should().Contain("InvalidOperationException: boom").And.NotContain(Password);
        again.CopyCrashReportCommand.Execute(null);
        _phone.Clipboard.Should().Contain("boom");
        again.DismissCrashReportCommand.Execute(null);
        NewApp().HasCrashReport.Should().BeFalse();
    }

    private static async Task WaitForSyncAsync(MainViewModel app)
    {
        for (var i = 0; i < 100 && (app.IsSyncing || app.SyncStatus is null or "Syncing..."); i++)
        {
            await Task.Delay(20);
        }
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

        public Task<PickedFile?> PickAsync(string title)
            => Task.FromResult(Next is null ? null : new PickedFile(Path.GetFileName(Files[Next]), Next));

        public async Task<byte[]?> ReadAsync(string bookmark, long maxBytes)
            => !Files.TryGetValue(bookmark, out var path) ? null : await File.ReadAllBytesAsync(path);
    }
}
