// File:    SpinningCrest.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;

#if MASTERSAFE_MOBILE
namespace MasterSafe.Mobile.Views; // linked into the phone app
#else
namespace MasterSafe.App.Views;
#endif

/// <summary>
/// The Vergara family crest turning like the one on the author's site (site.css, .crest), the same control as in the
/// author's Biblia app: rotateY from 0 to 360° in 7 s with 900 px perspective, the front face at z = +2.4, the back at
/// z = -2.4 (turned 180° and darker), 11 black edge layers from z = -2 to 2, and a blurred shadow that narrows to 25 %
/// edge-on. Each layer is drawn with its perspective projection around the centre, far to near. With
/// <see cref="ReduceMotion"/> it stays still, facing front, as on the site.
/// </summary>
public sealed class SpinningCrest : Control
{
    private const double PeriodSeconds = 7.0;
    private const double AspectRatio = 658.0 / 618.0; // aspect-ratio of .crest on the site
    private const double Perspective = 900.0;         // perspective: 900px
    private const double FaceDepth = 2.4;             // translateZ of the faces
    private const int EdgeLayers = 11;                // translateZ from -2 to 2 in steps of 0.4
    private const double ShadowSpace = 0.18;          // room under the crest for the shadow (bottom: -10 % plus blur)

    private static readonly Lazy<Bitmap> Front = new(() => Load("vergara-crest.png"));
    private static readonly Lazy<Bitmap> Back = new(() => Load("vergara-crest-back.png"));
    private static readonly Lazy<Bitmap> Edge = new(() => Load("vergara-crest-edge.png"));

    public static readonly StyledProperty<bool> ReduceMotionProperty =
        AvaloniaProperty.Register<SpinningCrest, bool>(nameof(ReduceMotion));

    private TopLevel? _topLevel;
    private TimeSpan? _start;
    private double _angle;
    private bool _running;

    static SpinningCrest()
    {
        AffectsRender<SpinningCrest>(ReduceMotionProperty);
    }

    public bool ReduceMotion
    {
        get => GetValue(ReduceMotionProperty);
        set => SetValue(ReduceMotionProperty, value);
    }

    /// <summary>A fixed angle in degrees, for tests; null animates.</summary>
    public double? FixedAngleDegrees { get; set; }

    /// <summary>The current angle in radians.</summary>
    public double Angle => FixedAngleDegrees is { } d ? d * Math.PI / 180 : ReduceMotion ? 0 : _angle;

    private static Bitmap Load(string name)
    {
        // The phone app links this file and the pictures, so the assembly is looked up.
        using var stream = AssetLoader.Open(new Uri($"avares://{typeof(SpinningCrest).Assembly.GetName().Name}/Assets/{name}"));
        return new Bitmap(stream);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double h = double.IsNaN(Height) ? 150 : Height / (1 + ShadowSpace);
        return new Size(h * AspectRatio, h * (1 + ShadowSpace));
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _start = null;
        _running = true;
        RequestFrame();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _running = false;
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ReduceMotionProperty)
        {
            _start = null;
            _angle = 0;
            RequestFrame();
        }
    }

    private void RequestFrame()
    {
        if (_running && !ReduceMotion && FixedAngleDegrees is null)
        {
            _topLevel?.RequestAnimationFrame(OnFrame);
        }
    }

    private void OnFrame(TimeSpan now)
    {
        if (!_running || ReduceMotion || FixedAngleDegrees is not null)
        {
            return;
        }

        _start ??= now;
        double t = (now - _start.Value).TotalSeconds % PeriodSeconds;
        _angle = t / PeriodSeconds * 2 * Math.PI;
        InvalidateVisual();
        RequestFrame();
    }

    /// <summary>
    /// Projection of one layer: point (x, y) of the layer, centred on the origin, mirrored by mx (-1 on the back face,
    /// which the site turns 180°) and at depth z; the layer turns θ about the Y axis and is seen with perspective d.
    /// X = (mx·x·cos θ + z·sin θ) / w, Y = y / w, w = 1 + mx·x·sin θ / d - z·cos θ / d (Avalonia's row vectors).
    /// </summary>
    internal static Matrix LayerMatrix(double angle, double z, double mirror, double cx, double cy)
    {
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        var projection = new Matrix(
            mirror * cos, 0, mirror * sin / Perspective,
            0, 1, 0,
            z * sin, 0, 1 - z * cos / Perspective);
        return projection * Matrix.CreateTranslation(cx, cy);
    }

    public override void Render(DrawingContext context)
    {
        double h = Bounds.Height / (1 + ShadowSpace);
        double w = h * AspectRatio;
        double cx = Bounds.Width / 2;
        double cy = h / 2;
        double angle = Angle;
        double cos = Math.Cos(angle);

        DrawShadow(context, w, h, cx, angle);

        // Layers by depth: the edge (z = -2 to 2) and the face towards the viewer, far to near.
        var layers = new List<(double Depth, double Z, double Mirror, Bitmap Image)>(EdgeLayers + 1);
        for (int i = 0; i < EdgeLayers; i++)
        {
            double z = -2.0 + 0.4 * i;
            layers.Add((z * cos, z, 1, Edge.Value));
        }
        if (cos >= 0)
        {
            layers.Add((FaceDepth * cos, FaceDepth, 1, Front.Value));
        }
        else
        {
            layers.Add((-FaceDepth * cos, -FaceDepth, -1, Back.Value));
        }
        layers.Sort((a, b) => a.Depth.CompareTo(b.Depth));

        var rect = new Rect(-w / 2, -h / 2, w, h);
        foreach (var (_, z, mirror, image) in layers)
        {
            using (context.PushTransform(LayerMatrix(angle, z, mirror, cx, cy)))
            {
                context.DrawImage(image, new Rect(image.Size), rect);
            }
        }
    }

    // .crest-shadow: left/right 15 %, bottom -10 %, height 6 %, rgba(0,0,0,.25) (.6 in dark), blur(8px);
    // crest-pulse, linear: scaleX 1 to .25 and opacity 1 to .6 at 25 % and 75 % of the turn.
    private void DrawShadow(DrawingContext context, double w, double h, double cx, double angle)
    {
        double phase = angle / (Math.PI / 2) % 2; // 0..2 each half turn
        double k = phase <= 1 ? phase : 2 - phase; // 0 facing, 1 edge-on
        double scaleX = 1 - 0.75 * k;
        double opacity = 1 - 0.4 * k;
        bool dark = ActualThemeVariant == ThemeVariant.Dark;
        byte alpha = (byte)Math.Round(255 * (dark ? 0.6 : 0.25) * opacity);

        const double blur = 8;
        double rx = w * 0.35 * scaleX + blur;
        double ry = h * 0.03 + blur;
        double cy = h * 1.07;
        var brush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb(alpha, 0, 0, 0), 0),
                new GradientStop(Color.FromArgb((byte)(alpha * 0.55), 0, 0, 0), 0.55),
                new GradientStop(Color.FromArgb(0, 0, 0, 0), 1),
            },
        };
        context.DrawEllipse(brush, null, new Point(cx, cy), rx, ry);
    }
}
