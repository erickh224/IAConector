using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;

namespace IAConector.Desktop.Controls;

public sealed class KeyValueRow : TemplatedControl {

    public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<KeyValueRow, string?>(nameof(Label));

    public static readonly StyledProperty<string?> ValueProperty = AvaloniaProperty.Register<KeyValueRow, string?>(nameof(Value));

    public static readonly StyledProperty<bool> IsMonoProperty = AvaloniaProperty.Register<KeyValueRow, bool>(nameof(IsMono));

    public static readonly StyledProperty<bool> CanCopyProperty = AvaloniaProperty.Register<KeyValueRow, bool>(nameof(CanCopy));

    public static readonly StyledProperty<ICommand?> OpenCommandProperty = AvaloniaProperty.Register<KeyValueRow, ICommand?>(nameof(OpenCommand));

    public static readonly StyledProperty<string> OpenTextProperty = AvaloniaProperty.Register<KeyValueRow, string>(nameof(OpenText), "Abrir carpeta");

    public static readonly StyledProperty<double> LabelWidthProperty = AvaloniaProperty.Register<KeyValueRow, double>(nameof(LabelWidth), 160);

    public static readonly RoutedEvent<RoutedEventArgs> CopiedEvent =
        RoutedEvent.Register<KeyValueRow, RoutedEventArgs>(nameof(Copied), RoutingStrategies.Bubble);

    public event EventHandler<RoutedEventArgs> Copied {
        add => AddHandler(CopiedEvent, value);
        remove => RemoveHandler(CopiedEvent, value);
    }

    public string? Label {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string? Value {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public bool IsMono {
        get => GetValue(IsMonoProperty);
        set => SetValue(IsMonoProperty, value);
    }

    public bool CanCopy {
        get => GetValue(CanCopyProperty);
        set => SetValue(CanCopyProperty, value);
    }

    public ICommand? OpenCommand {
        get => GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    public string OpenText {
        get => GetValue(OpenTextProperty);
        set => SetValue(OpenTextProperty, value);
    }

    public double LabelWidth {
        get => GetValue(LabelWidthProperty);
        set => SetValue(LabelWidthProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e) {
        base.OnApplyTemplate(e);
        if(e.NameScope.Find<Button>("PART_Copy") is { } copy) {
            copy.Click += async (_, _) => {
                if(await ClipboardText.CopyAsync(this, Value)) {
                    RaiseEvent(new RoutedEventArgs(CopiedEvent));
                }
            };
        }
    }
}
