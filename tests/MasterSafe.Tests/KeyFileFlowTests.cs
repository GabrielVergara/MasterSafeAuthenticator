// File:    KeyFileFlowTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using FluentAssertions;
using MasterSafe.App.Services;
using MasterSafe.App.ViewModels;
using MasterSafe.Backup;
using MasterSafe.Core;
using MasterSafe.Crypto;
using MasterSafe.PostQuantum;
using Xunit;

namespace MasterSafe.Tests;

public sealed class KeyFileFlowTests : IDisposable
{
    private const string Password = "correct horse battery staple";
    private static readonly Argon2Parameters FastKdf = new() { MemorySizeKib = 8192, Iterations = 1, DegreeOfParallelism = 1, KeyLength = 32 };

    private readonly string _root = Path.Combine(Path.GetTempPath(), "ms-kff-" + Guid.NewGuid().ToString("N"));
    private readonly AppPaths _paths;
    private readonly SettingsStore _settings;
    private readonly Dialogs _dialogs = new();

    public KeyFileFlowTests()
    {
        _paths = new AppPaths(Path.Combine(_root, "data"));
        Directory.CreateDirectory(_paths.DataFolder);
        _settings = new SettingsStore(_paths.SettingsPath);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string KeyPath => Path.Combine(_root, "MasterSafe.mskey");

    private MainWindowViewModel NewShell()
    {
        var repository = new SwitchableVaultRepository(_paths.DefaultVaultPath);
        var encryption = new AesGcmEncryptionService();
        var hybrid = PostQuantumProviderFactory.CreateHybrid();
        var services = new AppServices(
            _paths, new VaultCatalog(_paths, repository, _settings), _settings, _dialogs,
            new RecoveryKeyService(encryption, new MasterPasswordService(), hybrid, FastKdf),
            new RecipientBackupService(encryption, hybrid)) { ForgetSecrets = static () => { } };
        return new MainWindowViewModel(new VaultService(repository, encryption, new MasterPasswordService(), FastKdf), services: services);
    }

    private async Task<MainWindowViewModel> ShellWithKeyFileAsync()
    {
        var shell = NewShell();
        await shell.UnlockVaultAsync(Password);
        _dialogs.SavePath = KeyPath;
        var message = await shell.ChangeKeyFileAsync(Password, create: true);
        message.Should().StartWith("Done.");
        File.Exists(KeyPath).Should().BeTrue();
        shell.Settings.HasKeyFile.Should().BeTrue();
        shell.LockNow();
        return shell;
    }

    [Fact]
    public async Task The_sign_in_screen_remembers_the_key_file_and_unlocks_with_it()
    {
        await ShellWithKeyFileAsync();

        var next = NewShell();
        await next.RefreshUnlockMethodsAsync();
        next.Login.RequiresKeyFile.Should().BeTrue();
        next.Login.KeyFilePath.Should().Be(KeyPath);
        await next.UnlockVaultAsync(Password);
        next.IsUnlocked.Should().BeTrue();
    }

    [Fact]
    public async Task Without_the_file_the_password_does_not_unlock_and_is_not_counted_as_wrong()
    {
        await ShellWithKeyFileAsync();
        _settings.Save(new AppSettings());

        var next = NewShell();
        await next.RefreshUnlockMethodsAsync();
        next.Login.KeyFilePath.Should().BeNull();
        await next.UnlockVaultAsync(Password);
        next.IsUnlocked.Should().BeFalse();
        next.Login.Error.Should().Contain("needs its key file");
        _settings.Load().UnlockFailures.Should().Be(0);
    }

    [Fact]
    public async Task Another_file_is_refused()
    {
        await ShellWithKeyFileAsync();
        var other = Path.Combine(_root, "other.mskey");
        using (var file = KeyFile.Create())
        {
            File.WriteAllBytes(other, file.ToFileBytes());
        }

        var next = NewShell();
        await next.RefreshUnlockMethodsAsync();
        _dialogs.OpenPath = other;
        await next.Login.ChooseKeyFileCommand.ExecuteAsync(null);
        await next.UnlockVaultAsync(Password);
        next.IsUnlocked.Should().BeFalse();
        next.Login.Error.Should().Contain("not the key file");
    }

    [Fact]
    public async Task Turning_it_off_lets_the_password_alone_unlock()
    {
        var shell = await ShellWithKeyFileAsync();
        await shell.UnlockVaultAsync(Password);
        (await shell.ChangeKeyFileAsync(Password, create: false)).Should().StartWith("Done.");
        shell.LockNow();

        var next = NewShell();
        await next.RefreshUnlockMethodsAsync();
        next.Login.RequiresKeyFile.Should().BeFalse();
        await next.UnlockVaultAsync(Password);
        next.IsUnlocked.Should().BeTrue();
    }

    [Fact]
    public async Task A_wrong_password_makes_no_key_file()
    {
        var shell = NewShell();
        await shell.UnlockVaultAsync(Password);
        _dialogs.SavePath = KeyPath;
        (await shell.ChangeKeyFileAsync("wrong password here", create: true)).Should().Be("Current password is incorrect.");
        File.Exists(KeyPath).Should().BeFalse();
        shell.Settings.HasKeyFile.Should().BeFalse();
    }

    private sealed class Dialogs : IFileDialogs
    {
        public string? OpenPath { get; set; }
        public string? SavePath { get; set; }
        public Task<string?> OpenFileAsync(string title, string description, params string[] patterns) => Task.FromResult(OpenPath);
        public Task<string?> SaveFileAsync(string title, string suggestedName, string extension, string? startFolder = null) => Task.FromResult(SavePath);
        public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);
        public void ShowInFolder(string path) { }
    }
}
