// File:    MainActivity.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Avalonia.Android;

namespace MasterSafe.Android;

[Activity(
    Label = "MasterSafe",
    Theme = "@style/MasterSafeTheme.NoActionBar",
    Icon = "@mipmap/appicon",
    MainLauncher = true,
    Exported = true,
    // One screen only: a second one would try to show the same view and stop the app.
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public sealed class MainActivity : AvaloniaMainActivity
{
    private const int CameraRequest = 1;
    private TaskCompletionSource<bool>? _cameraAnswer;

    /// <summary>The activity on screen, for the fingerprint prompt.</summary>
    internal static MainActivity? Current { get; private set; }

    /// <summary>Between OnStart and OnStop: the app is on screen.</summary>
    internal bool IsStarted { get; private set; }

    /// <summary>Asks for the camera the first time it is needed. True when allowed.</summary>
    internal Task<bool> AllowCameraAsync()
    {
        if (CheckSelfPermission(global::Android.Manifest.Permission.Camera) == Permission.Granted)
        {
            return Task.FromResult(true);
        }

        _cameraAnswer?.TrySetResult(false);
        _cameraAnswer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        RequestPermissions([global::Android.Manifest.Permission.Camera], CameraRequest);
        return _cameraAnswer.Task;
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == CameraRequest)
        {
            _cameraAnswer?.TrySetResult(grantResults.Length > 0 && grantResults[0] == Permission.Granted);
            _cameraAnswer = null;
        }
    }

    protected override void OnStart()
    {
        IsStarted = true;
        Mobile.App.Main?.OnForeground();
        base.OnStart();
    }

    /// <summary>Drops taps that came through another app's window covering this screen.</summary>
    public override bool DispatchTouchEvent(MotionEvent? ev) => ScreenGuard.Blocks(this, ev) || base.DispatchTouchEvent(ev);

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        Current = this;
        ScreenGuard.Protect(this);
        base.OnCreate(savedInstanceState);
        var filter = new global::Android.Content.IntentFilter(global::Android.Content.Intent.ActionScreenOff);
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            RegisterReceiver(_screenOff, filter, global::Android.Content.ReceiverFlags.NotExported);
        }
        else
        {
            RegisterReceiver(_screenOff, filter);
        }
    }

    // The screen going off while the app waits in the background locks at once.
    private readonly ScreenOffReceiver _screenOff = new();

    private sealed class ScreenOffReceiver : global::Android.Content.BroadcastReceiver
    {
        public override void OnReceive(global::Android.Content.Context? context, global::Android.Content.Intent? intent)
            => Mobile.App.Main?.OnBackground(screenOff: true);
    }

    protected override void OnDestroy()
    {
        UnregisterReceiver(_screenOff);
        if (Current == this)
        {
            Current = null;
        }

        base.OnDestroy();
    }

    protected override void OnStop()
    {
        IsStarted = false;

        // Leaving the app locks the vault and empties the clipboard, at once or after the time chosen under More; with the
        // screen off, always at once.
        var screenOn = (GetSystemService(PowerService) as global::Android.OS.PowerManager)?.IsInteractive != false;
        Mobile.App.Main?.OnBackground(screenOff: !screenOn);
        base.OnStop();
    }
}
