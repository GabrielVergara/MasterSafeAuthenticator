// File:    HelpAndAboutTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using FluentAssertions;
using MasterSafe.App;
using MasterSafe.App.Help;
using MasterSafe.App.ViewModels;
using MasterSafe.Platform;
using Xunit;

namespace MasterSafe.Tests;

public class HelpAndAboutTests
{
    [Fact]
    public void HelpContent_HasTopicsWithBodies()
    {
        HelpContent.Topics.Should().NotBeEmpty();
        HelpContent.Topics.Should().OnlyContain(t =>
            !string.IsNullOrWhiteSpace(t.Title)
            && !string.IsNullOrWhiteSpace(t.Summary)
            && !string.IsNullOrWhiteSpace(t.Body));
    }

    [Fact]
    public void HelpViewModel_SelectsFirstTopicByDefault()
    {
        var vm = new HelpViewModel();

        vm.Topics.Should().NotBeEmpty();
        vm.SelectedTopic.Should().Be(vm.Topics[0]);
    }

    [Fact]
    public void AboutViewModel_ExposesProductMetadata()
    {
        var vm = new AboutViewModel();

        vm.ProductName.Should().Be(AppInfo.ProductName);
        vm.Version.Should().NotBeNullOrWhiteSpace();
        vm.ProjectUrl.Should().Contain("github.com");
        vm.WebsiteUrl.Should().Be("https://www.gabriel-vergara.com/");
    }

    [Fact]
    public void MainWindow_ShowHelp_NavigatesToHelp()
    {
        var vm = new MainWindowViewModel();

        vm.ShowHelpCommand.Execute(null);

        vm.CurrentPage.Should().Be(vm.Help);
    }

    [Fact]
    public void MainWindow_ShowAbout_RaisesAboutRequested()
    {
        var vm = new MainWindowViewModel();
        var raised = false;
        vm.AboutRequested += (_, _) => raised = true;

        vm.ShowAboutCommand.Execute(null);

        raised.Should().BeTrue();
    }

    [Fact]
    public void SignInScreen_OpensHelpAndAbout_WithoutUnlocking()
    {
        var vm = new MainWindowViewModel();
        vm.IsUnlocked.Should().BeFalse();
        var about = false;
        vm.AboutRequested += (_, _) => about = true;

        vm.Login.ShowHelpCommand.Execute(null);
        vm.CurrentPage.Should().Be(vm.Help);
        vm.IsLockedHelp.Should().BeTrue();

        vm.BackToSignInCommand.Execute(null);
        vm.CurrentPage.Should().Be(vm.Login);
        vm.IsLockedHelp.Should().BeFalse();

        vm.HelpShortcutCommand.Execute(null);
        vm.CurrentPage.Should().Be(vm.Help);
        vm.HelpShortcutCommand.Execute(null);
        vm.CurrentPage.Should().Be(vm.Login, "F1 again goes back to sign in");

        vm.Login.ShowAboutCommand.Execute(null);
        about.Should().BeTrue();
    }

    [Theory]
    [InlineData("en", "https://www.gabriel-vergara.com/mastersafe/")]
    [InlineData("es", "https://www.gabriel-vergara.com/es/mastersafe/")]
    [InlineData("fi", "https://www.gabriel-vergara.com/fi/mastersafe/")]
    [InlineData("xx", "https://www.gabriel-vergara.com/mastersafe/")]
    public void ThePageOfMasterSafe_IsInTheLanguageOfTheApp_OnDesktopAndPhone(string language, string expected)
    {
        AppInfo.PageUrl(language).Should().Be(expected);
        MasterSafe.Mobile.ViewModels.MainViewModel.PageUrlFor(language).Should().Be(expected);
        AboutViewModel.IsAllowedLink(expected).Should().BeTrue();
    }

    [Theory]
    [InlineData("en", "https://www.gabriel-vergara.com/mastersafe-manual/")]
    [InlineData("es", "https://www.gabriel-vergara.com/es/mastersafe-manual/")]
    [InlineData("fi", "https://www.gabriel-vergara.com/fi/mastersafe-manual/")]
    [InlineData("xx", "https://www.gabriel-vergara.com/mastersafe-manual/")]
    public void Manual_OpensInTheLanguageOfTheApp_FromHelp(string language, string expected)
    {
        AppInfo.ManualUrl(language).Should().Be(expected);
        AboutViewModel.IsAllowedLink(expected).Should().BeTrue();

        var opened = new List<string>();
        var help = new HelpViewModel { UrlOpener = opened.Add };
        help.OpenManualCommand.Execute(null);
        opened.Should().ContainSingle().Which.Should().EndWith("/mastersafe-manual/");
    }

    [Fact]
    public void TrayDefaultMenu_IncludesAbout()
    {
        TrayCommands.DefaultMenu.Should().Contain(i => i.Id == TrayCommands.About);
    }
}
