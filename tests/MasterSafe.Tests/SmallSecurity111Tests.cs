// File:    SmallSecurity111Tests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using FluentAssertions;
using MasterSafe.App.Services;
using MasterSafe.App.ViewModels;
using MasterSafe.Core;
using MasterSafe.Crypto;
using Xunit;

namespace MasterSafe.Tests;

/// <summary>1.11: a new master password checked against breaches, the check-up on Linux and on Argon2id, hidden codes on Linux.</summary>
public sealed class SmallSecurity111Tests : IDisposable
{
    private const string Strong = "correct horse battery staple 42";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ms-sec111-" + Guid.NewGuid().ToString("N"));

    public SmallSecurity111Tests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData("short", "at least 12")]
    [InlineData("aaaaaaaaaaaaaaaa", "too easy to guess")]
    public void A_new_master_password_must_be_long_and_hard_to_guess(string password, string reason)
        => MasterPasswordRules.WhyWeak(password).Should().Contain(reason);

    [Fact]
    public void A_long_phrase_is_accepted() => MasterPasswordRules.WhyWeak(Strong).Should().BeNull();

    [Fact]
    public async Task The_breach_check_stops_a_leaked_master_password_but_never_a_network_failure()
    {
        var password = SecretText.From(Strong);
        (await MasterPasswordRules.WhyBreachedAsync(password, null)).Should().BeNull("the check is off unless allowed");
        (await MasterPasswordRules.WhyBreachedAsync(password, _ => Task.FromResult(0))).Should().BeNull();
        (await MasterPasswordRules.WhyBreachedAsync(password, _ => Task.FromResult(1234))).Should()
            .Contain($"{1234:N0} times in known data breaches");
        (await MasterPasswordRules.WhyBreachedAsync(password, _ => throw new HttpRequestException("offline"))).Should()
            .BeNull("a new password is never blocked by the network");
    }

    [Fact]
    public async Task Change_master_password_refuses_a_weak_or_leaked_one_before_touching_the_vault()
    {
        var settings = new SettingsViewModel(new SettingsStore(Path.Combine(_folder, "settings.json")));
        var changes = 0;
        settings.ChangePasswordHandler = (_, _) => { changes++; return Task.FromResult<string?>(null); };
        settings.CurrentPassword = Strong;

        settings.NewPassword = settings.ConfirmNewPassword = "aaaaaaaaaaaaaaaa";
        await settings.ChangePasswordCommand.ExecuteAsync(null);
        settings.PasswordChangeStatus.Should().Contain("too easy to guess", "only the length was checked here before");

        settings.NewPassword = settings.ConfirmNewPassword = "a different long phrase 77";
        settings.CheckBreaches = _ => Task.FromResult<string?>("leaked");
        await settings.ChangePasswordCommand.ExecuteAsync(null);
        settings.PasswordChangeStatus.Should().Be("leaked");
        changes.Should().Be(0);

        settings.CheckBreaches = _ => Task.FromResult<string?>(null);
        await settings.ChangePasswordCommand.ExecuteAsync(null);
        changes.Should().Be(1);
    }

    private static CheckupInput Input(bool canBlock = true, bool hideCodes = false, Argon2Parameters? kdf = null)
        => new(5, true, true, 30, true, true, true, 2, canBlock, hideCodes, kdf);

    [Fact]
    public void On_Linux_the_check_up_asks_for_hidden_codes_instead_of_a_capture_block_it_cannot_have()
    {
        SecurityCheckup.Run(Input()).Should().Contain(i => i.Title == "Screen capture protection");

        var linux = SecurityCheckup.Run(Input(canBlock: false));
        linux.Should().NotContain(i => i.Title == "Screen capture protection");
        linux.Single(i => i.Title == "Codes hidden until clicked").IsGood.Should().BeFalse();
        SecurityCheckup.Run(Input(canBlock: false, hideCodes: true)).Single(i => i.Title == "Codes hidden until clicked").IsGood.Should().BeTrue();
    }

    [Fact]
    public void The_check_up_says_when_the_master_password_costs_little_to_guess()
    {
        SecurityCheckup.Run(Input()).Should().NotContain(i => i.Title == "Master password protection", "unknown settings are not judged");
        SecurityCheckup.Run(Input(kdf: Argon2Parameters.Default)).Single(i => i.Title == "Master password protection").IsGood.Should().BeTrue();

        var weak = SecurityCheckup.Run(Input(kdf: Argon2Parameters.Default with { MemorySizeKib = 64 * 1024 }))
            .Single(i => i.Title == "Master password protection");
        weak.IsGood.Should().BeFalse();
        weak.Detail.Should().Contain("64 MiB").And.Contain("Test and strengthen");
    }

    [Fact]
    public void Codes_are_hidden_at_first_on_Linux_only()
        => new AppSettings().HideCodes.Should().Be(OperatingSystem.IsLinux());
}
