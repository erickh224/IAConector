using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace IAConector.Desktop.Controls;

public sealed class InlineMessage : TemplatedControl {

    public static readonly StyledProperty<MessageSeverity> SeverityProperty = AvaloniaProperty.Register<InlineMessage, MessageSeverity>(nameof(Severity));

    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<InlineMessage, string?>(nameof(Title));

    public static readonly StyledProperty<string?> MessageProperty = AvaloniaProperty.Register<InlineMessage, string?>(nameof(Message));

    public static readonly StyledProperty<string?> ActionTextProperty = AvaloniaProperty.Register<InlineMessage, string?>(nameof(ActionText));

    public static readonly StyledProperty<ICommand?> ActionCommandProperty = AvaloniaProperty.Register<InlineMessage, ICommand?>(nameof(ActionCommand));

    public static readonly StyledProperty<object?> ActionCommandParameterProperty = AvaloniaProperty.Register<InlineMessage, object?>(nameof(ActionCommandParameter));

    public static readonly StyledProperty<object?> ActionsProperty = AvaloniaProperty.Register<InlineMessage, object?>(nameof(Actions));

    public static readonly StyledProperty<bool> IsClosableProperty = AvaloniaProperty.Register<InlineMessage, bool>(nameof(IsClosable));

    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<InlineMessage, bool>(nameof(IsOpen), true, defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly DirectProperty<InlineMessage, Geometry?> IconProperty =
        AvaloniaProperty.RegisterDirect<InlineMessage, Geometry?>(nameof(Icon), message => message.Icon);

    private Geometry? _icon;

    static InlineMessage() {
        SeverityProperty.Changed.AddClassHandler<InlineMessage>((message, _) => message.Refresh());
        TitleProperty.Changed.AddClassHandler<InlineMessage>((message, _) => message.Refresh());
        MessageProperty.Changed.AddClassHandler<InlineMessage>((message, _) => message.Refresh());
    }

    public InlineMessage() {
        Refresh();
    }

    public event EventHandler<RoutedEventArgs>? Closed;

    public MessageSeverity Severity {
        get => GetValue(SeverityProperty);
        set => SetValue(SeverityProperty, value);
    }

    public string? Title {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Message {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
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

    public object? Actions {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }

    public bool IsClosable {
        get => GetValue(IsClosableProperty);
        set => SetValue(IsClosableProperty, value);
    }

    public bool IsOpen {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    public Geometry? Icon {
        get => _icon;
        private set => SetAndRaise(IconProperty, ref _icon, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e) {
        base.OnApplyTemplate(e);
        if(e.NameScope.Find<Button>("PART_Close") is { } close) {
            close.Click += (_, args) => {
                SetCurrentValue(IsOpenProperty, false);
                Closed?.Invoke(this, args);
            };
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() {
        return new InlineMessageAutomationPeer(this);
    }

    private void Refresh() {
        PseudoClasses.Set(":info", Severity == MessageSeverity.Info);
        PseudoClasses.Set(":success", Severity == MessageSeverity.Success);
        PseudoClasses.Set(":warning", Severity == MessageSeverity.Warning);
        PseudoClasses.Set(":error", Severity == MessageSeverity.Error);
        Icon = IconResources.Find(Severity switch {
            MessageSeverity.Success => "Icon.CheckmarkCircleFilled",
            MessageSeverity.Warning => "Icon.WarningFilled",
            MessageSeverity.Error => "Icon.ErrorCircleFilled",
            _ => "Icon.InfoFilled"
        });
        AutomationProperties.SetLiveSetting(this, Severity == MessageSeverity.Error ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        AutomationProperties.SetName(this, string.Join(". ", new[] { Title, Message }.Where(part => !string.IsNullOrWhiteSpace(part))));
    }

    private sealed class InlineMessageAutomationPeer(InlineMessage owner) : ControlAutomationPeer(owner) {
        protected override AutomationControlType GetAutomationControlTypeCore() {
            return AutomationControlType.Text;
        }
    }
}
