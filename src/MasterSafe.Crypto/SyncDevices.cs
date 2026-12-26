// File:    SyncDevices.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

namespace MasterSafe.Crypto;

/// <summary>The list of devices that sync a vault: how two lists join, and how a device writes its own line.</summary>
public static class SyncDevices
{
    /// <summary>A device that syncs but sends no change still writes its line this often, so the list shows it is in use.</summary>
    public static readonly TimeSpan RefreshAfter = TimeSpan.FromDays(30);

    /// <summary>
    /// Joins two lists. The result does not depend on the order: the first time added, the last time seen and the last
    /// removal win, and the name comes from the newer line.
    /// </summary>
    public static IReadOnlyList<SyncDevice> Merge(IEnumerable<SyncDevice> a, IEnumerable<SyncDevice> b)
    {
        var result = new Dictionary<Guid, SyncDevice>();
        foreach (var device in a.Concat(b).Where(d => d.Id != Guid.Empty))
        {
            if (!result.TryGetValue(device.Id, out var known))
            {
                result[device.Id] = device;
                continue;
            }

            var newer = device.LastSeenUtc > known.LastSeenUtc
                || (device.LastSeenUtc == known.LastSeenUtc && string.CompareOrdinal(device.Name, known.Name) > 0) ? device : known;
            result[device.Id] = newer with
            {
                AddedUtc = device.AddedUtc < known.AddedUtc ? device.AddedUtc : known.AddedUtc,
                RemovedUtc = Max(device.RemovedUtc, known.RemovedUtc),
            };
        }

        return Order(result.Values);
    }

    /// <summary>
    /// Writes this device's line when it is missing, renamed, old, or when a file is sent anyway. A device removed from the
    /// list does not add itself again.
    /// </summary>
    public static IReadOnlyList<SyncDevice> Touch(IReadOnlyList<SyncDevice> devices, Guid id, string name, bool isPhone, DateTimeOffset now, bool sendingAnyway)
    {
        ArgumentNullException.ThrowIfNull(devices);
        name = Clean(name);
        var mine = devices.FirstOrDefault(d => d.Id == id);
        if (mine is { RemovedUtc: not null })
        {
            return devices;
        }

        if (mine is not null && !sendingAnyway && mine.Name == name && mine.IsPhone == isPhone && now - mine.LastSeenUtc < RefreshAfter)
        {
            return devices;
        }

        var line = (mine ?? new SyncDevice { Id = id, AddedUtc = now }) with { Name = name, IsPhone = isPhone, LastSeenUtc = now };
        return Order(devices.Where(d => d.Id != id).Append(line));
    }

    /// <summary>Marks a device as removed.</summary>
    public static IReadOnlyList<SyncDevice> Remove(IReadOnlyList<SyncDevice> devices, Guid id, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(devices);
        return devices.Select(d => d.Id == id ? d with { RemovedUtc = now } : d).ToList();
    }

    /// <summary>A name fit to show: one line, not too long.</summary>
    public static string Clean(string? name)
    {
        var text = new string((name ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim();
        return text.Length == 0 ? "Device" : text.Length > SyncDevice.MaxNameLength ? text[..SyncDevice.MaxNameLength] : text;
    }

    // The newest lines are kept, removed ones last, and the order is fixed so two computers store the same thing.
    private static List<SyncDevice> Order(IEnumerable<SyncDevice> devices) => devices
        .OrderBy(d => d.RemovedUtc is null ? 0 : 1).ThenByDescending(d => d.LastSeenUtc).ThenBy(d => d.Id)
        .Take(SyncDevice.MaxKept).ToList();

    private static DateTimeOffset? Max(DateTimeOffset? a, DateTimeOffset? b) => a is null ? b : b is null ? a : a > b ? a : b;
}
