// File:    ScreenGuard.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Android.App;
using Android.Views;
using Android.Widget;
using MasterSafe.Mobile.Services;

namespace MasterSafe.Android;

/// <summary>
/// Keeps MasterSafe's screens out of screenshots and away from other apps' overlays, so an app drawing over MasterSafe
/// (tapjacking) cannot fake a screen on top of it or trick a tap through to it.
/// </summary>
internal static class ScreenGuard
{
    /// <summary>Call in OnCreate, before base.OnCreate.</summary>
    public static void Protect(Activity activity)
    {
        // No screenshots, no screen recording and a blank preview in the recent apps list.
        activity.Window?.SetFlags(WindowManagerFlags.Secure, WindowManagerFlags.Secure);

        // Android 12 and newer hide other apps' overlay windows while this screen shows (HIDE_OVERLAY_WINDOWS).
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            activity.Window?.SetHideOverlayWindows(true);
        }
    }

    /// <summary>
    /// True when a tap came through another app's window covering MasterSafe: the tap is dropped and the person is told
    /// once per touch. Older Android versions cannot hide overlays, so this is their protection.
    /// </summary>
    public static bool Blocks(Activity activity, MotionEvent? e)
    {
        if (e is null || (e.Flags & MotionEventFlags.WindowIsObscured) == 0)
        {
            return false;
        }

        if (e.Action == MotionEventActions.Down)
        {
            Toast.MakeText(activity, Loc.T("Another app is drawing over MasterSafe, so taps are ignored. Close that app's bubble or filter, then try again."), ToastLength.Long)?.Show();
        }

        return true;
    }
}
