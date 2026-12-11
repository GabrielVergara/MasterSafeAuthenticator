// File:    SecretTextTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Text;
using System.Text.Json;
using FluentAssertions;
using MasterSafe.Core;
using Xunit;

namespace MasterSafe.Tests;

// ForgetAll changes state shared by every secret, so these tests do not run in parallel with the others that use it.
[Collection(SecretTextCollection.Name)]
public sealed class SecretTextTests
{
    private sealed record Holder(SecretText Secret, string Name);

    [Theory]
    [InlineData("hunter2")]
    [InlineData("ñandú €100 🔑 \"quoted\" \\ back\nslash")]
    [InlineData("a")]
    public void Round_trips_the_text(string text)
    {
        var secret = SecretText.From(text);

        secret.Reveal().Should().Be(text);
        secret.Length.Should().Be(text.Length);
        secret.IsEmpty.Should().BeFalse();
        secret.Use(span => span.SequenceEqual(text)).Should().BeTrue();
    }

    [Fact]
    public void Empty_and_null_are_the_empty_secret()
    {
        SecretText.From((string?)null).Should().BeSameAs(SecretText.Empty);
        SecretText.From(string.Empty).Should().BeSameAs(SecretText.Empty);
        SecretText.Empty.Reveal().Should().BeEmpty();
        SecretText.Empty.ToString().Should().BeEmpty();
    }

    [Fact]
    public void The_text_is_not_kept_in_memory_as_plain_bytes()
    {
        var secret = SecretText.From("Correct-Horse-Battery-Staple");
        var field = typeof(SecretText).GetField("_sealed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var stored = (byte[])field.GetValue(secret)!;

        stored.AsSpan().IndexOf(Encoding.Unicode.GetBytes("Correct-Horse")).Should().Be(-1);
        stored.AsSpan().IndexOf(Encoding.UTF8.GetBytes("Correct-Horse")).Should().Be(-1);
    }

    [Fact]
    public void Equal_texts_are_equal_and_share_a_hash()
    {
        SecretText a = "same", b = "same", c = "other";

        (a == b).Should().BeTrue();
        a.GetHashCode().Should().Be(b.GetHashCode());
        (a == c).Should().BeFalse();
        a.Equals(null).Should().BeFalse();
        new[] { a, b, c }.Distinct().Should().HaveCount(2);
    }

    [Fact]
    public void ToString_never_shows_the_text()
    {
        SecretText secret = "do-not-log-me";

        secret.ToString().Should().NotContain("log");
        $"{secret}".Should().NotContain("log");
    }

    [Fact]
    public void ForgetAll_makes_older_secrets_unreadable()
    {
        SecretText before = "before the lock";

        SecretText.ForgetAll();

        before.IsExpired.Should().BeTrue();
        before.Invoking(s => s.Reveal()).Should().Throw<InvalidOperationException>();
        SecretText.Empty.IsExpired.Should().BeFalse();
        SecretText after = "after the lock";
        after.Reveal().Should().Be("after the lock");
        after.IsExpired.Should().BeFalse();
    }

    [Fact]
    public void Json_keeps_the_vault_format_an_ordinary_string()
    {
        var holder = new Holder("päss \"x\" €", "n");

        var json = JsonSerializer.Serialize(holder);
        json.Should().Be(JsonSerializer.Serialize(new { Secret = "päss \"x\" €", Name = "n" }));

        var back = JsonSerializer.Deserialize<Holder>(json)!;
        back.Secret.Reveal().Should().Be("päss \"x\" €");
        back.Name.Should().Be("n");
    }

    [Theory]
    [InlineData("""{"Secret":null,"Name":"n"}""")]
    [InlineData("""{"Secret":"","Name":"n"}""")]
    public void Json_null_or_empty_reads_as_empty(string json)
        => JsonSerializer.Deserialize<Holder>(json)!.Secret.Should().BeSameAs(SecretText.Empty);

    [Theory]
    [InlineData("""{"Secret":5,"Name":"n"}""")]
    [InlineData("""{"Secret":{},"Name":"n"}""")]
    public void Json_that_is_not_a_string_is_refused(string json)
        => FluentActions.Invoking(() => JsonSerializer.Deserialize<Holder>(json)).Should().Throw<JsonException>();

    [Fact]
    public void Json_escapes_are_decoded()
        => JsonSerializer.Deserialize<Holder>("""{"Secret":"añ\n\"b\"","Name":"n"}""")!.Secret.Reveal().Should().Be("añ\n\"b\"");
}

/// <summary>Runs the tests that call <see cref="SecretText.ForgetAll"/> on their own.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SecretTextCollection
{
    public const string Name = "SecretText";
}

/// <summary>Locking the vault makes the passwords read before the lock unreadable; the next unlock reads them again.</summary>
[Collection(SecretTextCollection.Name)]
public sealed class LockForgetsSecretsTests : IDisposable
{
    private const string Password = "a long test master password";

