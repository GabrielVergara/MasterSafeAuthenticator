// File:    Autofill.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Security.Cryptography;
using MasterSafe.Core;
using MasterSafe.Crypto;

using MasterSafe.Mobile.ViewModels;

namespace MasterSafe.Mobile.Services;

/// <summary>What autofill found in the vault.</summary>
public sealed record AutofillVault(AutofillOpen Result, IReadOnlyList<PasswordEntry> Passwords, IReadOnlyList<OtpAccount> Accounts);

/// <summary>What opening the vault for autofill gave.</summary>
public enum AutofillOpen
{
    /// <summary>The passwords are there.</summary>
    Opened,

    /// <summary>Fingerprint or PIN unlock is not turned on, so autofill cannot open the vault.</summary>
    NotSetUp,

    /// <summary>The person cancelled the fingerprint or PIN.</summary>
    Cancelled,

    /// <summary>The phone's lock or fingerprints changed, or the saved unlock no longer fits; it was turned off.</summary>
    TurnedOff,
}

/// <summary>
/// Filling passwords into other apps and sites with Android's autofill, so passwords never go through the clipboard (which
/// Samsung phones keep in a history). The vault is opened only for this, with the fingerprint or the phone's PIN, and the key
/// is wiped at once. Only the one password the person picks is handed to Android, for the fields it asked about.
/// </summary>
public static class Autofill
{
    /// <summary>
    /// Opens the vault last chosen on the phone with its fingerprint or PIN unlock and returns its passwords (not deleted
    /// ones) and its time-based sign-in codes.
    /// </summary>
    public static async Task<AutofillVault> OpenAsync(string dataFolder, IQuickUnlock? quick)
    {
        var (result, contents) = await UseVaultAsync(dataFolder, quick, "Fill a password with MasterSafe", null);
        return contents is null
            ? new AutofillVault(result, [], [])
            : new AutofillVault(result, contents.Passwords.Where(p => !p.IsDeleted).ToList(), contents.Accounts.Where(a => a.Type == OtpType.Totp).ToList());
    }

    /// <summary>
    /// Saves a sign-in typed into another app or site, after the fingerprint or PIN: a new password, or the new password
    /// of the one already saved for that site and user name (the old one goes into its history).
    /// </summary>
    public static async Task<AutofillOpen> SaveAsync(string dataFolder, IQuickUnlock? quick, string title, string userName, SecretText password, string url, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(password);
        var (result, _) = await UseVaultAsync(dataFolder, quick, "Save the password in MasterSafe", contents =>
        {
            var place = PlaceOf(url);
            var same = contents.Passwords.FirstOrDefault(p => !p.IsDeleted && place is not null && PlaceOf(p.Url) == place
                && string.Equals(p.UserName, userName, StringComparison.OrdinalIgnoreCase));
            if (same is not null && same.Password == password)
            {
                return null; // Already saved.
            }

            var entry = same is not null
                ? same.WithSignIn(same.Title, same.UserName, password, same.Url, same.Notes, now)
                : new PasswordEntry { Title = title, UserName = userName, Password = password, Url = url, ModifiedUtc = now };
            return contents with
            {
                Passwords = [.. contents.Passwords.Where(p => p.Id != entry.Id), entry],
                SaveCounter = contents.SaveCounter + 1,
            };
        });
        return result;
    }

