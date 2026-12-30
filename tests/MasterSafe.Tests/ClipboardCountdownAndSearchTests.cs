// File:    ClipboardCountdownAndSearchTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using FluentAssertions;
using MasterSafe.App.Services;
using Xunit;

namespace MasterSafe.Tests;

[Collection("ClipboardPolicy")]
public sealed class ClipboardCountdownAndSearchTests
{
    private long _ms;

    private ClipboardCountdown NewCountdown() => new(new ElapsedClock(() => _ms));

    [Fact]
    public void The_bar_counts_down_in_whole_seconds_and_shows_the_end_for_a_few_seconds()
    {
        var bar = NewCountdown();
        bar.IsVisible.Should().BeFalse();

        bar.Start(TimeSpan.FromSeconds(30));
        bar.IsCounting.Should().BeTrue();
        bar.Text.Should().Be("The clipboard clears in 30 s.");
        bar.Fraction.Should().Be(1);
        bar.Announcement.Should().BeEmpty("screen readers already heard the copy message, not every second");

        _ms += 12_500;
        bar.Tick();
        bar.SecondsLeft.Should().Be(18, "seconds are rounded up");
        bar.Fraction.Should().BeApproximately(17.5 / 30, 0.001);

        bar.Finish(true);
        bar.IsCounting.Should().BeFalse();
        bar.IsVisible.Should().BeTrue();
        bar.Announcement.Should().Be("The clipboard was cleared.");

        _ms += (long)ClipboardCountdown.ResultTime.TotalMilliseconds;
        bar.Tick();
        bar.IsVisible.Should().BeFalse();
        bar.NeedsTicks.Should().BeFalse("the timer stops once the bar is gone");
    }

    [Theory]
    [InlineData(false, "The clipboard holds something else now, so it was left alone.")]
    [InlineData(null, "The clipboard could not be cleared: another program is using it. Copy something else to replace it.")]
    public void The_end_says_when_the_clipboard_was_left_alone(bool? cleared, string expected)
    {
        var bar = NewCountdown();
        bar.Finish(true);
        bar.IsVisible.Should().BeFalse("nothing was counting");

        bar.Start(TimeSpan.FromSeconds(30));
        bar.Finish(cleared);
        bar.Announcement.Should().Be(expected);
    }

    [Fact]
    public async Task Clear_now_runs_only_while_counting()
    {
        var bar = NewCountdown();
        var cleared = 0;
        bar.ClearNow = () => { cleared++; return Task.CompletedTask; };
        bar.ClearAtOnceCommand.CanExecute(null).Should().BeFalse();

        bar.Start(TimeSpan.FromSeconds(30));
        bar.ClearAtOnceCommand.CanExecute(null).Should().BeTrue();
        await bar.ClearAtOnceCommand.ExecuteAsync(null);
        cleared.Should().Be(1);
    }

    [Fact]
    public async Task The_scheduler_tells_how_each_wait_ended()
    {
        string? clipboard = null;
        var results = new List<bool?>();
        Func<Task>? fire = null;
        var scheduler = new ClipboardClearScheduler((_, action) => { fire = action; return new Stop(); });
        scheduler.Finished += results.Add;
        void Copy(string text)
        {
            clipboard = text;
            scheduler.Schedule(text, () => Task.FromResult<string?>(clipboard), () => { clipboard = null; return Task.CompletedTask; });
        }

        Copy("one");
        var first = fire!;
        Copy("two");
        await first();
        results.Should().BeEmpty("a newer copy replaced the first wait");

        await fire!();
        results.Should().Equal(true);

        Copy("three");
        clipboard = "something the user copied";
        await scheduler.ClearNowAsync();
        results.Should().Equal(true, false);
        clipboard.Should().Be("something the user copied");

        await scheduler.ClearNowAsync();
        results.Should().HaveCount(2, "nothing was waiting");
    }

    private sealed class Stop : IDisposable
    {
        public void Dispose()
        {
        }
    }

    [Fact]
    public void Esc_empties_a_search_box_but_is_left_to_the_page_when_it_is_empty()
    {
        HeadlessUi.Run(() =>
        {
            var search = new TextBox { Classes = { "search", "clearButton" }, Text = "git" };
            var other = new TextBox { Text = "keep" };

            var esc = new KeyEventArgs { Key = Key.Escape, RoutedEvent = InputElement.KeyDownEvent };
            SearchBoxes.OnKeyDown(search, esc);
            search.Text.Should().BeEmpty();
            esc.Handled.Should().BeTrue();

            var again = new KeyEventArgs { Key = Key.Escape, RoutedEvent = InputElement.KeyDownEvent };
            SearchBoxes.OnKeyDown(search, again);
            again.Handled.Should().BeFalse("Esc in an empty box still goes back or closes");

            SearchBoxes.OnKeyDown(other, new KeyEventArgs { Key = Key.Escape, RoutedEvent = InputElement.KeyDownEvent });
            other.Text.Should().Be("keep", "only search boxes are emptied");
        });
    }

    [Fact]
    public void The_x_of_a_search_box_has_a_name_for_screen_readers()
    {
        HeadlessUi.Run(() =>
        {
            var box = new TextBox { Classes = { "search", "clearButton" }, Text = "git" };
            var window = new Window { Content = box };
            window.Show();
            try
            {
                box.Focus();
                window.UpdateLayout();
                var buttons = box.GetVisualDescendants().OfType<Button>().ToList();
                buttons.Should().NotBeEmpty("the theme draws an x in a focused box with text");
                buttons.Should().OnlyContain(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Clear the search");
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Theory]
    [InlineData("src/MasterSafe.App/Views/DashboardView.axaml", 1)]
    [InlineData("src/MasterSafe.App/Views/PasswordsView.axaml", 1)]
    [InlineData("src/MasterSafe.App/Views/HelpView.axaml", 1)]
    [InlineData("src/MasterSafe.Mobile/Views/MainView.axaml", 2)]
    public void Every_search_box_can_be_emptied_with_one_tap(string file, int boxes)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), file));
        System.Text.RegularExpressions.Regex.Matches(text, "Classes=\"search clearButton\"").Count.Should().Be(boxes);
    }

    private static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string path = "")
        => Path.Combine(Path.GetDirectoryName(path)!, "..", "..");
}
