// File:    ScanActivity.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Android.App;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

using MasterSafe.Mobile.Services;

namespace MasterSafe.Android;

/// <summary>
/// Reads one QR code with the camera, on the phone itself: no Google services and nothing sent anywhere. The camera
/// preview frames are read with ZXing.Net a few times a second; the first QR code found ends the screen. Leaving the
/// screen cancels it. The frames are never stored, and the screen blocks screenshots like the rest of MasterSafe.
/// </summary>
// The old camera API is used on purpose: it gives the preview frames directly and works on every phone since Android 8.
#pragma warning disable CS0618, CA1422
[Activity(Theme = "@style/MasterSafeTheme.NoActionBar", ScreenOrientation = ScreenOrientation.Portrait, Exported = false)]
internal sealed class ScanActivity : Activity, TextureView.ISurfaceTextureListener, global::Android.Hardware.Camera.IPreviewCallback
{
    private const long FrameGapMs = 200;

    private static TaskCompletionSource<string?>? _pending;

    private readonly QRCodeReader _reader = new();
    private readonly Dictionary<DecodeHintType, object> _hints = new() { [DecodeHintType.TRY_HARDER] = true };
    private global::Android.Hardware.Camera? _camera;
    private int _width;
    private int _height;
    private long _lastFrame;
    private int _decoding;
    private string? _result;

    /// <summary>Shows the scanner and waits for a code; null when cancelled.</summary>
    public static Task<string?> ScanAsync(Activity from)
    {
        _pending?.TrySetResult(null);
        var pending = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending = pending;
        from.StartActivity(typeof(ScanActivity));
        return pending.Task;
    }

    /// <summary>Drops taps that came through another app's window covering this screen.</summary>
    public override bool DispatchTouchEvent(MotionEvent? ev) => ScreenGuard.Blocks(this, ev) || base.DispatchTouchEvent(ev);

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        ScreenGuard.Protect(this);
        base.OnCreate(savedInstanceState);

        var root = new FrameLayout(this);
        var preview = new TextureView(this) { SurfaceTextureListener = this };
        root.AddView(preview, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        var hint = new TextView(this) { Text = Loc.T("Point the camera at the QR code"), TextSize = 18 };
        hint.SetTextColor(Color.White);
        hint.SetBackgroundColor(Color.Argb(150, 0, 0, 0));
        hint.SetPadding(40, 140, 40, 40);
        hint.Gravity = GravityFlags.Center;
        root.AddView(hint, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top));

        var cancel = new Button(this) { Text = Loc.T("Cancel") };
        cancel.Click += (_, _) => Finish();
        root.AddView(cancel, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent,
            GravityFlags.Bottom | GravityFlags.CenterHorizontal) { BottomMargin = 120 });

        SetContentView(root);
    }

    public void OnSurfaceTextureAvailable(SurfaceTexture surface, int width, int height)
    {
        try
        {
            var camera = global::Android.Hardware.Camera.Open() ?? throw new InvalidOperationException("This phone has no back camera.");
            _camera = camera;
            var parameters = camera.GetParameters()!;
            var size = parameters.SupportedPreviewSizes!
                .OrderBy(s => Math.Abs((s.Width * s.Height) - (1280 * 720)))
                .First();
            parameters.SetPreviewSize(size.Width, size.Height);
            if (parameters.SupportedFocusModes?.Contains(global::Android.Hardware.Camera.Parameters.FocusModeContinuousPicture) == true)
            {
                parameters.FocusMode = global::Android.Hardware.Camera.Parameters.FocusModeContinuousPicture;
            }

            camera.SetParameters(parameters);
            _width = size.Width;
            _height = size.Height;
            camera.SetDisplayOrientation(90);
            camera.SetPreviewTexture(surface);
            camera.SetPreviewCallback(this);
            camera.StartPreview();
        }
        catch (Exception ex) when (ex is Java.Lang.RuntimeException or InvalidOperationException)
        {
            Toast.MakeText(this, Loc.T("The camera could not be opened."), ToastLength.Long)?.Show();
            Finish();
        }
    }

    public void OnPreviewFrame(byte[]? data, global::Android.Hardware.Camera? camera)
    {
        var now = System.Environment.TickCount64;
        if (data is null || _result is not null || now - _lastFrame < FrameGapMs || Interlocked.Exchange(ref _decoding, 1) == 1)
        {
            return;
        }

        _lastFrame = now;
        var (width, height) = (_width, _height);
        _ = Task.Run(() =>
        {
            try
            {
                var source = new PlanarYUVLuminanceSource(data, width, height, 0, 0, width, height, false);
                var text = _reader.decode(new BinaryBitmap(new HybridBinarizer(source)), _hints)?.Text;
                if (!string.IsNullOrEmpty(text))
                {
                    RunOnUiThread(() =>
                    {
                        _result ??= text;
                        Finish();
                    });
                }
            }
            catch (Exception ex) when (ex is ReaderException or ArgumentException or IndexOutOfRangeException)
            {
                // No code in this frame.
            }
            finally
            {
                Volatile.Write(ref _decoding, 0);
            }
        });
    }

    // Leaving the scanner (home button, another app) cancels it.
    protected override void OnStop()
    {
        base.OnStop();
        StopCamera();
        if (!IsFinishing)
        {
            Finish();
        }
    }

    // Answered only once the screen is gone, so MasterSafe is back on screen when the answer arrives.
    protected override void OnDestroy()
    {
        StopCamera();
        _pending?.TrySetResult(_result);
        _pending = null;
        base.OnDestroy();
    }

    private void StopCamera()
    {
        if (_camera is { } camera)
        {
            _camera = null;
            camera.SetPreviewCallback(null);
            camera.StopPreview();
            camera.Release();
        }
    }

    public bool OnSurfaceTextureDestroyed(SurfaceTexture surface)
    {
        StopCamera();
        return true;
    }

    public void OnSurfaceTextureSizeChanged(SurfaceTexture surface, int width, int height)
    {
    }

    public void OnSurfaceTextureUpdated(SurfaceTexture surface)
    {
    }
}
#pragma warning restore CS0618, CA1422
