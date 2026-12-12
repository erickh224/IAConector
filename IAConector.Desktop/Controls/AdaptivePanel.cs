using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace IAConector.Desktop.Controls;

public sealed class AdaptivePanel : Panel {

    public static readonly StyledProperty<double> SideBySideMinWidthProperty =
        AvaloniaProperty.Register<AdaptivePanel, double>(nameof(SideBySideMinWidth), 520);

    public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<AdaptivePanel, double>(nameof(Spacing), 24);

    public static readonly StyledProperty<double> StackedSpacingProperty = AvaloniaProperty.Register<AdaptivePanel, double>(nameof(StackedSpacing), 20);

    static AdaptivePanel() {
        AffectsMeasure<AdaptivePanel>(SideBySideMinWidthProperty, SpacingProperty, StackedSpacingProperty);
    }

    public double SideBySideMinWidth {
        get => GetValue(SideBySideMinWidthProperty);
        set => SetValue(SideBySideMinWidthProperty, value);
    }

    public double Spacing {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    public double StackedSpacing {
        get => GetValue(StackedSpacingProperty);
        set => SetValue(StackedSpacingProperty, value);
    }

    public bool IsSideBySide { get; private set; }

    protected override Size MeasureOverride(Size availableSize) {
        var visible = Children.Where(child => child.IsVisible).ToList();
        IsSideBySide = visible.Count == 2 && availableSize.Width >= SideBySideMinWidth;
        if(IsSideBySide) {
            var lead = visible[0];
            lead.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            var rest = Math.Max(0, availableSize.Width - lead.DesiredSize.Width - Spacing);
            visible[1].Measure(new Size(rest, availableSize.Height));
            return new Size(availableSize.Width, Math.Max(lead.DesiredSize.Height, visible[1].DesiredSize.Height));
        }

        double width = 0;
        double height = 0;
        foreach(var child in visible) {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            width = Math.Max(width, child.DesiredSize.Width);
            height += child.DesiredSize.Height;
        }

        height += Math.Max(0, visible.Count - 1) * StackedSpacing;
        return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize) {
        var visible = Children.Where(child => child.IsVisible).ToList();
        if(IsSideBySide) {
            var lead = visible[0];
            lead.Arrange(new Rect(0, 0, lead.DesiredSize.Width, finalSize.Height));
            var left = lead.DesiredSize.Width + Spacing;
            visible[1].Arrange(new Rect(left, 0, Math.Max(0, finalSize.Width - left), finalSize.Height));
            return finalSize;
        }

        double top = 0;
        foreach(var child in visible) {
            var width = child.HorizontalAlignment == HorizontalAlignment.Stretch ? finalSize.Width : Math.Min(child.DesiredSize.Width, finalSize.Width);
            var x = child.HorizontalAlignment switch {
                HorizontalAlignment.Center => (finalSize.Width - width) / 2,
                HorizontalAlignment.Right => finalSize.Width - width,
                _ => 0
            };
            child.Arrange(new Rect(x, top, width, child.DesiredSize.Height));
            top += child.DesiredSize.Height + StackedSpacing;
        }

        return finalSize;
    }
}
