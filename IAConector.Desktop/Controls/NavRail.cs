using System.Collections;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using CommunityToolkit.Mvvm.ComponentModel;

namespace IAConector.Desktop.Controls;

public partial class NavRailItem : ObservableObject {

    public NavRailItem(string label, string iconKey) {
        Label = label;
        IconKey = iconKey;
    }

    public string Label { get; }

    public string IconKey { get; }

    public string SelectedIconKey => IconResources.Find(IconKey + "Filled") != null ? IconKey + "Filled" : IconKey;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBadge), nameof(BadgeText))]
    public partial int Badge { get; set; }

    public bool HasBadge => Badge > 0;

    public string BadgeText => Badge > 99 ? "99+" : Badge.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

public sealed class NavRail : TemplatedControl {

    public static readonly StyledProperty<IEnumerable?> ItemsSourceProperty = AvaloniaProperty.Register<NavRail, IEnumerable?>(nameof(ItemsSource));

    public static readonly StyledProperty<object?> SelectedItemProperty =
        AvaloniaProperty.Register<NavRail, object?>(nameof(SelectedItem), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> IsCompactProperty = AvaloniaProperty.Register<NavRail, bool>(nameof(IsCompact));

    public static readonly StyledProperty<object?> HeaderProperty = AvaloniaProperty.Register<NavRail, object?>(nameof(Header));

    public static readonly StyledProperty<object?> FooterProperty = AvaloniaProperty.Register<NavRail, object?>(nameof(Footer));

    static NavRail() {
        IsCompactProperty.Changed.AddClassHandler<NavRail>((rail, _) => rail.PseudoClasses.Set(":compact", rail.IsCompact));
    }

    public IEnumerable? ItemsSource {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public object? SelectedItem {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    public bool IsCompact {
        get => GetValue(IsCompactProperty);
        set => SetValue(IsCompactProperty, value);
    }

    public object? Header {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public object? Footer {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }
}
