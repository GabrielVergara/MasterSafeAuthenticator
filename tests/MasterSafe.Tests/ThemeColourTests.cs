// File:    ThemeColourTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using FluentAssertions;
using MasterSafe.App;
using MasterSafe.App.Converters;
using MasterSafe.App.Services;
using MasterSafe.App.ViewModels;
using Xunit;

namespace MasterSafe.Tests;

/// <summary>The colour of the computer's themes: teal or blue, kept, and not offered with high contrast. The phone has the same.</summary>
public sealed class ThemeColourTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ms-colour-" + Guid.NewGuid().ToString("N"));
    private readonly SettingsStore _store;

    public ThemeColourTests()
    {
        Directory.CreateDirectory(_folder);
        _store = new SettingsStore(Path.Combine(_folder, "settings.json"));
    }

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Blue_is_kept_after_a_restart_and_high_contrast_turns_the_choice_off()
    {
        var page = new SettingsViewModel(_store);
        page.SelectedColour.Should().Be(AppColour.Teal);
        page.Colours.Should().Equal(AppColour.Teal, AppColour.Blue);

        page.SelectedColour = AppColour.Blue;
        _store.Load().Colour.Should().Be(AppColour.Blue);
        new SettingsViewModel(_store).SelectedColour.Should().Be(AppColour.Blue);

        page.CanChooseColour.Should().BeTrue();
        page.SelectedTheme = AppTheme.HighContrast;
        page.CanChooseColour.Should().BeFalse();

        ThemeNameConverter.Instance.Convert(AppColour.Blue, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture)
            .Should().Be("Blue (easier with colour blindness)");
    }
}
