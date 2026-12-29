// File:    Loc.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Reactive;

namespace MasterSafe.Mobile.Services;

/// <summary>
/// The phone app in the person's language, the same way as on the computer: the English text is the key, and a line
/// <c>English =&gt; translation</c> in <c>Languages/es.txt</c> or <c>fi.txt</c> replaces it wherever a control gets it. Messages with
/// changing parts use <c>{0}</c>. Text marked <c>Tag="data"</c> is the person's own and is never translated.
/// </summary>
public static partial class Loc
{
    /// <summary>Choices in More: the phone's language, or one named.</summary>
    public static readonly IReadOnlyList<string> Choices = ["System", "en", "es", "fi"];

    private const int MaxMessageLength = 600;
    private static Dictionary<string, string> _exact = new(StringComparer.Ordinal);
    private static List<(Regex Pattern, string Template, int Fixed)> _templates = [];
    private static bool _installed;

    /// <summary>The language in use: <c>en</c>, <c>es</c> or <c>fi</c>.</summary>
    public static string Current { get; private set; } = "en";

    /// <summary>Resolves a choice to a language the app has, else English. <paramref name="phone"/> is the phone's language.</summary>
    public static string Resolve(string? setting, string? phone = null)
    {
        var code = string.IsNullOrEmpty(setting) || setting == "System"
            ? phone ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
            : setting;
        return code is "es" or "fi" ? code : "en";
    }

    /// <summary>Selects the language. Screens built afterwards use it.</summary>
    public static void Use(string? setting, string? phone = null)
    {
        Current = Resolve(setting, phone);
        _exact = new(StringComparer.Ordinal);
        _templates = [];
        if (Current == "en")
        {
            return;
        }

        using var stream = typeof(Loc).Assembly.GetManifestResourceStream($"Languages.{Current}.txt");
        if (stream is not null)
        {
            using var reader = new StreamReader(stream);
            Parse(reader.ReadToEnd());
        }
    }

    /// <summary>Reads a translation file. Public so tests can check it.</summary>
    public static void Parse(string text)
    {
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var at = raw.IndexOf(" => ", StringComparison.Ordinal);
            if (raw.Length == 0 || raw[0] == '#' || at <= 0)
            {
                continue;
            }

            var key = raw[..at].Replace("\\n", "\n", StringComparison.Ordinal);
            var value = raw[(at + 4)..].Replace("\\n", "\n", StringComparison.Ordinal);
            if (Placeholder().IsMatch(key))
            {
                var pattern = "^" + string.Join("(.+?)", Placeholder().Split(key).Select(Regex.Escape)) + "$";
                _templates.Add((new Regex(pattern, RegexOptions.CultureInvariant | RegexOptions.Singleline, TimeSpan.FromMilliseconds(50)),
                    value, Placeholder().Replace(key, string.Empty).Length));
            }
            else
            {
                _exact[key] = value;
            }
        }

        // The most specific message wins.
        _templates = [.. _templates.OrderByDescending(t => t.Fixed)];
    }

    [GeneratedRegex(@"\{\d\}")]
    private static partial Regex Placeholder();

    /// <summary>The translation of <paramref name="english"/>, or the text itself.</summary>
    public static string T(string english) => Current == "en" || string.IsNullOrEmpty(english) ? english : TryTranslate(english) ?? english;

    private static string? TryTranslate(string english)
    {
        if (_exact.TryGetValue(english, out var exact))
        {
            return exact;
        }

        if (english.Length > MaxMessageLength)
        {
            return null;
        }

        foreach (var (pattern, template, _) in _templates)
        {
            Match m;
            try
            {
                m = pattern.Match(english);
            }
            catch (RegexMatchTimeoutException)
            {
                continue;
            }

            if (!m.Success)
            {
                continue;
            }

            var result = template;
            for (var i = 1; i < m.Groups.Count; i++)
            {
                result = result.Replace("{" + (i - 1) + "}", m.Groups[i].Value, StringComparison.Ordinal);
            }

            return result;
        }

        return null;
    }

    /// <summary>Starts translating text as controls receive it. Call once, before the first screen.</summary>
    public static void Install()
    {
        if (_installed)
        {
            return;
        }

        _installed = true;
        Watch(TextBlock.TextProperty, inTextBox: false);
        Watch(ContentControl.ContentProperty, inTextBox: false);
        // A text box's hint and accessible name are the app's words, and Android reads the hint aloud as the field's name.
        Watch(TextBox.PlaceholderTextProperty, inTextBox: true);
        Watch(Avalonia.Automation.AutomationProperties.NameProperty, inTextBox: true);
    }

    private static void Watch<T>(AvaloniaProperty<T> property, bool inTextBox)
        => property.Changed.Subscribe(new AnonymousObserver<AvaloniaPropertyChangedEventArgs<T>>(e =>
        {
            // A text box's text is what the person types, and Tag="data" marks their names, codes and notes.
            if (Current == "en" || (e.Sender is TextBox && !inTextBox) || e.Sender is Control { Tag: "data" } || e.Sender is not AvaloniaObject target
                || e.NewValue.GetValueOrDefault() is not string text)
            {
                return;
            }

            if (TryTranslate(text) is { } translated && translated != text)
            {
                target.SetCurrentValue(property, (T)(object)translated);
            }
        }));
}
