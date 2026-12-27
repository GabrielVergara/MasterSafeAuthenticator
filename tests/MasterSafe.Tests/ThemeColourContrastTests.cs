// File:    ThemeColourContrastTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace MasterSafe.Tests;

/// <summary>
/// The blue and high contrast themes of the computer and the phone, read from their App.axaml, against WCAG 2.2: 4.5:1 for
/// text and buttons.
/// </summary>
public sealed class ThemeColourContrastTests
{
    private static string Root([CallerFilePath] string path = "") => Path.Combine(Path.GetDirectoryName(path)!, "..", "..");

    private static readonly string Desktop = File.ReadAllText(Path.Combine(Root(), "src", "MasterSafe.App", "App.axaml"));
    private static readonly string Phone = File.ReadAllText(Path.Combine(Root(), "src", "MasterSafe.Mobile", "App.axaml"));

    private static double Luminance(string hex)
    {
        static double C(string h, int i)
        {
            var s = int.Parse(h.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        var h = hex.TrimStart('#');
        return (0.2126 * C(h, 0)) + (0.7152 * C(h, 2)) + (0.0722 * C(h, 4));
    }

    private static double Ratio(string a, string b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static string Colour(string xaml, string variant, string key)
    {
        var section = Regex.Match(xaml, $@"<ResourceDictionary x:Key=""\{{x:Static [\w:.]+\.{variant}\}}"">(.*?)</ResourceDictionary>", RegexOptions.Singleline);
        section.Success.Should().BeTrue($"{variant} exists");
        var m = Regex.Match(section.Groups[1].Value, $@"x:Key=""{key}"" Color=""(#[0-9A-Fa-f]{{6}})""");
        if (!m.Success)
        {
            m = Regex.Match(section.Groups[1].Value, $@"<Color x:Key=""{key}"">(#[0-9A-Fa-f]{{6}})</Color>");
        }

        m.Success.Should().BeTrue($"{key} is set in {variant}");
        return m.Groups[1].Value;
    }

    [Theory]
    [InlineData("BlueLight")]
    [InlineData("BlueDark")]
    [InlineData("HighContrast")]
    public void The_phone_themes_keep_text_readable(string variant)
    {
        foreach (var (fore, back) in new[]
        {
            ("AccentTextBrush", "PageBrush"), ("AccentTextBrush", "CardBrush"), ("MutedBrush", "CardBrush"), ("MutedBrush", "PageBrush"),
            ("DangerBrush", "CardBrush"), ("ButtonForeground", "ButtonBackground"), ("ButtonForegroundPointerOver", "ButtonBackgroundPointerOver"),
            ("ButtonForegroundPressed", "ButtonBackgroundPressed"), ("AccentButtonForeground", "AccentButtonBackground"),
            ("AccentButtonForegroundPointerOver", "AccentButtonBackgroundPointerOver"), ("AccentButtonForegroundPressed", "AccentButtonBackgroundPressed"),
            ("ExpanderHeaderForeground", "ExpanderHeaderBackground"), ("ExpanderHeaderForegroundPointerOver", "ExpanderHeaderBackgroundPointerOver"),
            ("ExpanderHeaderForegroundPressed", "ExpanderHeaderBackgroundPressed"), ("ExpanderChevronForeground", "ExpanderHeaderBackground"),
        })
        {
            Ratio(Colour(Phone, variant, fore), Colour(Phone, variant, back)).Should().BeGreaterThanOrEqualTo(4.5, $"{fore} on {back} in {variant}");
        }
    }

    [Theory]
    [InlineData("BlueLightVariant", "#FFFFFF")]
    [InlineData("BlueDarkVariant", "#000000")]
    public void The_computer_blue_themes_keep_text_readable(string variant, string accentText)
    {
        foreach (var (fore, back) in new[]
        {
            ("DangerBrush", "CardBrush"), ("CodeBrush", "CardBrush"), ("TimerBrush", "CardBrush"),
            ("ButtonForeground", "ButtonBackground"), ("ButtonForegroundPointerOver", "ButtonBackgroundPointerOver"),
            ("ButtonForegroundPressed", "ButtonBackgroundPressed"),
        })
        {
            Ratio(Colour(Desktop, variant, fore), Colour(Desktop, variant, back)).Should().BeGreaterThanOrEqualTo(4.5, $"{fore} on {back} in {variant}");
        }

        Ratio(Colour(Desktop, variant, "SystemAccentColor"), accentText).Should().BeGreaterThanOrEqualTo(4.5, "text on accent buttons");
    }
}
