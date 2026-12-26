// File:    AutofillFields.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Android.App.Assist;
using Android.Content;
using Android.Views.Autofill;

namespace MasterSafe.Android;

/// <summary>
/// The user name, password and sign-in code fields of a sign-in screen in another app or a web page, and who it belongs
/// to. <see cref="ForCode"/> says which of them an offer is for: the code, or the user name and password.
/// </summary>
internal sealed record AutofillFields(AutofillId? User, AutofillId? Password, AutofillId? Code, string? WebDomain, string Package, bool ForCode = false)
{
    private const string CodeKey = "mastersafe.code";
    private const string ForCodeKey = "mastersafe.forcode";

    private const string UserKey = "mastersafe.user";
    private const string PasswordKey = "mastersafe.password";
    private const string DomainKey = "mastersafe.domain";
    private const string PackageKey = "mastersafe.package";

    private enum Kind
    {
        None,
        Text,
        User,
        Password,
        Code,
    }

    /// <summary>The fields Android will fill for this offer.</summary>
    public AutofillId[] Ids => (ForCode ? new[] { Code } : new[] { User, Password }).OfType<AutofillId>().ToArray();

    /// <summary>There is a user name or password to fill.</summary>
    public bool HasSignIn => User is not null || Password is not null;

    /// <summary>The site or app, as shown to the person.</summary>
    public string Target => WebDomain is { Length: > 0 } domain ? domain : Package;

    /// <summary>
    /// Finds the fields. A password field is enough, and the text field just before it is taken for the user name; a user
    /// name field alone (a two-step sign-in) counts only when it says so itself. Null when there is nothing to fill.
    /// </summary>
    public static AutofillFields? Find(AssistStructure structure)
    {
        AutofillId? user = null, password = null, code = null, lastText = null;
        string? domain = null;

        void Walk(AssistStructure.ViewNode node, int depth)
        {
            if (depth > 64)
            {
                return;
            }

            if (node.WebDomain is { Length: > 0 } d)
            {
                domain ??= d;
            }

            switch (SafeKindOf(node))
            {
                case Kind.Password when password is null:
                    password = node.AutofillId;
                    user ??= lastText;
                    break;
                case Kind.User when user is null:
                    user = node.AutofillId;
                    break;
                case Kind.Code when code is null:
                    code = node.AutofillId;
                    break;
                case Kind.Text when password is null:
                    lastText = node.AutofillId;
                    break;
            }

            for (var i = 0; i < node.ChildCount; i++)
            {
                if (node.GetChildAt(i) is { } child)
                {
                    Walk(child, depth + 1);
                }
            }
        }

        for (var w = 0; w < structure.WindowNodeCount; w++)
        {
            if (structure.GetWindowNodeAt(w)?.RootViewNode is { } root)
            {
                Walk(root, 0);
            }
        }

        return password is null && user is null && code is null
            ? null
            : new AutofillFields(user, password, code, domain, structure.ActivityComponent?.PackageName ?? string.Empty);
    }

    /// <summary>What was typed into the field <paramref name="id"/> of the screen, or empty.</summary>
    public static string TextOf(AssistStructure structure, AutofillId? id)
    {
        if (id is null)
        {
            return string.Empty;
        }

        string? found = null;
        void Walk(AssistStructure.ViewNode node, int depth)
        {
            if (found is not null || depth > 64)
            {
                return;
            }

            if (id.Equals(node.AutofillId))
            {
                found = node.AutofillValue is { IsText: true } value ? value.TextValue?.ToString() ?? string.Empty : string.Empty;
                return;
            }

            for (var i = 0; i < node.ChildCount; i++)
            {
                if (node.GetChildAt(i) is { } child)
                {
                    Walk(child, depth + 1);
                }
            }
        }

        for (var w = 0; w < structure.WindowNodeCount && found is null; w++)
        {
            if (structure.GetWindowNodeAt(w)?.RootViewNode is { } root)
            {
                Walk(root, 0);
            }
        }

        return found ?? string.Empty;
    }

    public void WriteTo(Intent intent)
    {
        intent.PutExtra(UserKey, User);
        intent.PutExtra(PasswordKey, Password);
        intent.PutExtra(CodeKey, Code);
        intent.PutExtra(ForCodeKey, ForCode);
        intent.PutExtra(DomainKey, WebDomain);
        intent.PutExtra(PackageKey, Package);
    }

#pragma warning disable CA1422, CS0618 // The typed GetParcelableExtra is Android 13 only.
    public static AutofillFields? ReadFrom(Intent? intent)
    {
        if (intent is null)
        {
            return null;
        }

        var fields = new AutofillFields(
            intent.GetParcelableExtra(UserKey) as AutofillId,
            intent.GetParcelableExtra(PasswordKey) as AutofillId,
            intent.GetParcelableExtra(CodeKey) as AutofillId,
            intent.GetStringExtra(DomainKey),
            intent.GetStringExtra(PackageKey) ?? string.Empty,
            intent.GetBooleanExtra(ForCodeKey, false));
        return fields.Ids.Length == 0 ? null : fields;
    }
#pragma warning restore CA1422, CS0618

