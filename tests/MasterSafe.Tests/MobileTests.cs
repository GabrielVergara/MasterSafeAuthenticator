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
        // A sync started by the last unlock may still be writing for a moment.
        for (var i = 0; i < 20 && Directory.Exists(_root); i++)
        {
            try
            {
                Directory.Delete(_root, recursive: true);
            }
            catch (IOException)
            {
                Thread.Sleep(100);
            }
        }
    }

    private static OtpAccount GitHub() => new() { Issuer = "GitHub", Label = "a@b.c", Secret = "JBSWY3DPEHPK3PXP" };

    private DateTimeOffset _now = Now;

    private MainViewModel NewApp() => new(_phone, _picker, () => _now, _ => new LocalFolderBackupProvider(_syncFolder), FastKdf);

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
    public async Task A_copy_shows_a_bar_counting_down_to_the_clear_and_Clear_now_ends_it()
    {
        await ComputerVaultAsync();
        var app = NewApp();
        await app.ImportVaultCommand.ExecuteAsync(null);
        await UnlockedAsync(app);
        app.ClearClipboardNowCommand.CanExecute(null).Should().BeFalse("nothing was copied");

        app.CopyCommand.Execute(app.Codes.Single(c => c.Issuer == "GitHub"));
        app.IsClipboardCounting.Should().BeTrue();
        app.ClipboardText.Should().Be("The clipboard clears in 30 s.");
        app.ClipboardFraction.Should().Be(1);

        _now += TimeSpan.FromSeconds(12.5);
        app.Tick();
        app.ClipboardText.Should().Be("The clipboard clears in 18 s.", "the seconds are rounded up");
        app.ClipboardFraction.Should().BeApproximately(17.5 / 30, 0.001);

        app.ClearClipboardNowCommand.Execute(null);
        _phone.Clipboard.Should().BeNull();
        app.IsClipboardCounting.Should().BeFalse();
        app.Message.Should().Be("The clipboard was cleared.");

        // At the end of the wait the bar goes and says so.
        app.CopyCommand.Execute(app.Codes.Single(c => c.Issuer == "GitHub"));
        _now += app.ClipboardTime;
        app.Tick();
        app.IsClipboardCounting.Should().BeFalse();
        app.Message.Should().Be("The clipboard was cleared.");

        // Locking clears the clipboard and the bar.
        app.CopyCommand.Execute(app.Codes.Single(c => c.Issuer == "GitHub"));
        app.LockNow();
        app.IsClipboardCounting.Should().BeFalse();
        app.Message.Should().BeNullOrEmpty("the copy message would name the account on the lock screen");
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
    public async Task A_counter_based_code_shows_and_moves_on_only_with_Next_code()
    {
        // The test key of RFC 4226, appendix D (ASCII "12345678901234567890"): counters 0, 1 and 2 give these codes.
        var secret = Base32.Encode(System.Text.Encoding.ASCII.GetBytes("12345678901234567890"));
        var app = await NewPhoneVaultAsync();
        app.AddLink = $"otpauth://hotp/Demo:a@b.c?secret={secret}&issuer=Demo&counter=0";
        await app.AddAccountCommand.ExecuteAsync(null);

        var row = app.Codes.Single();
        row.IsCounterBased.Should().BeTrue();
        row.Code.Should().Be("755 224");
        app.Tick();
        app.Codes.Single().Code.Should().Be("755 224", "time alone never moves a counter-based code on");

        await app.NextCodeCommand.ExecuteAsync(app.Codes.Single());
        app.Codes.Single().Code.Should().Be("287 082");
        app.Message.Should().Be("Next code for Demo.");
        await app.NextCodeCommand.ExecuteAsync(app.Codes.Single());
        app.Codes.Single().Account.Counter.Should().Be(2);

        // The counter is saved with the vault.
        app.Lock();
        await UnlockedAsync(app);
        app.Codes.Single().Code.Should().Be("359 152");

        // A time-based code has no Next code.
        app.AddLink = "otpauth://totp/GitHub:a@b.c?secret=JBSWY3DPEHPK3PXP&issuer=GitHub";
        await app.AddAccountCommand.ExecuteAsync(null);
        var github = app.Codes.Single(c => c.Issuer == "GitHub");
        await app.NextCodeCommand.ExecuteAsync(github);
        app.Codes.Single(c => c.Issuer == "GitHub").Account.Counter.Should().Be(github.Account.Counter);
    }

    [Fact]
    public async Task A_counter_based_code_at_the_last_counter_stays_there()
    {
        var app = await NewPhoneVaultAsync();
        app.AddLink = $"otpauth://hotp/Demo:a@b.c?secret={Base32.Encode(new byte[20])}&issuer=Demo&counter={long.MaxValue}";
        await app.AddAccountCommand.ExecuteAsync(null);
        app.Codes.Single().Account.Counter.Should().Be(long.MaxValue);

        await app.NextCodeCommand.ExecuteAsync(app.Codes.Single());

        app.Codes.Single().Account.Counter.Should().Be(long.MaxValue);
        app.Message.Should().Be("This account has no more codes.");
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
        await WaitForSyncAsync(app);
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
        for (var i = 0; i < 500 && (app.IsSyncing || app.SyncStatus is null or "Syncing..."); i++)
        {
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task Passwords_from_the_vault_can_be_found_and_copied()
    {
        var path = await ComputerVaultAsync();
        var vault = new VaultService(new FileVaultRepository(path), new AesGcmEncryptionService(), new MasterPasswordService(), FastKdf);
        var contents = await vault.OpenContentsAsync(Password);
        await vault.SaveContentsAsync(Password, contents with
        {
            Passwords =
            [
                new PasswordEntry
                {
                    Title = "Mail", UserName = "me@mail.test", Password = "s3cret-pass", Folder = "Home", Notes = "note",
                    Fields = [new CustomField { Name = "PIN", Value = "1234", IsSecret = true }],
                },
                new PasswordEntry { Title = "Old", Password = "x" }.WithDeleted(Now),
            ],
        });
        var app = NewApp();
        await app.ImportVaultCommand.ExecuteAsync(null);
        await UnlockedAsync(app);

        app.Passwords.Should().ContainSingle().Which.Detail.Should().Be("me@mail.test · Home");
        app.Filter = "nothing";
        app.Passwords[0].IsVisible.Should().BeFalse();
        app.Filter = "home";
        app.Passwords[0].IsVisible.Should().BeTrue();

        app.OpenEntryCommand.Execute(app.Passwords[0]);
        app.OpenNotes.Should().Be("note");
        app.OpenFields.Select(f => f.Name).Should().Equal("User name", "Password", "PIN");
        var secret = app.OpenFields[1];
        secret.Shown.Should().Be("••••••••");
        app.ToggleFieldCommand.Execute(secret);
        secret.Shown.Should().Be("s3cret-pass");
        app.CopyFieldCommand.Execute(secret);
        _phone.Clipboard.Should().Be("s3cret-pass");

        app.Lock();
        app.Passwords.Should().BeEmpty();
        app.IsPasswordOpen.Should().BeFalse();
    }

    [Fact]
    public async Task Fingerprint_unlock_opens_the_vault_without_the_password()
    {
        var app = await NewPhoneVaultAsync();
        app.CanQuickUnlock.Should().BeTrue();
        await app.TurnOnQuickUnlockCommand.ExecuteAsync(null);
        app.HasQuickUnlock.Should().BeTrue(app.Message);
        File.ReadAllBytes(Path.Combine(_phone.DataFolder, "quick-unlock.bin")).Should().NotEqual(_phone.Quick.LastSecret!);
        app.Lock();

        var again = NewApp();
        await Task.Delay(50);
        again.HasQuickUnlock.Should().BeTrue();
        _phone.Quick.Cancel = true;
        await again.QuickUnlockCommand.ExecuteAsync(null);
        again.IsUnlocked.Should().BeFalse();

        _phone.Quick.Cancel = false;
        await again.QuickUnlockCommand.ExecuteAsync(null);
        again.IsUnlocked.Should().BeTrue(again.Message);

        // Leaving for the phone's PIN screen does not lock.
        again.Lock();
        _phone.Quick.DuringPrompt = () => again.OnBackground();
        await again.QuickUnlockCommand.ExecuteAsync(null);
        again.IsUnlocked.Should().BeTrue();
    }

    [Fact]
    public async Task Autofill_opens_with_the_fingerprint_and_finds_the_site_s_password()
    {
        var path = await ComputerVaultAsync();
        var vault = new VaultService(new FileVaultRepository(path), new AesGcmEncryptionService(), new MasterPasswordService(), FastKdf);
        var contents = await vault.OpenContentsAsync(Password);
        await vault.SaveContentsAsync(Password, contents with
        {
            Passwords =
            [
                new PasswordEntry { Title = "GitHub", UserName = "me", Password = "gh-pass", Url = "https://github.com/login" },
                new PasswordEntry { Title = "Bank", UserName = "123", Password = "bank-pass", Url = "https://www.bank.co.uk" },
                new PasswordEntry { Title = "Old", Password = "x", Url = "https://github.com", DeletedUtc = Now },
            ],
        });

        (await Autofill.OpenAsync(_phone.DataFolder, _phone.Quick)).Result.Should().Be(AutofillOpen.NotSetUp, "fingerprint unlock is off");

        var app = NewApp();
        await app.ImportVaultCommand.ExecuteAsync(null);
        await UnlockedAsync(app);
        await app.TurnOnQuickUnlockCommand.ExecuteAsync(null);
        app.Lock();

        _phone.Quick.Cancel = true;
        (await Autofill.OpenAsync(_phone.DataFolder, _phone.Quick)).Result.Should().Be(AutofillOpen.Cancelled);
        _phone.Quick.Cancel = false;
        var (result, passwords, _) = await Autofill.OpenAsync(_phone.DataFolder, _phone.Quick);
        result.Should().Be(AutofillOpen.Opened);
        passwords.Select(p => p.Title).Should().BeEquivalentTo("GitHub", "Bank");

        Autofill.Matches(passwords, "gist.github.com", "com.android.chrome").Single().Title.Should().Be("GitHub");
        Autofill.Matches(passwords, null, "com.github.android").Single().Title.Should().Be("GitHub");
        Autofill.Matches(passwords, "online.bank.co.uk", null).Single().Title.Should().Be("Bank");
        Autofill.Matches(passwords, "github.com.evil.example", null).Should().BeEmpty("only the same site counts");
        Autofill.Matches(passwords, "co.uk", null).Should().BeEmpty();
        Autofill.Matches(passwords, null, "com.android.chrome").Should().BeEmpty();

        _phone.Quick.Invalidated = true;
        (await Autofill.OpenAsync(_phone.DataFolder, _phone.Quick)).Result.Should().Be(AutofillOpen.TurnedOff);
        File.Exists(Path.Combine(_phone.DataFolder, "quick-unlock.bin")).Should().BeFalse();
    }

    [Fact]
    public async Task Fingerprint_unlock_is_turned_off_when_the_phone_lock_changes()
    {
        var app = await NewPhoneVaultAsync();
        await app.TurnOnQuickUnlockCommand.ExecuteAsync(null);
        app.Lock();
        _phone.Quick.Invalidated = true;
        await app.QuickUnlockCommand.ExecuteAsync(null);
        app.IsUnlocked.Should().BeFalse();
        app.HasQuickUnlock.Should().BeFalse();
        app.Message.Should().Contain("turned off");
        File.Exists(Path.Combine(_phone.DataFolder, "quick-unlock.bin")).Should().BeFalse();
        await UnlockedAsync(app);
    }

    [Fact]
    public void About_opens_only_its_own_links()
    {
        var app = NewApp();
        app.ShowCommand.Execute(MainViewModel.Screen.More);
        app.ShowMore.Should().BeTrue();
        app.ShowStart.Should().BeFalse();
        app.VersionText.Should().StartWith("Android test version");
        app.OpenLinkCommand.Execute(app.PageUrl);
        app.OpenLinkCommand.Execute("https://evil.test/");
        _phone.Opened.Should().Equal(app.PageUrl);
        app.PageUrl.Should().Be("https://www.gabriel-vergara.com/mastersafe/");
    }

    [Fact]
    public async Task A_scanned_QR_code_adds_its_account_once()
    {
        var app = await NewPhoneVaultAsync();
        _phone.Scanned = "otpauth://totp/GitHub:me?secret=JBSWY3DPEHPK3PXP&issuer=GitHub";
        await app.ScanQrCommand.ExecuteAsync(null);
        app.Codes.Select(c => c.Issuer).Should().Equal("GitHub");
        app.ShowCodes.Should().BeTrue();
        app.Codes[0].Initial.Should().Be("G");
        app.Codes[0].SecondsLeft.Should().BeInRange(1, 30);

        await app.ScanQrCommand.ExecuteAsync(null);
        app.Codes.Should().ContainSingle();
        app.Message.Should().Contain("already here");

        _phone.Scanned = "https://example.com/not-a-code";
        await app.ScanQrCommand.ExecuteAsync(null);
        app.Message.Should().Contain("no sign-in code");

        _phone.Scanned = null;
        await app.ScanQrCommand.ExecuteAsync(null);
        app.Codes.Should().ContainSingle();
    }

    [Fact]
    public async Task A_Google_Authenticator_export_QR_code_brings_its_accounts()
    {
        byte[] Bytes(int field, byte[] value) => [(byte)((field << 3) | 2), (byte)value.Length, .. value];
        byte[] Number(int field, byte value) => [(byte)(field << 3), value];
        byte[] Account(string issuer) => [.. Bytes(1, "0123456789"u8.ToArray()), .. Bytes(2, System.Text.Encoding.UTF8.GetBytes(issuer + ":me")),
            .. Bytes(3, System.Text.Encoding.UTF8.GetBytes(issuer)), .. Number(4, 1), .. Number(5, 1), .. Number(6, 2)];
        byte[] payload = [.. Bytes(1, Account("Mail")), .. Bytes(1, Account("Shop")), .. Number(2, 1)];
        var app = await NewPhoneVaultAsync();

        await app.AddScannedAsync("otpauth-migration://offline?data=" + Uri.EscapeDataString(Convert.ToBase64String(payload)));

        app.Codes.Select(c => c.Issuer).Should().Equal("Mail", "Shop");
        app.Message.Should().Be("Added 2 accounts.");
    }

    [Fact]
    public async Task Leaving_the_app_from_the_camera_locks_and_close_locks_too()
    {
        var app = await NewPhoneVaultAsync();
        _phone.IsOnScreen = false;
        await app.ScanQrCommand.ExecuteAsync(null);
        app.IsUnlocked.Should().BeFalse();

        _phone.IsOnScreen = true;
        await UnlockedAsync(app);
        app.ExitCommand.Execute(null);
        app.IsUnlocked.Should().BeFalse();
        _phone.Exited.Should().BeTrue();
    }

    [Fact]
    public async Task The_phone_joins_by_the_computers_QR_code_and_PIN()
    {
        var key = SyncCode.NewKey();
        await ComputerSyncAsync(new VaultContents
        {
            Accounts = [GitHub()],
            Sync = new SyncSettings { Folder = _syncFolder, Key = Convert.ToBase64String(key) },
        });
        var info = new PairingInfo { WebDavUrl = Server, WebDavUser = "me", WebDavPassword = "pw", Key = Convert.ToBase64String(key), ExpiresUtc = Now + PairingCode.Lifetime };
        var qr = PairingCode.Create(info, "24681357", FastKdf);
        var app = await NewPhoneVaultAsync();

        _phone.Scanned = qr;
        await app.ScanQrCommand.ExecuteAsync(null); // scanned from the codes screen: it goes to Sync
        app.ShowSync.Should().BeTrue();
        app.IsAskingPin.Should().BeTrue();

        app.PairingPin = "1111 1111";
        await app.ConfirmPairingCommand.ExecuteAsync(null);
        app.SyncStatus.Should().Contain("4 tries left");
        app.HasSync.Should().BeFalse();

        app.PairingPin = "2468 1357";
        await app.ConfirmPairingCommand.ExecuteAsync(null);
        app.HasSync.Should().BeTrue(app.SyncStatus);
        app.IsAskingPin.Should().BeFalse();
        app.Codes.Select(c => c.Issuer).Should().Equal("GitHub");
        app.WebDavPassword.Should().BeEmpty();
        File.ReadAllText(Path.Combine(_phone.DataFolder, "mobile-settings.json")).Should().Contain(info.DeviceId.ToString()).And.NotContain("pw");
        app.Devices.Should().ContainSingle().Which.Should().Be(new DeviceLine("Test phone", app.Devices[0].Detail, IsThisPhone: true),
            "the phone adds itself to the list with the id the computer gave it");
        app.Devices[0].Detail.Should().StartWith("Phone");
        await WaitForSyncAsync(app);
    }

    [Fact]
    public async Task Five_wrong_PINs_drop_the_scanned_code()
    {
        var info = new PairingInfo { WebDavUrl = Server, Key = Convert.ToBase64String(SyncCode.NewKey()), ExpiresUtc = Now + PairingCode.Lifetime };
        var app = await NewPhoneVaultAsync();
        app.StartPairing(PairingCode.Create(info, "24681357", FastKdf));
        for (var i = 0; i < MainViewModel.MaxPinTries; i++)
        {
            app.PairingPin = "00000000";
            await app.ConfirmPairingCommand.ExecuteAsync(null);
        }

        app.IsAskingPin.Should().BeFalse();
        app.SyncStatus.Should().Contain("Too many wrong PINs");
        app.PairingPin = "24681357";
        await app.ConfirmPairingCommand.ExecuteAsync(null);
        app.HasSync.Should().BeFalse();
    }

    private static string RepoFile(string relative, [System.Runtime.CompilerServices.CallerFilePath] string here = "")
        => Path.Combine(Path.GetDirectoryName(here)!, "..", "..", relative);

    private static Dictionary<string, string> SpanishLines() => LanguageLines("es");

    private static Dictionary<string, string> LanguageLines(string code) => File.ReadAllLines(RepoFile($"src/MasterSafe.Mobile/Languages/{code}.txt"))
        .Where(l => l.Length > 0 && l[0] != '#' && l.Contains(" => ", StringComparison.Ordinal))
        .ToDictionary(l => l[..l.IndexOf(" => ", StringComparison.Ordinal)], l => l[(l.IndexOf(" => ", StringComparison.Ordinal) + 4)..]);

    [Fact]
    public void Every_text_of_the_phone_screens_has_a_Spanish_translation()
    {
        var spanish = SpanishLines();
        var texts = new SortedSet<string>(StringComparer.Ordinal);
        var xaml = File.ReadAllText(RepoFile("src/MasterSafe.Mobile/Views/MainView.axaml"));
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(xaml,
                     @"\s(Text|Content|PlaceholderText|AutomationProperties\.Name)=""([^""{][^""]*)"""))
        {
            texts.Add(m.Groups[2].Value);
        }

        // Plain messages in the screens' code, and the Android screens' own texts.
        var code = Directory.GetFiles(RepoFile("src/MasterSafe.Mobile/ViewModels"), "*.cs")
            .Concat(Directory.GetFiles(RepoFile("src/MasterSafe.Android"), "*.cs")).Select(File.ReadAllText);
        foreach (var source in code)
        {
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(source,
                         @"(?:Message|SyncStatus|Say\(|Loc\.T\()\s*=?\s*""([^""]+)"""))
            {
                texts.Add(m.Groups[1].Value);
            }
        }

        // Names and links stay as they are.
        texts.ExceptWith(["MasterSafe Authenticator", "English", "Español", "Suomi", "otpauth://totp/…", "MasterSafe"]);
        texts.Should().HaveCountGreaterThan(60);
        texts.Where(t => !spanish.ContainsKey(t)).Should().BeEmpty("every phone text needs a line in Languages/es.txt");
        var finnish = LanguageLines("fi");
        texts.Where(t => !finnish.ContainsKey(t)).Should().BeEmpty("every phone text needs a line in Languages/fi.txt");
        finnish.Keys.Should().BeEquivalentTo(spanish.Keys, "both languages translate the same texts");
    }

    [Fact]
    public void Spanish_messages_keep_their_changing_parts()
    {
        foreach (var (english, spanish) in SpanishLines().Concat(LanguageLines("fi")))
        {
            var parts = System.Text.RegularExpressions.Regex.Matches(english, @"\{\d\}").Select(m => m.Value).Order();
            System.Text.RegularExpressions.Regex.Matches(spanish, @"\{\d\}").Select(m => m.Value).Order()
                .Should().Equal(parts, english);
            spanish.Should().NotBeNullOrWhiteSpace(english);
        }
    }

    [Fact]
    public void The_look_and_colour_chosen_in_Settings_are_kept_and_unknown_ones_ignored()
    {
        var app = NewApp();
        app.ThemeMode.Should().Be("System");
        app.ThemeColour.Should().Be("Teal");

        app.ChooseThemeCommand.Execute("Purple");
        app.ChooseColourCommand.Execute("Red");
        app.ThemeMode.Should().Be("System");
        app.ThemeColour.Should().Be("Teal");

        app.ChooseThemeCommand.Execute("Dark");
        app.ChooseColourCommand.Execute("Blue");
        var again = NewApp();
        again.ThemeMode.Should().Be("Dark");
        again.ThemeColour.Should().Be("Blue");
        again.CanChooseColour.Should().BeTrue();
        again.ChooseThemeCommand.Execute("HighContrast");
        again.CanChooseColour.Should().BeFalse("high contrast has its own colours");

        MobileTheme.VariantFor("System", "Blue", systemIsDark: true).Should().Be(MobileTheme.BlueDark);
        MobileTheme.VariantFor("Light", "Blue", systemIsDark: true).Should().Be(MobileTheme.BlueLight);
        MobileTheme.VariantFor("Dark", "Teal", systemIsDark: false).Should().Be(Avalonia.Styling.ThemeVariant.Dark);
        MobileTheme.VariantFor("HighContrast", "Blue", systemIsDark: false).Should().Be(MobileTheme.HighContrast);
        MobileTheme.VariantFor(null, null, systemIsDark: false).Should().Be(Avalonia.Styling.ThemeVariant.Light);
    }

    [Fact]
    public void More_opens_its_menu_and_its_pages_and_a_tab_goes_back_to_the_menu()
    {
        var app = NewApp();
        app.OpenMoreCommand.Execute(MainViewModel.MoreScreen.Help);
        app.ShowMore.Should().BeTrue();
        app.ShowHelp.Should().BeTrue();
        app.ShowMoreMenu.Should().BeFalse();
        app.Title.Should().Be("Help");

        app.OpenMoreCommand.Execute(MainViewModel.MoreScreen.Settings);
        app.ShowSettings.Should().BeTrue();
        app.ShowHelp.Should().BeFalse();

        app.ShowCommand.Execute(MainViewModel.Screen.Codes);
        app.ShowCommand.Execute(MainViewModel.Screen.More);
        app.ShowMoreMenu.Should().BeTrue();
        app.Title.Should().Be("More");
    }

    [Fact]
    public void The_language_chosen_in_More_is_kept_and_used_by_the_screens()
    {
        try
        {
            var app = NewApp();
            app.Language.Should().Be("System");
            app.ChooseLanguageCommand.Execute("xx");
            app.Language.Should().Be("System");

            var rebuilt = 0;
            app.LanguageChanged += (_, _) => rebuilt++;
            app.ChooseLanguageCommand.Execute("es");
            rebuilt.Should().Be(1);
            Loc.Current.Should().Be("es");
            Loc.T("Sync now").Should().Be("Sincronizar ahora");
            Loc.T("Copied the GitHub code. It is removed from the clipboard in 30 seconds.")
                .Should().Be("Se copió el código de GitHub. Se borra del portapapeles en 30 segundos.");
            Loc.T("Something no file has").Should().Be("Something no file has");

            // A new start reads the choice; the phone's own language counts only for System.
            NewApp().Language.Should().Be("es");
            MobileSettings.Read(Path.Combine(_phone.DataFolder, MobileSettings.FileName)).Language.Should().Be("es");
            Loc.Resolve("System", "es").Should().Be("es");
            Loc.Resolve("System", "de").Should().Be("en");
            Loc.Resolve("System", "fi").Should().Be("fi");
            app.ChooseLanguageCommand.Execute("fi");
            Loc.T("Sync now").Should().Be("Synkronoi nyt");
            Loc.Resolve("en", "es").Should().Be("en");
        }
        finally
        {
            Loc.Use("en");
        }
    }

    [Fact]
    public void A_text_box_hint_and_its_accessible_name_are_translated_but_what_is_typed_is_not()
    {
        HeadlessUi.Run(() =>
        {
            try
            {
                Loc.Install();
                Loc.Use("es");
                var box = new Avalonia.Controls.TextBox { PlaceholderText = "Title, for example GitHub" };
                Avalonia.Automation.AutomationProperties.SetName(box, "https://… (WebDAV folder)");
                box.Text = "Title, for example GitHub";

                box.PlaceholderText.Should().Be("Título, por ejemplo GitHub", "screen readers read the hint as the field's name");
                Avalonia.Automation.AutomationProperties.GetName(box).Should().Be("https://… (carpeta WebDAV)");
                box.Text.Should().Be("Title, for example GitHub", "what the person types is theirs");
            }
            finally
            {
                Loc.Use("en");
            }
        });
    }

    [Fact]
    public async Task A_second_vault_has_its_own_accounts_password_and_fingerprint_unlock()
    {
        var app = await NewPhoneVaultAsync();
        app.AddIssuer = "Main account";
        app.AddSecret = "JBSWY3DPEHPK3PXP";
        await app.AddAccountCommand.ExecuteAsync(null);
        await app.TurnOnQuickUnlockCommand.ExecuteAsync(null);
        app.HasManyVaults.Should().BeFalse();

        // Adding a vault locks the first and shows the first screen for the new one.
        app.OpenVaultsCommand.Execute(null);
        app.Vaults.Should().ContainSingle().Which.IsCurrent.Should().BeTrue();
        await app.AddVaultCommand.ExecuteAsync(null);
        app.IsUnlocked.Should().BeFalse();
        app.ShowStart.Should().BeTrue();
        app.HasQuickUnlock.Should().BeFalse("the new vault has none yet");
        app.StartCreateCommand.Execute(null);
        app.Password = app.ConfirmPassword = "another long master password";
        await app.CreateVaultCommand.ExecuteAsync(null);
        app.IsUnlocked.Should().BeTrue(app.Message);
        app.Codes.Should().BeEmpty("the accounts of the first vault are not here");
        app.VaultNameText = "  Work\u0007 ";
        app.RenameVaultCommand.Execute(null);
        app.VaultName.Should().Be("Work");
        await app.TurnOnQuickUnlockCommand.ExecuteAsync(null);
        var second = app.Vaults.Single(v => v.IsCurrent).Id;
        _phone.Quick.Slots.Should().Equal(PhoneVault.MainId, second);
        File.Exists(Path.Combine(_phone.DataFolder, "vaults", second, "vault.sauth")).Should().BeTrue();

        // Back to the first: its own password, its accounts, and its fingerprint unlock still works.
        await app.OpenVaultCommand.ExecuteAsync(app.Vaults.Single(v => v.Id == PhoneVault.MainId));
        app.IsUnlocked.Should().BeFalse("opening another vault locks the open one");
        app.ShowUnlock.Should().BeTrue();
        app.HasManyVaults.Should().BeTrue();
        app.Password = "another long master password";
        await app.UnlockCommand.ExecuteAsync(null);
        app.IsUnlocked.Should().BeFalse("each vault has its own password");
        await app.QuickUnlockCommand.ExecuteAsync(null);
        app.IsUnlocked.Should().BeTrue(app.Message);
        app.Codes.Select(c => c.Issuer).Should().Equal("Main account");

        // A new start opens the one chosen last, and autofill uses it too.
        app.Lock();
        var again = NewApp();
        await Task.Delay(50);
        again.VaultName.Should().Be(PhoneVault.NewMain().Name);
        (await Autofill.OpenAsync(_phone.DataFolder, _phone.Quick)).Result.Should().Be(AutofillOpen.Opened);
        _phone.Quick.Slots[^1].Should().Be(PhoneVault.MainId);

        // Removing the second deletes its file and its hardware key only.
        _phone.Quick.ResetSlots.Clear();
        again.OpenVaultsCommand.Execute(null);
        again.AskRemoveVaultCommand.Execute(again.Vaults.Single(v => v.Id == second));
        again.RemoveVaultQuestion.Should().Contain("Work");
        await again.ConfirmRemoveVaultCommand.ExecuteAsync(null);
        Directory.Exists(Path.Combine(_phone.DataFolder, "vaults", second)).Should().BeFalse();
        _phone.Quick.ResetSlots.Should().Equal(second);
        again.Vaults.Should().ContainSingle().Which.Id.Should().Be(PhoneVault.MainId);
        File.Exists(Path.Combine(_phone.DataFolder, "quick-unlock.bin")).Should().BeTrue();
    }

    [Fact]
    public async Task Settings_from_before_the_vault_list_keep_the_key_file_and_odd_entries_are_ignored()
    {
        var settingsPath = Path.Combine(_phone.DataFolder, MobileSettings.FileName);
        Directory.CreateDirectory(_phone.DataFolder);
        File.WriteAllText(settingsPath, """{"KeyFileBookmark":"kf","KeyFileName":"my.mskey"}""");
        var old = PhoneVault.All(MobileSettings.Read(settingsPath)).Single();
        old.Id.Should().Be(PhoneVault.MainId);
        old.KeyFileName.Should().Be("my.mskey");
        old.FolderIn(_phone.DataFolder).Should().Be(_phone.DataFolder, "the first vault stays where it always was");

        // A settings file changed by hand cannot point a vault outside the app's folder.
        File.WriteAllText(settingsPath, """{"Vaults":[{"Id":"../../x","Name":"Bad"},{"Id":"main","Name":""},{"Id":"main","Name":"Twice"}],"CurrentVault":"../../x"}""");
        var list = PhoneVault.All(MobileSettings.Read(settingsPath));
        list.Should().ContainSingle().Which.Id.Should().Be(PhoneVault.MainId);
        PhoneVault.Current(MobileSettings.Read(settingsPath)).Id.Should().Be(PhoneVault.MainId);

        // Bringing a file never replaces a vault that is already here.
        await ComputerVaultAsync();
        var app = await NewPhoneVaultAsync();
        app.Lock();
        var before = await File.ReadAllBytesAsync(Path.Combine(_phone.DataFolder, "vault.sauth"));
        await app.ImportVaultCommand.ExecuteAsync(null);
        (await File.ReadAllBytesAsync(Path.Combine(_phone.DataFolder, "vault.sauth"))).Should().Equal(before);
    }

    [Fact]
    public async Task The_clipboard_time_can_be_chosen_and_Samsung_phones_are_warned_about_their_history()
    {
        await ComputerVaultAsync();
        var app = NewApp();
        await app.ImportVaultCommand.ExecuteAsync(null);
        await UnlockedAsync(app);
        app.ClipboardSeconds.Should().Be(30, "30 seconds unless chosen");
        app.KeepsClipboardHistory.Should().BeFalse();
        app.ChooseClipboardTimeCommand.Execute("5");
        app.ClipboardSeconds.Should().Be(30, "only the times offered");
        app.ChooseClipboardTimeCommand.Execute("120");
        app.ClipboardChoice.Should().Be("120");
        NewApp().ClipboardSeconds.Should().Be(120, "the choice is kept");

        app.CopyCommand.Execute(app.Codes.Single(c => c.Issuer == "GitHub"));
        app.Message.Should().EndWith("in 120 seconds.");
        app.ClipboardText.Should().Be("The clipboard clears in 120 s.");
        _now += TimeSpan.FromSeconds(60);
        app.Tick();
        app.ClipboardFraction.Should().BeApproximately(0.5, 0.001);
        app.IsClipboardCounting.Should().BeTrue("a minute in, two are not up");

        _phone.KeepsClipboardHistory = true;
        app.KeepsClipboardHistory.Should().BeTrue();
    }

    [Fact]
    public async Task With_a_lock_delay_a_code_can_be_pasted_elsewhere_but_the_screen_off_locks_at_once()
    {
        var app = await NewPhoneVaultAsync();
        app.LockDelaySeconds.Should().Be(0, "at once unless chosen");
        app.ChooseLockDelayCommand.Execute("7");
        app.LockDelaySeconds.Should().Be(0, "only the times offered");
        app.ChooseLockDelayCommand.Execute("30");
        app.LockDelayChoice.Should().Be("30");
        NewApp().LockDelaySeconds.Should().Be(30, "the choice is kept");

        _phone.Clipboard = "123456";
        app.OnBackground();
        app.IsUnlocked.Should().BeTrue("there are 30 seconds to paste the code");
        _phone.Clipboard.Should().Be("123456");
        app.OnForeground();
        await Task.Delay(50);
        app.IsUnlocked.Should().BeTrue();

        app.OnBackground(screenOff: true);
        app.IsUnlocked.Should().BeFalse("turning the screen off locks at once");
        _phone.Clipboard.Should().BeNull();
    }

    [Fact]
    public void Codes_are_found_for_a_password_or_a_site_but_not_for_another_site()
    {
        var github = GitHub();
        var bank = new OtpAccount { Issuer = "bank.co.uk", Label = "me", Secret = "GEZDGNBVGY3TQOJQ" };
        var counter = new OtpAccount { Issuer = "GitHub", Label = "old", Secret = "GEZDGNBVGY3TQOJQ", Type = OtpType.Hotp };
        var accounts = new[] { github, bank, counter };

        SiteCodes.ForEntry(accounts, new PasswordEntry { Title = "Git Hub", Password = SecretText.From("x") }).Should().Equal(github);
        SiteCodes.ForEntry(accounts, new PasswordEntry { Title = "Work", Url = "https://www.github.com/login", Password = SecretText.From("x") })
            .Should().Equal([github], "the site's name counts, and counter-based codes are left out");
        SiteCodes.ForSite(accounts, "online.bank.co.uk", null).Should().Equal(bank);
        SiteCodes.ForSite(accounts, null, "com.github.android").Should().Equal(github);
        SiteCodes.ForSite(accounts, "github.com.evil.example", null).Should().BeEmpty("another site gets nothing");
        SiteCodes.ForSite(accounts, null, "com.android.chrome").Should().BeEmpty();
    }

    [Fact]
    public async Task Passwords_can_be_added_changed_with_history_and_deleted_on_the_phone()
    {
        var app = await NewPhoneVaultAsync();
        app.AddIssuer = "GitHub";
        app.AddSecret = "JBSWY3DPEHPK3PXP";
        await app.AddAccountCommand.ExecuteAsync(null);

        app.NewPasswordCommand.Execute(null);
        app.IsEditingPassword.Should().BeTrue();
        app.EditTitle = "GitHub";
        app.EditUserName = "me";
        app.EditUrl = "https://github.com";
        await app.SavePasswordCommand.ExecuteAsync(null);
        app.Message.Should().Contain("required", "a sign-in needs its password");
        app.GeneratePasswordCommand.Execute(null);
        var first = app.EditPassword;
        first.Length.Should().BeGreaterThanOrEqualTo(16);
        await app.SavePasswordCommand.ExecuteAsync(null);
        app.IsEditingPassword.Should().BeFalse(app.Message);
        app.OpenTitle.Should().Be("GitHub");
        app.OpenCodes.Should().ContainSingle("the open password shows the code of its site");
        app.OpenCodes[0].Code.Replace(" ", string.Empty, StringComparison.Ordinal).Should().Be(GitHub().GenerateCode(Now));

        app.EditOpenPasswordCommand.Execute(null);
        app.EditPassword.Should().Be(first);
        app.EditPassword = "a new password 123";
        await app.SavePasswordCommand.ExecuteAsync(null);

        // Kept after locking, with the old password in its history.
        app.Lock();
        await UnlockedAsync(app);
        var saved = app.Passwords.Single().Entry;
        saved.Password.Reveal().Should().Be("a new password 123");
        saved.History.Should().ContainSingle().Which.Password.Reveal().Should().Be(first);

        app.OpenEntryCommand.Execute(app.Passwords.Single());
        app.AskDeletePasswordCommand.Execute(null);
        await app.ConfirmDeletePasswordCommand.ExecuteAsync(null);
        app.Passwords.Should().BeEmpty("it went to the recycle bin");
    }

    [Fact]
    public async Task Autofill_saves_a_new_sign_in_and_updates_a_changed_password_only_after_the_fingerprint()
    {
        var app = await NewPhoneVaultAsync();
        await app.TurnOnQuickUnlockCommand.ExecuteAsync(null);
        app.Lock();

        _phone.Quick.Cancel = true;
        (await Autofill.SaveAsync(_phone.DataFolder, _phone.Quick, "example.com", "me", SecretText.From("pass-1"), "https://example.com", Now))
            .Should().Be(AutofillOpen.Cancelled);
        _phone.Quick.Cancel = false;
        (await Autofill.SaveAsync(_phone.DataFolder, _phone.Quick, "example.com", "me", SecretText.From("pass-1"), "https://example.com", Now))
            .Should().Be(AutofillOpen.Opened);
        (await Autofill.SaveAsync(_phone.DataFolder, _phone.Quick, "Example", "ME", SecretText.From("pass-2"), "https://www.example.com", Now))
            .Should().Be(AutofillOpen.Opened);
        await Autofill.SaveAsync(_phone.DataFolder, _phone.Quick, "Example", "me", SecretText.From("pass-2"), "https://example.com", Now);

        var opened = await Autofill.OpenAsync(_phone.DataFolder, _phone.Quick);
        var entry = opened.Passwords.Should().ContainSingle("the same site and user name is the same sign-in").Which;
        entry.Title.Should().Be("example.com");
        entry.Password.Reveal().Should().Be("pass-2");
        entry.History.Should().ContainSingle().Which.Password.Reveal().Should().Be("pass-1");

        // Saved from an app with no web address: it belongs to that app only, and saving again updates it.
        var address = Autofill.AppAddress("com.example.notes");
        await Autofill.SaveAsync(_phone.DataFolder, _phone.Quick, "Notes", "me", SecretText.From("app-1"), address, Now);
        await Autofill.SaveAsync(_phone.DataFolder, _phone.Quick, "Notes", "me", SecretText.From("app-2"), address, Now);
        var passwords = (await Autofill.OpenAsync(_phone.DataFolder, _phone.Quick)).Passwords;
        passwords.Should().HaveCount(2);
        Autofill.Matches(passwords, null, "com.example.notes").First().Password.Reveal().Should().Be("app-2");
        Autofill.Matches(passwords, null, "com.example.other").Should().ContainSingle().Which.Title.Should().Be("example.com");
        Autofill.Matches(passwords, "notes.example", "com.android.chrome").Should().BeEmpty("an app's sign-in is not a site's");
    }

    private sealed class Phone(string folder) : IMobilePlatform
    {
        public string DataFolder { get; } = folder;
        public string? Clipboard { get; set; }
        public List<string> Opened { get; } = [];
        public FakeQuickUnlock Quick { get; } = new();
        public IQuickUnlock? QuickUnlock => Quick;
        public void CopySecret(string text) => Clipboard = text;
        public void ClearClipboard() => Clipboard = null;
        public void OpenUrl(string url) => Opened.Add(url);
        public bool CanScanQr => true;
        public string? Scanned { get; set; }
        public bool IsOnScreen { get; set; } = true;
        public bool Exited { get; private set; }
        public Task<string?> ScanQrAsync() => Task.FromResult(Scanned);
        public void Exit() => Exited = true;

        public string DeviceName => "Test phone";
        public bool KeepsClipboardHistory { get; set; }
    }

    // Stands in for the phone's secure hardware: XOR with a key that "lives" here.
    private sealed class FakeQuickUnlock : IQuickUnlock
    {
        private readonly byte[] _pad = System.Security.Cryptography.RandomNumberGenerator.GetBytes(64);
        public bool Cancel { get; set; }
        public bool Invalidated { get; set; }
        public byte[]? LastSecret { get; private set; }
        public Action? DuringPrompt { get; set; }
        public bool IsSupported => true;

        public List<string> Slots { get; } = [];

        public Task<byte[]?> ProtectAsync(string slot, byte[] secret, string title)
        {
            Slots.Add(slot);
            LastSecret = secret.ToArray();
            return Task.FromResult<byte[]?>(Cancel ? null : Xor(secret));
        }

        public Task<byte[]?> UnprotectAsync(string slot, byte[] blob, string title)
        {
            Slots.Add(slot);
            DuringPrompt?.Invoke();
            if (Invalidated)
            {
                throw new QuickUnlockInvalidatedException();
            }

            return Task.FromResult<byte[]?>(Cancel ? null : Xor(blob));
        }

        public List<string> ResetSlots { get; } = [];

        public void Reset(string slot) => ResetSlots.Add(slot);

        private byte[] Xor(byte[] data) => data.Select((b, i) => (byte)(b ^ _pad[i])).ToArray();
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
