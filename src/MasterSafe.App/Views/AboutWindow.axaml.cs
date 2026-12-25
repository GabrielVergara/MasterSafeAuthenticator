// File:    AboutWindow.axaml.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using MasterSafe.App.Services;
using MasterSafe.App.ViewModels;

namespace MasterSafe.App.Views;

public partial class AboutWindow : Window
{
    private const double BaseWidth = 560;

    public AboutWindow()
        : this(1.0, null)
    {
    }

    /// <summary>
    /// Opens at the text size of the main window. The height follows the content, so nothing is cut off, and stops at the
    /// screen: only then does the content scroll.
    /// </summary>
    public AboutWindow(double scale, Screen? screen)
    {
        InitializeComponent();
        DataContext = new AboutViewModel();

        scale = Math.Clamp(scale, 0.5, 4.0);
        this.FindControl<LayoutTransformControl>("ZoomHost")!.LayoutTransform = new ScaleTransform(scale, scale);

        var maxWidth = double.PositiveInfinity;
        if (screen is not null)
        {
            maxWidth = screen.WorkingArea.Width / screen.Scaling * 0.95;
            MaxHeight = screen.WorkingArea.Height / screen.Scaling * 0.9;
        }

        Width = Math.Min(maxWidth, BaseWidth * scale);
        MinWidth = Math.Min(Width, MinWidth * scale);
        SpinCrest();
    }

    // The crest turns like a coin, as on the author's site: a 3D turn with perspective, the back the right way round and a
    // little darker, a dark edge that gives it thickness, and a shadow that narrows as it turns. Still with reduced motion.
    private void SpinCrest()
    {
        var face = this.FindControl<Image>("Crest");
        var edge = this.FindControl<Image>("CrestEdge");
        var shadow = this.FindControl<Ellipse>("CrestShadow");
        if (face is null || edge is null || shadow?.RenderTransform is not ScaleTransform shadowScale)
        {
            return;
        }

        edge.IsVisible = shadow.IsVisible = !MotionPreference.IsReduced();
        if (!edge.IsVisible)
        {
            return;
        }

        var turn = new Rotate3DTransform(0, 0, 0, 0, 0, 0, CrestDepth);
        var thin = new ScaleTransform();
        face.RenderTransform = turn;
        edge.RenderTransform = thin;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) =>
        {
            var angle = clock.Elapsed.TotalSeconds * 360 / CrestTurnSeconds % 360;
            var cos = Math.Cos(angle * Math.PI / 180);
            var back = cos < 0;

            // Seen from behind the turn mirrors the picture; flipping it back shows the back the right way round.
            turn.AngleY = back ? angle - 180 : angle;
            face.Opacity = back ? 0.85 : 1;

            // The edge never gets thinner than the coin is thick, so edge-on it is a dark sliver, not nothing.
            thin.ScaleX = Math.Max(Math.Abs(cos), 0.12);
            shadowScale.ScaleX = 0.25 + 0.75 * Math.Abs(cos);
            shadow.Opacity = 0.6 + 0.4 * Math.Abs(cos);
        };
        Opened += (_, _) => timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    private const double CrestDepth = 190;

    private const double CrestTurnSeconds = 7;

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
