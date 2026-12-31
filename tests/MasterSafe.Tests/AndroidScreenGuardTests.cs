// File:    AndroidScreenGuardTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace MasterSafe.Tests;

/// <summary>
/// The Android app cannot run here, so these read its sources: every screen must be guarded against screenshots and
/// other apps' overlays (tapjacking), and the manifest must ask for the permission that hides overlays.
/// </summary>
public sealed class AndroidScreenGuardTests
{
    private static readonly string AndroidFolder = Path.Combine(RepoRoot(), "src", "MasterSafe.Android");

    [Fact]
    public void Every_screen_is_kept_out_of_screenshots_and_drops_taps_through_overlays()
    {
        var activities = Directory.GetFiles(AndroidFolder, "*.cs")
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"^\[Activity\(", RegexOptions.Multiline))
            .ToList();
        activities.Should().HaveCountGreaterThanOrEqualTo(3, "MainActivity, ScanActivity and AutofillActivity");

        foreach (var file in activities)
        {
            var code = File.ReadAllText(file);
            code.Should().Contain("ScreenGuard.Protect(this);", Path.GetFileName(file));
            code.Should().Contain("ScreenGuard.Blocks(this, ev) || base.DispatchTouchEvent(ev)", Path.GetFileName(file));
        }

        var guard = File.ReadAllText(Path.Combine(AndroidFolder, "ScreenGuard.cs"));
        guard.Should().Contain("WindowManagerFlags.Secure").And.Contain("SetHideOverlayWindows(true)")
            .And.Contain("MotionEventFlags.WindowIsObscured");
    }

    [Fact]
    public void The_manifest_asks_to_hide_overlays()
        => File.ReadAllText(Path.Combine(AndroidFolder, "Properties", "AndroidManifest.xml"))
            .Should().Contain("<uses-permission android:name=\"android.permission.HIDE_OVERLAY_WINDOWS\" />");

    private static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string path = "")
        => Path.Combine(Path.GetDirectoryName(path)!, "..", "..");
}
