// File:    SiteCodes.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

namespace MasterSafe.Core;

/// <summary>
/// Finds the authenticator accounts that belong to a password or to a site, by the service's name or the site's main
/// name (github for https://www.github.com), the same way <see cref="SiteIcon"/> does. Only time-based accounts: a
/// counter-based code moves on every time it is shown.
/// </summary>
public static class SiteCodes
{
    /// <summary>The time-based accounts with the same name as the password's title or site.</summary>
    public static IReadOnlyList<OtpAccount> ForEntry(IEnumerable<OtpAccount> accounts, PasswordEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Find(accounts, [SiteIcon.Key(entry.Title), SiteIcon.SiteName(entry.Url)]);
    }

    /// <summary>
    /// The time-based accounts for a page (its address) or, without one, an app (the parts of its package name, such as
    /// github in com.github.android). Empty when none fits.
    /// </summary>
    public static IReadOnlyList<OtpAccount> ForSite(IEnumerable<OtpAccount> accounts, string? webDomain, string? packageName)
    {
        var site = SiteIcon.SiteName(webDomain);
        var keys = site.Length > 0
            ? [site]
            : (packageName ?? string.Empty).ToLowerInvariant().Split('.', StringSplitOptions.RemoveEmptyEntries)
                .Where(p => p.Length > 2 && !GenericParts.Contains(p)).Select(SiteIcon.Key).ToArray();
        return Find(accounts, keys);
    }

    private static List<OtpAccount> Find(IEnumerable<OtpAccount> accounts, string[] keys)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        var wanted = keys.Where(k => k.Length > 0).ToHashSet(StringComparer.Ordinal);
        return wanted.Count == 0 ? [] : accounts
            .Where(a => a.Type == OtpType.Totp
                && (wanted.Contains(SiteIcon.Key(a.Issuer)) || wanted.Contains(SiteIcon.SiteName(a.Issuer))))
            .OrderBy(a => a.Issuer, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // Parts of package names that say nothing about the site.
    private static readonly HashSet<string> GenericParts = new(StringComparer.Ordinal)
    {
        "com", "org", "net", "app", "apps", "android", "mobile", "www", "client", "official", "google", "samsung", "sec",
    };
}