    private static readonly MasterSafe.Crypto.Argon2Parameters FastKdf = new()
    {
        MemorySizeKib = 8192,
        Iterations = 1,
        DegreeOfParallelism = 1,
        KeyLength = 32,
    };

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ms-forget-" + Guid.NewGuid().ToString("N"));

    public LockForgetsSecretsTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task Lock_wipes_the_key_so_old_copies_cannot_be_read()
    {
        var paths = new MasterSafe.App.Services.AppPaths(Path.Combine(_folder, "data"));
        Directory.CreateDirectory(paths.DataFolder);
        var settings = new MasterSafe.App.Services.SettingsStore(paths.SettingsPath);
        var repository = new MasterSafe.Crypto.SwitchableVaultRepository(paths.DefaultVaultPath);
        var hybrid = MasterSafe.PostQuantum.PostQuantumProviderFactory.CreateHybrid();
        var encryption = new MasterSafe.Crypto.AesGcmEncryptionService();
        var services = new MasterSafe.App.Services.AppServices(
            paths, new MasterSafe.App.Services.VaultCatalog(paths, repository, settings), settings, new NoDialogs(),
            new MasterSafe.Backup.RecoveryKeyService(encryption, new MasterSafe.Crypto.MasterPasswordService(), hybrid, FastKdf),
            new MasterSafe.Backup.RecipientBackupService(encryption, hybrid));
        (services.ForgetSecrets == SecretText.ForgetAll).Should().BeTrue("the app wipes secrets on lock unless a test turns it off");
        var vault = new MasterSafe.Crypto.VaultService(repository, encryption, new MasterSafe.Crypto.MasterPasswordService(), FastKdf);
        await vault.CreateAsync(Password);

        var shell = new MasterSafe.App.ViewModels.MainWindowViewModel(vault, services: services);
        await shell.UnlockVaultAsync(Password);
        shell.Passwords.Title = "Mail";
        shell.Passwords.Password = "mail-password";
        shell.Passwords.SaveCommand.Execute(null);
        await shell.PersistAsync();
        var before = shell.Passwords.Snapshot().Single().Password;

        shell.LockNow();

        before.IsExpired.Should().BeTrue();
        before.Invoking(p => p.Reveal()).Should().Throw<InvalidOperationException>();

        await shell.UnlockVaultAsync(Password);
        shell.Passwords.Snapshot().Single().Password.Reveal().Should().Be("mail-password");
    }
}

public sealed class StrengthFromSecretTests
{
    [Theory]
    [InlineData("password123")]
    [InlineData("abcabcabcabc")]
    [InlineData("correct horse battery staple")]
    [InlineData("Tr0ub4dor&3")]
    [InlineData("GitHub-me-secret")]
    [InlineData("ñandú-€-🔑-long-enough-phrase")]
    public void The_stored_password_scores_like_the_text(string text)
        => PasswordStrength.Evaluate(SecretText.From(text), "GitHub", "me").Should().Be(PasswordStrength.Evaluate(text, "GitHub", "me"));
}

/// <summary>A copied secret is still recognised and cleared after the lock has wiped the secrets' key.</summary>
[Collection(SecretTextCollection.Name)]
public sealed class ClipboardAfterLockTests
{
    [Fact]
    public async Task The_copy_is_cleared_after_ForgetAll_and_something_else_is_left_alone()
    {
        Func<Task>? fire = null;
        var scheduler = new MasterSafe.App.Services.ClipboardClearScheduler((_, action) =>
        {
            fire = action;
            return new Stop();
        });
        string? clipboard = "copied-secret";
        scheduler.Schedule(SecretText.From("copied-secret"), () => Task.FromResult<string?>(clipboard), () =>
        {
            clipboard = null;
            return Task.CompletedTask;
        });

        SecretText.ForgetAll();
        await fire!();
        clipboard.Should().BeNull("the copy is recognised by its salted hash, not by the wiped key");

        clipboard = "something the user copied";
        scheduler.Schedule(SecretText.From("copied-secret"), () => Task.FromResult<string?>(clipboard), () =>
        {
            clipboard = null;
            return Task.CompletedTask;
        });
        await scheduler.ClearNowAsync();
        clipboard.Should().Be("something the user copied");
    }

