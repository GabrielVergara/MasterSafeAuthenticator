// File:    SiteIcon.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

namespace MasterSafe.Core;

/// <summary>
/// Finds a site icon for an authenticator account among the icons already saved with passwords, by the service's name or
/// the site's address. Nothing is fetched: only icons the user chose to get for a password are used.
/// </summary>
public static class SiteIcon
{
    /// <summary>The saved icons by name: from each password's title and its site's main name (github for github.com).</summary>
    public static IReadOnlyDictionary<string, string> Collect(IEnumerable<PasswordEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var icons = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in entries.Where(e => !e.IsDeleted && !string.IsNullOrEmpty(e.IconPng)).OrderBy(e => e.Title, StringComparer.Ordinal))
        {
            foreach (var key in new[] { Key(entry.Title), SiteName(entry.Url) })
            {
                if (key.Length > 0)
                {
                    icons.TryAdd(key, entry.IconPng!);
                }
            }
        }

        return icons;
    }

    /// <summary>The icon for a service name such as GitHub or github.com; null when no password has one.</summary>
    public static string? Find(IReadOnlyDictionary<string, string> icons, string? issuer)
    {
        ArgumentNullException.ThrowIfNull(icons);
        if (string.IsNullOrWhiteSpace(issuer))
        {
            return null;
        }

        return icons.TryGetValue(Key(issuer), out var icon) || icons.TryGetValue(SiteName(issuer), out icon) ? icon : null;
    }

    // Letters and digits only, lower case: "Git Hub" and "github" are the same.
    internal static string Key(string? text)
        => new((text ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    // The name before the last dot of the host: github for https://www.github.com/login.
    internal static string SiteName(string? url)
    {
        var text = (url ?? string.Empty).Trim();
        if (!text.Contains('.', StringComparison.Ordinal)
            || !Uri.TryCreate(text.Contains("://", StringComparison.Ordinal) ? text : "https://" + text, UriKind.Absolute, out var uri)
            || uri.HostNameType != UriHostNameType.Dns)
        {
            return string.Empty;
        }

        var labels = uri.Host.Split('.', StringSplitOptions.RemoveEmptyEntries);
        return labels.Length < 2 ? string.Empty : Key(labels[^2]);
    }
}
