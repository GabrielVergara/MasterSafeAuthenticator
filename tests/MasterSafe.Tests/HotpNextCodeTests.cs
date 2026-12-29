// File:    HotpNextCodeTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using FluentAssertions;
using MasterSafe.App.ViewModels;
using MasterSafe.Core;
using Xunit;

namespace MasterSafe.Tests;

/// <summary>The Next code button of counter-based (HOTP) accounts on the codes page.</summary>
public sealed class HotpNextCodeTests
{
    // The test key of RFC 4226, appendix D (ASCII "12345678901234567890"): counter 0, 1 and 2 give these codes.
    private static readonly string RfcSecret = Base32.Encode(System.Text.Encoding.ASCII.GetBytes("12345678901234567890"));

    private static OtpAccount Hotp(long counter = 0) => new()
    {
        Issuer = "MasterSafe Demo", Label = "demo-hotp", Secret = RfcSecret, Type = OtpType.Hotp, Counter = counter,
    };

    private static DashboardViewModel Dashboard(params OtpAccount[] accounts)
    {
        var vm = new DashboardViewModel(startTimer: false);
        vm.Load(accounts);
        return vm;
    }

    [Fact]
    public void NextCode_MovesTheCounterOn_ShowsTheFollowingCode_AndSavesOnce()
    {
        var account = Hotp();
        var vm = Dashboard(account);
        var saves = 0;
        vm.AccountsChanged += (_, _) => saves++;
        vm.Accounts[0].Code.Should().Be("755224");
        vm.Accounts[0].IsCounterBased.Should().BeTrue();

        vm.NextCodeCommand.Execute(vm.Accounts[0]);
        vm.NextCodeCommand.Execute(vm.Accounts[0]);

        var item = vm.Accounts.Should().ContainSingle().Subject;
        item.Code.Should().Be("359152");
        item.Account.Counter.Should().Be(2);
        item.CounterText.Should().Be("Counter: 2");
        item.Id.Should().Be(account.Id);
        item.Issuer.Should().Be("MasterSafe Demo");
        vm.Shown.Should().ContainSingle().Which.Should().BeSameAs(item);
        vm.StatusMessage.Should().Be("Next code for MasterSafe Demo.");
        saves.Should().Be(2);
    }

    [Fact]
    public void NextCode_IsNotOfferedForTimeBasedCodes_AndDoesNothingThere()
    {
        var vm = Dashboard(new OtpAccount { Issuer = "GitHub", Secret = "JBSWY3DPEHPK3PXP" });
        var saves = 0;
        vm.AccountsChanged += (_, _) => saves++;
        var item = vm.Accounts[0];
        item.IsCounterBased.Should().BeFalse();

        vm.NextCodeCommand.Execute(item);

        vm.Accounts[0].Should().BeSameAs(item);
        saves.Should().Be(0);
    }

    [Fact]
    public void NextCode_StopsAtTheLastCounter_InsteadOfWrappingAround()
    {
        var vm = Dashboard(Hotp(long.MaxValue));
        var saves = 0;
        vm.AccountsChanged += (_, _) => saves++;

        vm.NextCodeCommand.Execute(vm.Accounts[0]);

        vm.Accounts[0].Account.Counter.Should().Be(long.MaxValue);
        vm.StatusMessage.Should().Be("This account has no more codes.");
        saves.Should().Be(0);
    }

    [Fact]
    public void NextCode_KeepsACodeTheUserHadShown_AndCoversOneThatWasCovered()
    {
        var vm = Dashboard(Hotp(), Hotp());
        vm.HideCodes = true;
        vm.Accounts[0].ToggleReveal();
        vm.Accounts[0].IsHidden.Should().BeFalse();

        vm.NextCodeCommand.Execute(vm.Accounts[0]);
        vm.NextCodeCommand.Execute(vm.Accounts[1]);

        vm.Accounts[0].IsHidden.Should().BeFalse();
        vm.Accounts[0].DisplayCode.Should().Be("287 082");
        vm.Accounts[1].IsHidden.Should().BeTrue();
    }

    [Fact]
    public void NextCode_OnAnAccountThatIsNoLongerListed_DoesNothing()
    {
        var vm = Dashboard(Hotp());
        var gone = new OtpItemViewModel(Hotp());
        var saves = 0;
        vm.AccountsChanged += (_, _) => saves++;

        vm.NextCodeCommand.Execute(gone);
        vm.NextCodeCommand.Execute(null);

        vm.Accounts[0].Account.Counter.Should().Be(0);
        saves.Should().Be(0);
    }
}
