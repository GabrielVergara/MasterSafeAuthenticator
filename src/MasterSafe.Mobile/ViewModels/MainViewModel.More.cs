// File:    MainViewModel.More.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Reflection;
using System.Security.Cryptography;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.Crypto;
using MasterSafe.Mobile.Services;

namespace MasterSafe.Mobile.ViewModels;

/// <summary>
/// Unlock with a fingerprint or the phone's PIN, and About. The vault key, encrypted by the phone's secure hardware, is
/// kept in quick-unlock.bin; the master password is never stored. The hardware key needs the person each time, and is
/// lost when a fingerprint is added or the phone's lock is removed: then the master password is needed again.
/// </summary>
public sealed partial class MainViewModel
{
    public const string Author = "Gabriel Vergara Ezcurdia";
    public const string WebsiteUrl = "https://www.gabriel-vergara.com/";
    public const string ArticleUrl = "https://www.gabriel-vergara.com/articles/mastersafe-authenticator/";
    public const string ProjectUrl = "https://github.com/GabrielVergara/MasterSafeAuthenticator";
    public const string SupportUrl = "https://www.gabriel-vergara.com/support-mastersafe/";

    private string QuickUnlockPath => Path.Combine(_platform.DataFolder, "quick-unlock.bin");

    // True while the phone's own fingerprint or PIN screen is open: leaving for it must not lock the vault.
    private bool _isPrompting;

    /// <summary>The phone can unlock with a fingerprint or its PIN.</summary>
    public bool CanQuickUnlock => _platform.QuickUnlock?.IsSupported == true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuickUnlockText))]
    private bool _hasQuickUnlock;

    public string QuickUnlockText => HasQuickUnlock
        ? "On. The master password is still needed after a fingerprint is added or the phone's lock changes."
        : "Off. Turn it on to unlock with your fingerprint or the phone's PIN instead of the master password.";

    public string VersionText { get; } = "Android test version, from MasterSafe " + (typeof(MainViewModel).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0");

    public string Copyright { get; } = $"© {DateTime.Now.Year} {Author}";

    [RelayCommand]
    private void OpenLink(string url)
    {
        if (url is WebsiteUrl or ArticleUrl or ProjectUrl or SupportUrl)
        {
            _platform.OpenUrl(url);
        }
    }

    [RelayCommand]
    private async Task TurnOnQuickUnlockAsync()
    {
        if (_platform.QuickUnlock is not { IsSupported: true } quick || _key is null)
        {
            return;
        }

        var copy = _key.ToArray();
        byte[]? blob;
        try
        {
            blob = await PromptAsync(() => quick.ProtectAsync(copy, "Turn on fingerprint unlock"));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Message = $"Fingerprint unlock could not be turned on: {ex.Message}";
            return;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(copy);
        }

        if (blob is null)
        {
            return;
        }

        var temp = QuickUnlockPath + ".tmp";
        await File.WriteAllBytesAsync(temp, blob);
        File.Move(temp, QuickUnlockPath, overwrite: true);
        HasQuickUnlock = true;
        Message = "Fingerprint and PIN unlock is on.";
    }

    [RelayCommand]
    private void TurnOffQuickUnlock()
    {
        ForgetQuickUnlock();
        Message = "Fingerprint and PIN unlock is off. Use the master password.";
    }

    /// <summary>Opens the vault with the key the phone keeps for it, after the fingerprint or PIN.</summary>
    [RelayCommand]
    private async Task QuickUnlockAsync()
    {
        if (IsBusy || IsUnlocked || _platform.QuickUnlock is not { } quick || !File.Exists(QuickUnlockPath))
        {
            return;
        }

        Message = null;
        byte[]? key;
        var blob = await File.ReadAllBytesAsync(QuickUnlockPath);
        try
        {
            key = await PromptAsync(() => quick.UnprotectAsync(blob, "Unlock MasterSafe"));
        }
        catch (QuickUnlockInvalidatedException)
        {
            ForgetQuickUnlock();
            Message = "The phone's fingerprints or lock changed, so fingerprint unlock was turned off. Use the master password, then turn it on again under More.";
            return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Message = $"Fingerprint unlock did not work: {ex.Message}. Use the master password.";
            return;
        }

        if (key is null)
        {
            return;
        }

        if (!_platform.IsOnScreen)
        {
            CryptographicOperations.ZeroMemory(key); // the person left the app meanwhile
            return;
        }

        IsBusy = true;
        try
        {
            await OpenWithKeyAsync(NewVault(), key);
        }
        catch (Exception ex) when (ex is InvalidPasswordException or CryptographicException or InvalidDataException)
        {
            ForgetQuickUnlock();
            Message = "The saved unlock no longer fits this vault, so it was turned off. Use the master password.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Locks and closes the app.</summary>
    [RelayCommand]
    private void Exit()
    {
        OnBackground();
        _platform.Exit();
    }

    /// <summary>
    /// Runs one of the phone's own screens (fingerprint, PIN, camera). Leaving MasterSafe for it does not lock, but if
    /// the person left the app from there, it locks as soon as that screen closes.
    /// </summary>
    private async Task<T?> PromptAsync<T>(Func<Task<T?>> prompt)
        where T : class
    {
        _isPrompting = true;
        try
        {
            return await prompt();
        }
        finally
        {
            // The app's own screen can come back a moment after the phone's screen closes.
            for (var i = 0; i < 10 && !_platform.IsOnScreen; i++)
            {
                await Task.Delay(100);
            }

            _isPrompting = false;
            if (!_platform.IsOnScreen)
            {
                OnBackground();
            }
        }
    }

    private void ForgetQuickUnlock()
    {
        TryDelete(QuickUnlockPath);
        _platform.QuickUnlock?.Reset();
        HasQuickUnlock = false;
    }
}
