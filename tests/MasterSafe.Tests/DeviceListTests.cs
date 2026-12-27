// File:    DeviceListTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using FluentAssertions;
using MasterSafe.App.ViewModels;
using MasterSafe.Backup;
using MasterSafe.Core;
using MasterSafe.Crypto;
using Xunit;

namespace MasterSafe.Tests;

/// <summary>The list of devices that sync a vault, a new sync code, and site icons for codes.</summary>
public sealed class DeviceListTests
{
    private readonly AppendOnlyServer _server = new();
    private readonly byte[] _key = SyncCode.NewKey();
    private DateTime _time = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    private WebDavBackupProvider Provider() => new(new HttpClient(_server), new Uri("https://dav.example.org/backups/"));

    private SyncService Service(int minutes = 1) => new(new AesGcmEncryptionService(), () => _time = _time.AddMinutes(minutes));

    private VaultContents Vault(string title) => new()
    {
        Passwords = [new PasswordEntry { Title = title, Password = "pw-one-long-enough" }],
        Sync = new SyncSettings { Key = Convert.ToBase64String(_key), UseWebDav = true, WebDavUrl = "https://dav.example.org/backups/" },
    };

    [Fact]
    public async Task EachDevice_AddsItself_AndTheListsEndUpTheSame_WithoutEndlessFiles()
    {
        var pc = Vault("From the computer");
        var phone = Vault("From the phone");
        var me = new SyncSelf("DESKTOP-1", IsPhone: false);
        var tel = new SyncSelf("Galaxy A34 5G", IsPhone: true);

        pc = (await Service().RunAsync(pc, Provider(), me)).Contents;
        phone = (await Service().RunAsync(phone, Provider(), tel)).Contents;
        pc = (await Service().RunAsync(pc, Provider(), me)).Contents;
        var files = _server.Files.Count;
        for (var i = 0; i < 3; i++)
        {
            pc = (await Service().RunAsync(pc, Provider(), me)).Contents;
            phone = (await Service().RunAsync(phone, Provider(), tel)).Contents;
        }

        _server.Files.Should().HaveCount(files, "a device only writes its line again with a change, or after a month");
        pc.Devices.Select(d => (d.Name, d.IsPhone)).Should().BeEquivalentTo([("DESKTOP-1", false), ("Galaxy A34 5G", true)]);
        VaultMerger.StateHash(pc).Should().Be(VaultMerger.StateHash(phone));
        pc.Sync!.DeviceId.Should().Be(pc.Devices.Single(d => !d.IsPhone).Id);

        _time = _time.AddDays(31);
        phone = (await Service().RunAsync(phone, Provider(), tel)).Contents;
        _server.Files.Should().HaveCount(files + 1, "a month later the phone shows it is still in use");
        phone.Devices.Single(d => d.IsPhone).LastSeenUtc.Should().BeAfter(phone.Devices.Single(d => d.IsPhone).AddedUtc.AddDays(30));
    }

    [Fact]
    public void Merge_IsTheSameEitherWay_AndARemovedDeviceDoesNotAddItselfAgain()
    {
        var id = Guid.NewGuid();
        var t = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var a = new[] { new SyncDevice { Id = id, Name = "Old name", AddedUtc = t, LastSeenUtc = t } };
        var b = SyncDevices.Remove([new SyncDevice { Id = id, Name = "New name", AddedUtc = t.AddDays(1), LastSeenUtc = t.AddDays(2) }], id, t.AddDays(3));

        var ab = SyncDevices.Merge(a, b);
        ab.Should().BeEquivalentTo(SyncDevices.Merge(b, a));
        ab.Single().Should().Match<SyncDevice>(d => d.Name == "New name" && d.AddedUtc == t && d.RemovedUtc == t.AddDays(3) && !d.IsListed);

        SyncDevices.Touch(ab, id, "New name", false, t.AddDays(40), sendingAnyway: true).Should().BeSameAs(ab);
        SyncDevices.Clean(new string('x', 200) + "\n").Should().HaveLength(SyncDevice.MaxNameLength);
        SyncDevices.Clean(" \t").Should().Be("Device");
    }