    // One odd field from another app must not stop the others from being found.
    private static Kind SafeKindOf(AssistStructure.ViewNode node)
    {
        try
        {
            return KindOf(node);
        }
        catch (Exception ex) when (ex is NullReferenceException or Java.Lang.Exception)
        {
            return Kind.None;
        }
    }

    private static Kind KindOf(AssistStructure.ViewNode node)
    {
        if (node.AutofillId is null || (int)node.AutofillType != 1) // 1: text
        {
            return Kind.None;
        }

        // Other apps fill these in as they like: any part may be missing.
        foreach (var hint in node.GetAutofillHints() ?? [])
        {
            var h = hint?.ToLowerInvariant() ?? string.Empty;
            if (h.Contains("password", StringComparison.Ordinal))
            {
                return Kind.Password;
            }

            if (h.Contains("otp", StringComparison.Ordinal))
            {
                return Kind.Code; // smsOTPCode, 2faAppOTPCode, emailOTPCode
            }

            if (h.Contains("username", StringComparison.Ordinal) || h.Contains("email", StringComparison.Ordinal))
            {
                return Kind.User;
            }
        }

        if (node.HtmlInfo is { } html && string.Equals(html.Tag, "input", StringComparison.OrdinalIgnoreCase))
        {
            var kind = Kind.Text;
            foreach (var pair in html.Attributes ?? [])
            {
                var name = pair?.First?.ToString()?.ToLowerInvariant();
                var value = pair?.Second?.ToString()?.ToLowerInvariant() ?? string.Empty;
                if (name == "type")
                {
                    if (value == "password")
                    {
                        return Kind.Password;
                    }

                    if (value == "email")
                    {
                        kind = Kind.User;
                    }
                    else if (value is not ("text" or "tel" or "number" or ""))
                    {
                        return Kind.None; // hidden, search, checkbox, submit...
                    }
                }
                else if (name == "autocomplete" && value.Contains("password", StringComparison.Ordinal))
                {
                    return Kind.Password;
                }
                else if (name == "autocomplete" && value.Contains("one-time-code", StringComparison.Ordinal))
                {
                    return Kind.Code;
                }
                else if (name is "name" or "id" && IsCodeWord(value))
                {
                    kind = Kind.Code;
                }
                else if (name is "autocomplete" or "name" or "id" && IsUserWord(value))
                {
                    kind = Kind.User;
                }
            }

            return kind;
        }

        var type = (int)node.InputType;
        var variation = type & 0xFF0;
        switch (type & 0xF)
        {
            case 1 when variation is 0x80 or 0x90 or 0xE0: // text password, visible password, web password
            case 2 when variation == 0x10: // number password
                return Kind.Password;
            case 1 when variation is 0x20 or 0xD0: // email address, web email
                return Kind.User;
            case 1 or 2 when IsCodeWord(node.IdEntry) || IsCodeWord(node.Hint):
                return Kind.Code;
            case 1:
                return IsUserWord(node.IdEntry) || IsUserWord(node.Hint) ? Kind.User : Kind.Text;
            default:
                return Kind.None;
        }
    }

    // Names sign-in code fields go by: otp, totp, 2fa, mfa, one-time, verification code, tfa.
    private static bool IsCodeWord(string? text)
    {
        var t = text?.ToLowerInvariant() ?? string.Empty;
        return t.Length > 0 && (t.Contains("otp", StringComparison.Ordinal) || t.Contains("2fa", StringComparison.Ordinal)
            || t.Contains("mfa", StringComparison.Ordinal) || t.Contains("tfa", StringComparison.Ordinal)
            || t.Contains("one-time", StringComparison.Ordinal) || t.Contains("onetime", StringComparison.Ordinal)
            || t.Contains("verification", StringComparison.Ordinal) || t.Contains("authenticator", StringComparison.Ordinal));
    }

    private static bool IsUserWord(string? text)
    {
        var t = text?.ToLowerInvariant() ?? string.Empty;
        return t.Contains("user", StringComparison.Ordinal) || t.Contains("email", StringComparison.Ordinal) || t.Contains("login", StringComparison.Ordinal);
    }
}