    private sealed class Stop : IDisposable
    {
        public void Dispose()
        {
        }
    }
}

/// <summary>The editors keep a stored secret as a SecretText until the user edits or reveals it.</summary>
public sealed class EditorsKeepSecretsStoredTests
{
    private static MasterSafe.App.ViewModels.PasswordsViewModel Vm(params PasswordEntry[] entries)
    {
        var vm = new MasterSafe.App.ViewModels.PasswordsViewModel();
        vm.Load(entries);
        return vm;
    }

    [Fact]
    public void Opening_and_saving_an_entry_keeps_the_password_without_making_a_string()
    {
        var vm = Vm(new PasswordEntry
        {
            Title = "Mail",
            Password = "kept-password-123",
            Fields = [new CustomField { Name = "PIN", Value = "4321", IsSecret = true }, new CustomField { Name = "Note", Value = "plain" }],
        });

        vm.EditCommand.Execute(vm.ActiveSnapshot().Single());

        vm.Password.Should().BeEmpty("the box only shows dots");
        vm.StoredPassword!.Length.Should().Be("kept-password-123".Length);
        vm.StrengthText.Should().NotBeEmpty("the strength is worked out from the stored password");
        vm.FormFields[0].Value.Should().BeEmpty();
        vm.FormFields[0].StoredValue.Should().NotBeNull();
        vm.FormFields[1].Value.Should().Be("plain", "a value that is not hidden is shown as text");

        vm.Notes = "changed only the notes";
        vm.SaveCommand.Execute(null);

        var saved = vm.ActiveSnapshot().Single();
        saved.Password.Reveal().Should().Be("kept-password-123");
        saved.Fields[0].Value.Reveal().Should().Be("4321");
        saved.Fields[1].Value.Reveal().Should().Be("plain");
    }

    [Fact]
    public void Typing_replaces_the_stored_password_and_unhiding_a_field_shows_it()
    {
        var vm = Vm(new PasswordEntry { Title = "Mail", Password = "old", Fields = [new CustomField { Name = "PIN", Value = "4321", IsSecret = true }] });
        vm.EditCommand.Execute(vm.ActiveSnapshot().Single());

        vm.Password = "brand-new-password";
        vm.StoredPassword.Should().BeNull();
        vm.FormFields[0].IsSecret = false;
        vm.FormFields[0].Value.Should().Be("4321");
        vm.FormFields[0].StoredValue.Should().BeNull();
        vm.SaveCommand.Execute(null);

        var saved = vm.ActiveSnapshot().Single();
        saved.Password.Reveal().Should().Be("brand-new-password");
        saved.Fields[0].Value.Reveal().Should().Be("4321");
        saved.Fields[0].IsSecret.Should().BeFalse();
    }

    [Fact]
    public void The_account_editor_keeps_the_key_stored()
    {
        var editor = new MasterSafe.App.ViewModels.AccountEditorViewModel();
        editor.LoadFrom(new OtpAccount { Issuer = "GitHub", Label = "me", Secret = "JBSWY3DPEHPK3PXP" });

        editor.Secret.Should().BeEmpty();
        editor.TryBuild(out var account).Should().BeTrue();
        account!.Secret.Reveal().Should().Be("JBSWY3DPEHPK3PXP");

        // The RFC 4226 test key ("1234567890"), worked out rather than written, with spaces round it to be trimmed.
        var other = Base32.Encode("1234567890"u8);
        editor.Secret = " " + other + " ";
        editor.StoredSecret.Should().BeNull();
        editor.TryBuild(out account).Should().BeTrue();
        account!.Secret.Reveal().Should().Be(other);
    }
}
