using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace IAConector.Desktop.Controls;

public sealed class ButtonAssist : AvaloniaObject {

    public static readonly AttachedProperty<Geometry?> IconProperty =
        AvaloniaProperty.RegisterAttached<ButtonAssist, ContentControl, Geometry?>("Icon");

    public static readonly AttachedProperty<bool> IconAfterProperty =
        AvaloniaProperty.RegisterAttached<ButtonAssist, ContentControl, bool>("IconAfter");

    static ButtonAssist() {
        IconProperty.Changed.AddClassHandler<ContentControl>((control, _) => Apply(control));
        IconAfterProperty.Changed.AddClassHandler<ContentControl>((control, _) => Apply(control));
    }

    public static Geometry? GetIcon(ContentControl control) {
        return control.GetValue(IconProperty);
    }

    public static void SetIcon(ContentControl control, Geometry? value) {
        control.SetValue(IconProperty, value);
    }

    public static bool GetIconAfter(ContentControl control) {
        return control.GetValue(IconAfterProperty);
    }

    public static void SetIconAfter(ContentControl control, bool value) {
        control.SetValue(IconAfterProperty, value);
    }

    private static void Apply(ContentControl control) {
        var icon = GetIcon(control);
        if(icon == null) {
            control.ClearValue(ContentControl.ContentTemplateProperty);
            return;
        }

        var after = GetIconAfter(control);
        control.ContentTemplate = new FuncDataTemplate<object?>((content, _) => {
            var glyph = new PathIcon { Data = icon, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
            var label = new TextBlock { Text = content?.ToString(), VerticalAlignment = VerticalAlignment.Center };
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            if(after) {
                panel.Children.Add(label);
                panel.Children.Add(glyph);
            } else {
                panel.Children.Add(glyph);
                panel.Children.Add(label);
            }

            return panel;
        });
    }
}
