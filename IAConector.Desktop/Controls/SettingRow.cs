using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace IAConector.Desktop.Controls;

public sealed class SettingRow : ContentControl {

    public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<SettingRow, string?>(nameof(Label));

    public static readonly StyledProperty<string?> ValueProperty = AvaloniaProperty.Register<SettingRow, string?>(nameof(Value));

    public static readonly StyledProperty<string?> HintProperty = AvaloniaProperty.Register<SettingRow, string?>(nameof(Hint));

    public static readonly StyledProperty<bool> IsMonoProperty = AvaloniaProperty.Register<SettingRow, bool>(nameof(IsMono));

    public static readonly StyledProperty<string?> ActionTextProperty = AvaloniaProperty.Register<SettingRow, string?>(nameof(ActionText));

    public static readonly StyledProperty<ICommand?> ActionCommandProperty = AvaloniaProperty.Register<SettingRow, ICommand?>(nameof(ActionCommand));

    public static readonly StyledProperty<object?> ActionCommandParameterProperty = AvaloniaProperty.Register<SettingRow, object?>(nameof(ActionCommandParameter));

    public static readonly DirectProperty<SettingRow, string?> ActionNameProperty =
        AvaloniaProperty.RegisterDirect<SettingRow, string?>(nameof(ActionName), row => row.ActionName);

    private string? _actionName;

    static SettingRow() {
        LabelProperty.Changed.AddClassHandler<SettingRow>((row, _) => row.UpdateActionName());
        ActionTextProperty.Changed.AddClassHandler<SettingRow>((row, _) => row.UpdateActionName());
    }

    public string? Label {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string? Value {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string? Hint {
        get => GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    public bool IsMono {
        get => GetValue(IsMonoProperty);
        set => SetValue(IsMonoProperty, value);
    }

    public string? ActionText {
        get => GetValue(ActionTextProperty);
        set => SetValue(ActionTextProperty, value);
    }

    public ICommand? ActionCommand {
        get => GetValue(ActionCommandProperty);
        set => SetValue(ActionCommandProperty, value);
    }

    public object? ActionCommandParameter {
        get => GetValue(ActionCommandParameterProperty);
        set => SetValue(ActionCommandParameterProperty, value);
    }

    public string? ActionName {
        get => _actionName;
        private set => SetAndRaise(ActionNameProperty, ref _actionName, value);
    }

    public static string? NameFor(string? actionText, string? label) {
        var action = actionText?.TrimEnd('…', '.', ' ');
        return string.IsNullOrEmpty(action) ? null : string.IsNullOrEmpty(label) ? action : $"{action}: {label}";
    }

    private void UpdateActionName() {
        ActionName = NameFor(ActionText, Label);
    }
}
