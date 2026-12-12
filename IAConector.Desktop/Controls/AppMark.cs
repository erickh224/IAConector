using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace IAConector.Desktop.Controls;

public sealed class AppMark : Control {

    public const double SimplifiedBelow = 24;

    private const double _canvas = 64;

    private static readonly Geometry _bubble = Geometry.Parse(
        "M 20,13 H 44 A 9,9 0 0 1 53,22 V 37 A 9,9 0 0 1 44,46 H 27 L 17.5,53.5 C 16.6,54.2 15.4,53.4 15.7,52.3 L 17.2,45.6 A 9,9 0 0 1 11,37 V 22 A 9,9 0 0 1 20,13 Z");

    private static readonly Geometry _prompt = Geometry.Parse("M 22.5,23.5 L 29.5,29.5 L 22.5,35.5");

    private static readonly Geometry _promptSmall = Geometry.Parse("M 4.75,4.5 L 8.25,8 L 4.75,11.5");

    private static readonly IBrush _brand = new SolidColorBrush(Color.Parse("#4B3FD6"));

    static AppMark() {
        AffectsRender<AppMark>(BoundsProperty);
    }

    public AppMark() {
        AutomationProperties.SetName(this, "IAConector");
    }

    public bool IsSimplified => Math.Min(Bounds.Width, Bounds.Height) < SimplifiedBelow;

    public override void Render(DrawingContext context) {
        var side = Math.Min(Bounds.Width, Bounds.Height);
        if(side <= 0) {
            return;
        }

        var offset = new Point((Bounds.Width - side) / 2, (Bounds.Height - side) / 2);
        if(IsSimplified) {
            RenderSmall(context, side, offset);
            return;
        }

        var scale = side / _canvas;
        using(context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offset.X, offset.Y))) {
            context.DrawRectangle(_brand, null, new Rect(0, 0, _canvas, _canvas), 14, 14);
            context.DrawGeometry(Brushes.White, null, _bubble);
            context.DrawGeometry(null, new Pen(_brand, 5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), _prompt);
            context.DrawEllipse(_brand, null, new Point(38.5, 33.5), 3.25, 3.25);
        }
    }

    private static void RenderSmall(DrawingContext context, double side, Point offset) {
        var scale = side / 16;
        using(context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offset.X, offset.Y))) {
            context.DrawRectangle(_brand, null, new Rect(0, 0, 16, 16), 3.5, 3.5);
            context.DrawGeometry(null, new Pen(Brushes.White, 1.9, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), _promptSmall);
            context.DrawEllipse(Brushes.White, null, new Point(11.25, 10.5), 1.35, 1.35);
        }
    }
}

public sealed class AppLogo : Avalonia.Controls.Primitives.TemplatedControl {

    public static readonly StyledProperty<double> MarkSizeProperty = AvaloniaProperty.Register<AppLogo, double>(nameof(MarkSize), 28);

    public static readonly StyledProperty<bool> ShowWordmarkProperty = AvaloniaProperty.Register<AppLogo, bool>(nameof(ShowWordmark), true);

    public double MarkSize {
        get => GetValue(MarkSizeProperty);
        set => SetValue(MarkSizeProperty, value);
    }

    public bool ShowWordmark {
        get => GetValue(ShowWordmarkProperty);
        set => SetValue(ShowWordmarkProperty, value);
    }
}