    // Opens the vault with its fingerprint or PIN unlock and, when change gives new contents, saves them. The key is wiped
    // at once.
    private static async Task<(AutofillOpen Result, VaultContents? Contents)> UseVaultAsync(
        string dataFolder, IQuickUnlock? quick, string title, Func<VaultContents, VaultContents?>? change)
    {
        var vaultInfo = PhoneVault.Current(MobileSettings.Read(Path.Combine(dataFolder, MobileSettings.FileName)));
        var slot = vaultInfo.Id;
        var folder = vaultInfo.FolderIn(dataFolder);
        var blobPath = Path.Combine(folder, PhoneVault.QuickUnlockFile);
        var vaultPath = Path.Combine(folder, PhoneVault.VaultFile);
        if (quick is null || !File.Exists(blobPath) || !File.Exists(vaultPath))
        {
            return (AutofillOpen.NotSetUp, null);
        }

        byte[]? key;
        try
        {
            key = await quick.UnprotectAsync(slot, await File.ReadAllBytesAsync(blobPath), title);
        }
        catch (QuickUnlockInvalidatedException)
        {
            Forget(blobPath, slot, quick);
            return (AutofillOpen.TurnedOff, null);
        }

        if (key is null)
        {
            return (AutofillOpen.Cancelled, null);
        }

        try
        {
            var vault = new VaultService(new FileVaultRepository(vaultPath), new AesGcmEncryptionService(), new MasterPasswordService());
            var contents = await vault.OpenWithKeyAsync(key);
            if (change?.Invoke(contents) is { } changed)
            {
                await vault.SaveWithKeyAsync(key, changed);
                contents = changed;
            }

            return (AutofillOpen.Opened, contents);
        }
        catch (Exception ex) when (ex is InvalidPasswordException or CryptographicException or InvalidDataException)
        {
            Forget(blobPath, slot, quick);
            return (AutofillOpen.TurnedOff, null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// The passwords for a site or app: those whose address has the same site name (github.com, www.github.com and
    /// gist.github.com all match github.com), or, for an app, whose site's main name is part of its package name
    /// (github for com.github.android). Best first; empty when none fits.
    /// </summary>
    public static IReadOnlyList<PasswordEntry> Matches(IEnumerable<PasswordEntry> entries, string? webDomain, string? packageName)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var site = SiteOf(webDomain);
        var app = site is null && packageName is { Length: > 0 } ? AppAddress(packageName) : null;
        var parts = (packageName ?? string.Empty).ToLowerInvariant().Split('.', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length > 2 && !GenericParts.Contains(p)).ToHashSet(StringComparer.Ordinal);

        return entries
            .Select(e => (Entry: e, Site: SiteOf(e.Url)))
            .Where(x => IsApp(x.Entry.Url)
                ? app is not null && PlaceOf(x.Entry.Url) == app
                : x.Site is not null && (site is not null ? x.Site == site : parts.Contains(x.Site.Split('.')[0])))
            .OrderBy(x => !IsApp(x.Entry.Url))
            .ThenBy(x => x.Entry.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.Entry)
            .ToList();
    }

    /// <summary>The address a sign-in saved from an app gets, so it is offered again for that app only.</summary>
    public static string AppAddress(string packageName) => AppScheme + packageName.Trim().ToLowerInvariant();

    private const string AppScheme = "androidapp://";

    private static bool IsApp(string? url) => url?.TrimStart().StartsWith(AppScheme, StringComparison.OrdinalIgnoreCase) == true;

    // Where a sign-in belongs: its app address, or its site.
    private static string? PlaceOf(string? url) => IsApp(url) ? url!.Trim().ToLowerInvariant() : SiteOf(url);

    // Parts of package names that say nothing about the site.
    private static readonly HashSet<string> GenericParts = new(StringComparer.Ordinal)
    {
        "com", "org", "net", "app", "apps", "android", "mobile", "www", "client", "official", "google", "samsung", "sec",
    };

    /// <summary>The site of an address: its last two names, github.com for https://gist.github.com/x. Null when none.</summary>
    public static string? SiteOf(string? address)
    {
        var text = (address ?? string.Empty).Trim();
        if (!text.Contains('.', StringComparison.Ordinal)
            || !Uri.TryCreate(text.Contains("://", StringComparison.Ordinal) ? text : "https://" + text, UriKind.Absolute, out var uri)
            || uri.HostNameType != UriHostNameType.Dns)
        {
            return null;
        }

        var labels = uri.IdnHost.TrimEnd('.').ToLowerInvariant().Split('.');
        if (labels.Length < 2)
        {
            return null;
        }

        // co.uk, com.au and the like: keep three names.
        var take = labels.Length >= 3 && labels[^1].Length == 2 && SecondLevel.Contains(labels[^2]) ? 3 : 2;
        return string.Join('.', labels[^take..]);
    }

    private static readonly HashSet<string> SecondLevel = new(StringComparer.Ordinal) { "co", "com", "org", "net", "gov", "gob", "edu", "ac", "ne", "or" };

    private static void Forget(string blobPath, string slot, IQuickUnlock quick)
    {
        try
        {
            File.Delete(blobPath);
            quick.Reset(slot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Turned off on the next unlock in the app.
        }
    }
}