    [Fact]
    public async Task AfterANewCode_FilesFromAShutOutDevice_AreIgnored_AndThisComputerStillSends()
    {
        var pc = (await Service().RunAsync(Vault("Mine"), Provider(), new SyncSelf("PC", false))).Contents;
        var lost = (await Service().RunAsync(Vault("Lost phone") with { }, Provider(), new SyncSelf("Lost", true))).Contents;

        var newKey = SyncCode.NewKey();
        pc = pc with { Sync = pc.Sync! with { Key = Convert.ToBase64String(newKey), LastStateHash = null } };
        lost = (await Service().RunAsync(lost with { Passwords = [.. lost.Passwords, new PasswordEntry { Title = "After", Password = "pw-one-long-enough" }] }, Provider(), new SyncSelf("Lost", true))).Contents;

        var result = await Service().RunAsync(pc, Provider(), new SyncSelf("PC", false));
        result.Rejected.Should().BeGreaterThan(0);
        result.Uploaded.Should().NotBeNull("a sync that worked before goes on when files in another code turn up");
        result.Contents.Passwords.Select(p => p.Title).Should().NotContain("After");
    }

    [Fact]
    public async Task NewCode_OnTheComputer_ChangesTheKey_AndTakesTheOthersOffTheList()
    {
        var me = Guid.NewGuid();
        var other = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var sync = new SyncViewModel
        {
            Settings = new SyncSettings { Key = Convert.ToBase64String(_key), UseWebDav = true, DeviceId = me },
        };
        sync.Devices = [new SyncDevice { Id = me, Name = "PC", AddedUtc = now, LastSeenUtc = now }, new SyncDevice { Id = other, Name = "Phone", IsPhone = true, AddedUtc = now, LastSeenUtc = now }];
        SyncSettings? saved = null;
        sync.SettingsChanged = s => { saved = s; return Task.CompletedTask; };

        sync.DeviceRows.Should().HaveCount(2);
        sync.DeviceRows.Single(r => r.Id == me).CanRemove.Should().BeFalse("this computer cannot remove itself");
        sync.AskNewCodeCommand.Execute(null);
        sync.IsAskingNewCode.Should().BeTrue();
        await sync.NewCodeCommand.ExecuteAsync(null);

        saved!.Key.Should().NotBe(Convert.ToBase64String(_key));
        saved.LastStateHash.Should().BeNull();
        sync.Devices.Single(d => d.Id == other).IsListed.Should().BeFalse();
        sync.DeviceRows.Should().ContainSingle(r => r.Id == me);
        sync.ClearSecrets();
        sync.DeviceRows.Should().BeEmpty();
    }

    [Fact]
    public void SiteIcon_ComesFromAPasswordOfTheSameSite_ByNameOrAddress()
    {
        var icons = SiteIcon.Collect(
        [
            new PasswordEntry { Password = "p", Title = "My GitHub", Url = "https://www.github.com/login", IconPng = "gh" },
            new PasswordEntry { Password = "p", Title = "Google", IconPng = "g" },
            new PasswordEntry { Password = "p", Title = "No icon", Url = "https://example.org" },
            new PasswordEntry { Password = "p", Title = "Gone", Url = "https://gone.org", IconPng = "x", DeletedUtc = DateTimeOffset.UtcNow },
        ]);

        SiteIcon.Find(icons, "GitHub").Should().Be("gh");
        SiteIcon.Find(icons, "github.com").Should().Be("gh");
        SiteIcon.Find(icons, "google").Should().Be("g");
        SiteIcon.Find(icons, "Example").Should().BeNull();
        SiteIcon.Find(icons, "Gone").Should().BeNull();
        SiteIcon.Find(icons, "").Should().BeNull();
    }

    [Fact]
    public void Shown_HidesAnOldInstallOfTheSameDevice_ButNotAnotherDevice()
    {
        var t = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
        Guid oldPhone = Guid.NewGuid(), newPhone = Guid.NewGuid(), computer = Guid.NewGuid(), twin = Guid.NewGuid();
        var list = SyncDevices.Touch([], oldPhone, "Galaxy A34", true, t, false);
        list = SyncDevices.Touch(list, computer, "Galaxy A34", false, t, false);
        list = SyncDevices.Touch(list, newPhone, "Galaxy A34", true, t.AddDays(1), false);

        // The old phone was not seen after the new install joined. The computer of the same name is another kind.
        SyncDevices.Shown(list, computer).Select(d => d.Id).Should().BeEquivalentTo([newPhone, computer]);
        SyncDevices.Shown(list, oldPhone).Select(d => d.Id).Should().Contain(oldPhone, "a device always sees its own line");
        list.Should().HaveCount(3, "nothing is removed");

        // Another phone of that name joins; once the first one syncs again, both show.
        list = SyncDevices.Touch(list, twin, "Galaxy A34", true, t.AddDays(2), false);
        SyncDevices.Shown(list, computer).Select(d => d.Id).Should().NotContain(newPhone);
        list = SyncDevices.Touch(list, newPhone, "Galaxy A34", true, t.AddDays(3), true);
        SyncDevices.Shown(list, computer).Select(d => d.Id).Should().BeEquivalentTo([newPhone, twin, computer]);
    }
}
