using System.Collections;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using CommunityToolkit.Mvvm.ComponentModel;

namespace IAConector.Desktop.Controls;

public partial class SegmentedFilterItem : ObservableObject {

    public SegmentedFilterItem(string label, object? value = null, int? count = null) {
        Label = label;
        Value = value;
        Count = count;
    }

    public string Label { get; }

    public object? Value { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCount), nameof(CountText), nameof(AutomationName))]
    public partial int? Count { get; set; }

    public bool HasCount => Count != null;

    public string CountText => Count?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;

    public string AutomationName => Count is { } count ? $"{Label}, {count}" : Label;
}

public sealed class SegmentedFilter : TemplatedControl {

    public static readonly StyledProperty<IEnumerable?> ItemsSourceProperty = AvaloniaProperty.Register<SegmentedFilter, IEnumerable?>(nameof(ItemsSource));

    public static readonly StyledProperty<object?> SelectedItemProperty =
        AvaloniaProperty.Register<SegmentedFilter, object?>(nameof(SelectedItem), defaultBindingMode: BindingMode.TwoWay);

    public IEnumerable? ItemsSource {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public object? SelectedItem {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }
}
