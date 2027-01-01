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
    public const string ProjectUrl = "https://github.com/GabrielVergara/MasterSafeAuthenticator";
    public const string SupportUrl = "https://www.gabriel-vergara.com/support-mastersafe/";

    /// <summary>The MasterSafe page on the author's site, in the language the app shows (English for anything else).</summary>
    public static string PageUrlFor(string language) => language switch
    {
        "es" or "fi" => $"https://www.gabriel-vergara.com/{language}/mastersafe/",
        _ => "https://www.gabriel-vergara.com/mastersafe/",
    };

    /// <summary>The MasterSafe page in the app's language.</summary>
    public string PageUrl => PageUrlFor(Loc.Current);

    // True while the phone's own fingerprint or PIN screen is open: leaving for it must not lock the vault.
    private bool _isPrompting;

    /// <summary>The phone can unlock with a fingerprint or its PIN.</summary>
    public bool CanQuickUnlock => _platform.QuickUnlock?.IsSupported == true;

    /// <summary>The phone can fill passwords into other apps, and the vault can open for it with the fingerprint or PIN.</summary>
    public bool CanAutofill => _platform.CanAutofill && CanQuickUnlock;

    /// <summary>MasterSafe fills passwords into other apps.</summary>
    public bool IsAutofillOn => _platform.IsAutofillOn;

    public string AutofillText => IsAutofillOn
        ? HasQuickUnlock
            ? "On. On a sign-in screen, tap Fill with MasterSafe, then your fingerprint or PIN, then the password. It never goes through the clipboard."
            : "On, but it needs Unlock with fingerprint or PIN above to open the vault. Turn that on."
        : "Passwords go straight into the sign-in screen of other apps and sites, never through the clipboard, which this phone may keep in a history.";

    partial void OnPageChanged(Screen value)
    {
        if (value == Screen.More)
        {
            OnPropertyChanged(nameof(IsAutofillOn));
            OnPropertyChanged(nameof(AutofillText));
        }
    }

    /// <summary>Opens the phone's setting to choose MasterSafe for autofill. Leaving the app locks it, as always.</summary>
    [RelayCommand]
    private void TurnOnAutofill() => _platform.OpenAutofillSettings();

    /// <summary>The times offered for locking after leaving the app, in seconds.</summary>
    public static readonly IReadOnlyList<int> LockDelays = [0, 30, 60, 300];

    /// <summary>How long the vault stays open after leaving the app. Never more than 5 minutes.</summary>
    public int LockDelaySeconds => LockDelays.Contains(_settings.LockDelaySeconds) ? _settings.LockDelaySeconds : 0;

    /// <summary>The chosen time as text, for the choice buttons.</summary>
    public string LockDelayChoice => LockDelaySeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

    [RelayCommand]
    private void ChooseLockDelay(string seconds)
    {
        if (int.TryParse(seconds, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var s)
            && LockDelays.Contains(s))
        {
            _settings = _settings with { LockDelaySeconds = s };
            SaveSettings();
            OnPropertyChanged(nameof(LockDelaySeconds));
            OnPropertyChanged(nameof(LockDelayChoice));
        }
    }

    /// <summary>The times offered for keeping a copy on the clipboard, in seconds.</summary>
    public static readonly IReadOnlyList<int> ClipboardTimes = [30, 60, 120];

    /// <summary>How long a copy stays on the clipboard. 30 seconds unless another time was chosen.</summary>
    public int ClipboardSeconds => ClipboardTimes.Contains(_settings.ClipboardSeconds) ? _settings.ClipboardSeconds : 30;

    /// <summary>The chosen time as text, for the choice buttons.</summary>
    public string ClipboardChoice => ClipboardSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// This phone keeps its own history of copies (Samsung's One UI does, whatever the keyboard), which MasterSafe
    /// cannot empty: Fill with MasterSafe, which never uses the clipboard, is the safer way there.
    /// </summary>
    public bool KeepsClipboardHistory => _platform.KeepsClipboardHistory;

    [RelayCommand]
    private void ChooseClipboardTime(string seconds)
    {
        if (int.TryParse(seconds, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var s)
            && ClipboardTimes.Contains(s))
        {
            _settings = _settings with { ClipboardSeconds = s };
            SaveSettings();
            OnPropertyChanged(nameof(ClipboardSeconds));
            OnPropertyChanged(nameof(ClipboardChoice));
        }
    }

    /// <summary>The pages under More.</summary>
    public enum MoreScreen
    {
        Menu,
        Settings,
        Help,
        About,
    }

    /// <summary>Which page of More shows: its menu, Settings, Help or About.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowMoreMenu), nameof(ShowSettings), nameof(ShowHelp), nameof(ShowAbout), nameof(Title))]
    private MoreScreen _morePage;

    public bool ShowMoreMenu => ShowMore && MorePage == MoreScreen.Menu;

    public bool ShowSettings => ShowMore && MorePage == MoreScreen.Settings;

    public bool ShowHelp => ShowMore && MorePage == MoreScreen.Help;

    public bool ShowAbout => ShowMore && MorePage == MoreScreen.About;

    /// <summary>Opens a page of More; from the start and sign-in screens too.</summary>
    [RelayCommand]
    private void OpenMore(MoreScreen page)
    {
        Show(Screen.More);
        MorePage = page;
    }

    /// <summary>The look chosen in Settings: System, Light, Dark or HighContrast.</summary>
    public string ThemeMode => MobileTheme.ModeOf(_settings.Theme);

    /// <summary>The colour chosen in Settings: Teal or Blue.</summary>
    public string ThemeColour => MobileTheme.ColourOf(_settings.Colour);

    /// <summary>High contrast has its own colours, so the colour choice does not apply.</summary>
    public bool CanChooseColour => ThemeMode != "HighContrast";

    [RelayCommand]
    private void ChooseTheme(string mode)
    {
        if (MobileTheme.Modes.Contains(mode) && mode != ThemeMode)
        {
            _settings = _settings with { Theme = mode };
            SaveSettings();
            MobileTheme.Apply(ThemeMode, ThemeColour);
            OnPropertyChanged(nameof(ThemeMode));
            OnPropertyChanged(nameof(CanChooseColour));
        }
    }

    [RelayCommand]
    private void ChooseColour(string colour)
    {
        if (MobileTheme.Colours.Contains(colour) && colour != ThemeColour)
        {
            _settings = _settings with { Colour = colour };
            SaveSettings();
            MobileTheme.Apply(ThemeMode, ThemeColour);
            OnPropertyChanged(nameof(ThemeColour));
        }
    }

    /// <summary>The language chosen in More: <c>System</c>, <c>en</c> or <c>es</c>.</summary>
    public string Language => _settings.Language ?? "System";

    /// <summary>Asks the app to build its screens again in the new language.</summary>
    public event EventHandler? LanguageChanged;

    [RelayCommand]
    private void ChooseLanguage(string code)
    {
        if (!Loc.Choices.Contains(code) || code == Language)
        {
            return;
        }

        _settings = _settings with { Language = code };
        SaveSettings();
        Loc.Use(code, _platform.Language);
        OnPropertyChanged(nameof(Language));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuickUnlockText), nameof(AutofillText))]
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
        if (url is WebsiteUrl or ProjectUrl or SupportUrl || url == PageUrl)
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
            blob = await PromptAsync(() => quick.ProtectAsync(QuickSlot, copy, "Turn on fingerprint unlock"));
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
            key = await PromptAsync(() => quick.UnprotectAsync(QuickSlot, blob, "Unlock MasterSafe"));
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
        LockNow();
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
        _platform.QuickUnlock?.Reset(QuickSlot);
        HasQuickUnlock = false;
    }
}
