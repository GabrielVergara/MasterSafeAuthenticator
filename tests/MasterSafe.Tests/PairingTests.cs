// File:    PairingTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using FluentAssertions;
using MasterSafe.App.ViewModels;
using MasterSafe.Backup;
using MasterSafe.Crypto;
using Xunit;

namespace MasterSafe.Tests;

public sealed class PairingTests
{
    private static readonly Argon2Parameters FastKdf = new() { MemorySizeKib = 8192, Iterations = 1, DegreeOfParallelism = 1, KeyLength = 32 };
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);

    private static PairingInfo Info() => new()
    {
        WebDavUrl = "https://dav.example.com/backups/",
        WebDavUser = "me",
        WebDavPassword = "p@ss",
        Key = Convert.ToBase64String(SyncCode.NewKey()),
        ExpiresUtc = Now + PairingCode.Lifetime,
    };

    [Fact]
    public void The_phone_reads_what_the_computer_put_in_the_QR_code_with_the_PIN()
    {
        var info = Info();
        var pin = PairingCode.NewPin();
        pin.Should().MatchRegex("^[0-9]{8}$");
        var text = PairingCode.Create(info, pin, FastKdf);

        text.Should().StartWith(PairingCode.Prefix).And.NotContain("dav.example.com").And.NotContain("p@ss");
        PairingCode.Open(text, PairingCode.FormatPin(pin), Now).Should().BeEquivalentTo(info);
    }

    [Fact]
    public void A_wrong_PIN_an_old_code_or_a_changed_code_open_nothing()
    {
        var text = PairingCode.Create(Info(), "12345678", FastKdf);

        Error(() => PairingCode.Open(text, "12345679", Now)).Should().Be(PairingError.WrongPin);
        Error(() => PairingCode.Open(text, "12345678", Now + TimeSpan.FromMinutes(14))).Should().Be(PairingError.Expired);
        Error(() => PairingCode.Open(text, "12345678", Now - TimeSpan.FromHours(1))).Should().Be(PairingError.Expired);
        var changed = text[..^5] + (text[^5] == 'A' ? 'B' : 'A') + text[^4..];
        Error(() => PairingCode.Open(changed, "12345678", Now)).Should().Be(PairingError.WrongPin);
        Error(() => PairingCode.Open("otpauth://totp/x?secret=JBSWY3DPEHPK3PXP", "12345678", Now)).Should().Be(PairingError.NotPairing);
        Error(() => PairingCode.Open(PairingCode.Prefix + "!!!", "12345678", Now)).Should().Be(PairingError.NotPairing);
    }

    [Fact]
    public void A_made_up_code_cannot_ask_for_huge_Argon2_settings()
    {
        var huge = FastKdf with { MemorySizeKib = 4 * 1024 * 1024 };
        var text = PairingCode.Create(Info(), "12345678", FastKdf);
        var data = Convert.FromBase64String(Pad(text[PairingCode.Prefix.Length..]));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(16), huge.MemorySizeKib);
        var forged = PairingCode.Prefix + Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        Error(() => PairingCode.Open(forged, "12345678", Now)).Should().Be(PairingError.NotPairing);
    }

    [Fact]
    public void The_computer_shows_a_QR_code_and_PIN_only_for_WebDAV_and_forgets_them()
    {
        HeadlessUi.Run(() =>
        {
            var sync = new SyncViewModel { Clock = () => Now, PairingKdf = FastKdf };
            sync.CanAddPhone.Should().BeFalse();
            sync.Settings = new SyncSettings { Folder = "C:/sync", Key = Info().Key };
            sync.AddPhoneCommand.ExecuteAsync(null);
            sync.IsPairing.Should().BeFalse();
            sync.Status.Should().Contain("WebDAV");

            var info = Info();
            sync.Settings = new SyncSettings { UseWebDav = true, WebDavUrl = info.WebDavUrl, WebDavUser = "me", WebDavPassword = "p@ss", Key = info.Key };
            sync.CanAddPhone.Should().BeTrue();
            _ = sync.AddPhoneCommand.ExecuteAsync(null);
            for (var i = 0; i < 200 && sync.PairText is null; i++)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Thread.Sleep(10);
            }

            sync.IsPairing.Should().BeTrue();
            var opened = PairingCode.Open(sync.PairText!, sync.PairPin!, Now);
            opened.Key.Should().Be(info.Key);
            opened.WebDavPassword.Should().Be("p@ss");

            sync.ClearSecrets();
            sync.IsPairing.Should().BeFalse();
            sync.PairPin.Should().BeNull();
        });
    }

    private static PairingError? Error(Action open)
    {
        try
        {
            open();
            return null;
        }
        catch (PairingException ex)
        {
            return ex.Error;
        }
    }

    private static string Pad(string b64url)
    {
        var b64 = b64url.Replace('-', '+').Replace('_', '/');
        return b64 + (b64.Length % 4) switch { 2 => "==", 3 => "=", _ => string.Empty };
    }
}
