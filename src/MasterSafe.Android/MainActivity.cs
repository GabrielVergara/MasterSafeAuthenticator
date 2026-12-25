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
        base.OnStart();
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        Current = this;
        // No screenshots, no screen recording and a blank preview in the recent apps list.
        Window?.SetFlags(WindowManagerFlags.Secure, WindowManagerFlags.Secure);
        base.OnCreate(savedInstanceState);
    }

    protected override void OnDestroy()
    {
        if (Current == this)
        {
            Current = null;
        }

        base.OnDestroy();
    }

    protected override void OnStop()
    {
        IsStarted = false;

        // Leaving the app locks the vault and empties the clipboard.
        Mobile.App.Main?.OnBackground();
        base.OnStop();
    }
}
