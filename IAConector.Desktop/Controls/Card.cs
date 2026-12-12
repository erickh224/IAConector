using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace IAConector.Desktop.Controls;

public sealed class Card : ContentControl {

    public static readonly StyledProperty<string?> HeaderProperty = AvaloniaProperty.Register<Card, string?>(nameof(Header));

    public static readonly StyledProperty<string?> DescriptionProperty = AvaloniaProperty.Register<Card, string?>(nameof(Description));

    public static readonly StyledProperty<Geometry?> IconProperty = AvaloniaProperty.Register<Card, Geometry?>(nameof(Icon));

    public static readonly StyledProperty<object?> HeaderActionsProperty = AvaloniaProperty.Register<Card, object?>(nameof(HeaderActions));

    public string? Header {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public string? Description {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public Geometry? Icon {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public object? HeaderActions {
        get => GetValue(HeaderActionsProperty);
        set => SetValue(HeaderActionsProperty, value);
    }
}
