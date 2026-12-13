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
    [NotifyPropertyChangedFor(nameof(HasBadge), nameof(BadgeText), nameof(AutomationName))]
    public partial int Badge { get; set; }

    public string AutomationName => HasBadge ? $"{Label}, {BadgeText}" : Label;

    public bool HasBadge => Badge > 0;

    public string BadgeText => Badge > 99 ? "99+" : Badge.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

public sealed class NavRail : TemplatedControl {

    public static readonly StyledProperty<IEnumerable?> ItemsSourceProperty = AvaloniaProperty.Register<NavRail, IEnumerable?>(nameof(ItemsSource));

    public static readonly StyledProperty<object?> SelectedItemProperty =
        AvaloniaProperty.Register<NavRail, object?>(nameof(SelectedItem), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> IsCompactProperty = AvaloniaProperty.Register<NavRail, bool>(nameof(IsCompact));

    public static readonly StyledProperty<bool> ShowsCompactLabelsProperty = AvaloniaProperty.Register<NavRail, bool>(nameof(ShowsCompactLabels));

    public static readonly DirectProperty<NavRail, bool> ShowsLabelsBelowProperty =
        AvaloniaProperty.RegisterDirect<NavRail, bool>(nameof(ShowsLabelsBelow), rail => rail.ShowsLabelsBelow);

    public static readonly DirectProperty<NavRail, Thickness> ItemPaddingProperty =
        AvaloniaProperty.RegisterDirect<NavRail, Thickness>(nameof(ItemPadding), rail => rail.ItemPadding);

    private static readonly Thickness _itemPadding = new(12, 0);
    private static readonly Thickness _labeledItemPadding = new(2, 8);

    private bool _showsLabelsBelow;
    private Thickness _currentItemPadding = _itemPadding;

    public static readonly StyledProperty<object?> HeaderProperty = AvaloniaProperty.Register<NavRail, object?>(nameof(Header));

    public static readonly StyledProperty<object?> FooterProperty = AvaloniaProperty.Register<NavRail, object?>(nameof(Footer));

    static NavRail() {
        IsCompactProperty.Changed.AddClassHandler<NavRail>((rail, _) => rail.UpdateMode());
        ShowsCompactLabelsProperty.Changed.AddClassHandler<NavRail>((rail, _) => rail.UpdateMode());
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

    public bool ShowsCompactLabels {
        get => GetValue(ShowsCompactLabelsProperty);
        set => SetValue(ShowsCompactLabelsProperty, value);
    }

    public bool ShowsLabelsBelow {
        get => _showsLabelsBelow;
        private set => SetAndRaise(ShowsLabelsBelowProperty, ref _showsLabelsBelow, value);
    }

    public Thickness ItemPadding {
        get => _currentItemPadding;
        private set => SetAndRaise(ItemPaddingProperty, ref _currentItemPadding, value);
    }

    public object? Header {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public object? Footer {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    private void UpdateMode() {
        PseudoClasses.Set(":compact", IsCompact);
        PseudoClasses.Set(":labeled", IsCompact && ShowsCompactLabels);
        ShowsLabelsBelow = IsCompact && ShowsCompactLabels;
        ItemPadding = ShowsLabelsBelow ? _labeledItemPadding : _itemPadding;
    }
}
