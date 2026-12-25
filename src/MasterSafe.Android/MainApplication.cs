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

namespace MasterSafe.Android;

[Application]
public sealed class MainApplication : AvaloniaAndroidApplication<Mobile.App>
{
    private MainApplication(nint javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        Mobile.App.Platform = new AndroidPlatform(this);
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
