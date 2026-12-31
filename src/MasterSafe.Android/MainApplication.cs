// File:    MainApplication.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Android.App;
using Android.Content;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using MasterSafe.Mobile.Services;
using MasterSafe.Mobile.ViewModels;

namespace MasterSafe.Android;

[Application]
public sealed class MainApplication : AvaloniaAndroidApplication<Mobile.App>
{
    private MainApplication(nint javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }

    // Also runs when only autofill starts the app, so its screens are in the chosen language too.
    public override void OnCreate()
    {
        base.OnCreate();
        var folder = NoBackupFilesDir?.AbsolutePath ?? FilesDir!.AbsolutePath;
        Loc.Use(MobileSettings.Read(Path.Combine(folder, MobileSettings.FileName)).Language, Java.Util.Locale.Default.Language);
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        var platform = new AndroidPlatform(this);
        Mobile.App.Platform = platform;
        Mobile.Services.CrashLog.FilePath = Path.Combine(platform.DataFolder, "last-error.txt");
        global::Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (_, e) => Mobile.Services.CrashLog.Write(e.Exception);
        return base.CustomizeAppBuilder(builder).WithInterFont();
    }
}

internal sealed class AndroidPlatform(Context context) : IMobilePlatform
{
    // The folder Android never backs up.
    public string DataFolder { get; } = context.NoBackupFilesDir?.AbsolutePath ?? context.FilesDir!.AbsolutePath;

    public void CopySecret(string text)
    {
        if (context.GetSystemService(Context.ClipboardService) is not ClipboardManager clipboard)
        {
            return;
        }

        var clip = ClipData.NewPlainText("MasterSafe", text);
        var extras = new global::Android.OS.PersistableBundle();
        extras.PutBoolean("android.content.extra.IS_SENSITIVE", true); // Android 13: not shown in the clipboard preview.
        clip!.Description!.Extras = extras;
        clipboard.PrimaryClip = clip;
    }

    public IQuickUnlock? QuickUnlock { get; } = OperatingSystem.IsAndroidVersionAtLeast(30) ? new AndroidQuickUnlock() : null;

    public bool CanScanQr { get; } = context.PackageManager?.HasSystemFeature(global::Android.Content.PM.PackageManager.FeatureCameraAny) == true;

    public bool IsOnScreen => MainActivity.Current?.IsStarted == true;

    public async Task<string?> ScanQrAsync()
    {
        var activity = MainActivity.Current ?? throw new InvalidOperationException("MasterSafe is not on screen.");
        if (!await activity.AllowCameraAsync())
        {
            throw new UnauthorizedAccessException("The camera was not allowed.");
        }

        return await ScanActivity.ScanAsync(activity);
    }

    public void Exit() => MainActivity.Current?.FinishAndRemoveTask();

    // The name the owner gave the phone in its settings, or else its model.
    public string DeviceName => global::Android.Provider.Settings.Global.GetString(global::Android.App.Application.Context.ContentResolver, "device_name") is { Length: > 0 } name
        ? name
        : global::Android.OS.Build.Model ?? "Phone";

    // Only the fixed links of About come here.
    public void OpenUrl(string url)
    {
        var intent = new Intent(Intent.ActionView, global::Android.Net.Uri.Parse(url));
        intent.AddFlags(ActivityFlags.NewTask);
        context.StartActivity(intent);
    }

    public string Language => Java.Util.Locale.Default.Language ?? "en";

    public bool CanAutofill => Autofill?.IsAutofillSupported == true;

    public bool IsAutofillOn => Autofill?.HasEnabledAutofillServices == true;

    public void OpenAutofillSettings()
    {
        var intent = new Intent(global::Android.Provider.Settings.ActionRequestSetAutofillService, global::Android.Net.Uri.Parse("package:" + context.PackageName));
        intent.AddFlags(ActivityFlags.NewTask);
        context.StartActivity(intent);
    }

    private global::Android.Views.Autofill.AutofillManager? Autofill
        => (MainActivity.Current as Context ?? context).GetSystemService(Java.Lang.Class.FromType(typeof(global::Android.Views.Autofill.AutofillManager))) as global::Android.Views.Autofill.AutofillManager;

    public bool KeepsClipboardHistory { get; } = string.Equals(global::Android.OS.Build.Manufacturer, "samsung", StringComparison.OrdinalIgnoreCase);

    public void ClearClipboard()
    {
        if (context.GetSystemService(Context.ClipboardService) is not ClipboardManager clipboard)
        {
            return;
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            clipboard.ClearPrimaryClip();
        }
        else
        {
            clipboard.PrimaryClip = ClipData.NewPlainText(string.Empty, string.Empty);
        }
    }
}
