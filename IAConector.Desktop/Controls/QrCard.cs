using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace IAConector.Desktop.Controls;

public sealed class QrCard : TemplatedControl {

    public static readonly StyledProperty<string?> LinkProperty = AvaloniaProperty.Register<QrCard, string?>(nameof(Link));

    public static readonly StyledProperty<QrCardState> StateProperty = AvaloniaProperty.Register<QrCard, QrCardState>(nameof(State), QrCardState.Active);

    public static readonly StyledProperty<DateTimeOffset?> ExpiresAtProperty = AvaloniaProperty.Register<QrCard, DateTimeOffset?>(nameof(ExpiresAt));

    public static readonly StyledProperty<double> QrSizeProperty = AvaloniaProperty.Register<QrCard, double>(nameof(QrSize), 240);

    public static readonly StyledProperty<string?> DoneTextProperty = AvaloniaProperty.Register<QrCard, string?>(nameof(DoneText));

    public static readonly StyledProperty<string> OpenTextProperty = AvaloniaProperty.Register<QrCard, string>(nameof(OpenText), "Abrir en Telegram");

    public static readonly StyledProperty<string> CopyTextProperty = AvaloniaProperty.Register<QrCard, string>(nameof(CopyText), "Copiar enlace");

    public static readonly StyledProperty<string> ExpiredTextProperty = AvaloniaProperty.Register<QrCard, string>(nameof(ExpiredText), "Este código venció");

    public static readonly StyledProperty<string> RegenerateTextProperty = AvaloniaProperty.Register<QrCard, string>(nameof(RegenerateText), "Generar otro");

    public static readonly StyledProperty<ICommand?> CopyCommandProperty = AvaloniaProperty.Register<QrCard, ICommand?>(nameof(CopyCommand));

    public static readonly StyledProperty<ICommand?> OpenCommandProperty = AvaloniaProperty.Register<QrCard, ICommand?>(nameof(OpenCommand));

    public static readonly StyledProperty<ICommand?> RegenerateCommandProperty = AvaloniaProperty.Register<QrCard, ICommand?>(nameof(RegenerateCommand));

    public static readonly DirectProperty<QrCard, string?> ExpiresTextProperty =
        AvaloniaProperty.RegisterDirect<QrCard, string?>(nameof(ExpiresText), card => card.ExpiresText);

    public static readonly RoutedEvent<RoutedEventArgs> CopiedEvent = RoutedEvent.Register<QrCard, RoutedEventArgs>(nameof(Copied), RoutingStrategies.Bubble);

    private string? _expiresText;
    private DispatcherTimer? _timer;

    static QrCard() {
        StateProperty.Changed.AddClassHandler<QrCard>((card, _) => card.Refresh());
        ExpiresAtProperty.Changed.AddClassHandler<QrCard>((card, _) => card.Refresh());
    }

    public QrCard() {
        Refresh();
    }

    public event EventHandler<RoutedEventArgs> Copied {
        add => AddHandler(CopiedEvent, value);
        remove => RemoveHandler(CopiedEvent, value);
    }

    public string? Link {
        get => GetValue(LinkProperty);
        set => SetValue(LinkProperty, value);
    }

    public QrCardState State {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public DateTimeOffset? ExpiresAt {
        get => GetValue(ExpiresAtProperty);
        set => SetValue(ExpiresAtProperty, value);
    }

    public double QrSize {
        get => GetValue(QrSizeProperty);
        set => SetValue(QrSizeProperty, value);
    }

    public string? DoneText {
        get => GetValue(DoneTextProperty);
        set => SetValue(DoneTextProperty, value);
    }

    public string OpenText {
        get => GetValue(OpenTextProperty);
        set => SetValue(OpenTextProperty, value);
    }

    public string CopyText {
        get => GetValue(CopyTextProperty);
        set => SetValue(CopyTextProperty, value);
    }

    public string ExpiredText {
        get => GetValue(ExpiredTextProperty);
        set => SetValue(ExpiredTextProperty, value);
    }

    public string RegenerateText {
        get => GetValue(RegenerateTextProperty);
        set => SetValue(RegenerateTextProperty, value);
    }

    public ICommand? CopyCommand {
        get => GetValue(CopyCommandProperty);
        set => SetValue(CopyCommandProperty, value);
    }

    public ICommand? OpenCommand {
        get => GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    public ICommand? RegenerateCommand {
        get => GetValue(RegenerateCommandProperty);
        set => SetValue(RegenerateCommandProperty, value);
    }

    public string? ExpiresText {
        get => _expiresText;
        private set => SetAndRaise(ExpiresTextProperty, ref _expiresText, value);
    }

    public static string? FormatRemaining(DateTimeOffset? expiresAt, DateTimeOffset now) {
        if(expiresAt is not { } end) {
            return null;
        }

        var left = end - now;
        return left <= TimeSpan.Zero ? "El código venció" : $"Vence en {(int)left.TotalMinutes}:{left.Seconds:00}";
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e) {
        base.OnApplyTemplate(e);
        if(e.NameScope.Find<Button>("PART_Copy") is { } copy) {
            copy.Click += async (_, _) => {
                if(CopyCommand != null) {
                    return;
                }

                if(await ClipboardText.CopyAsync(this, Link)) {
                    RaiseEvent(new RoutedEventArgs(CopiedEvent));
                }
            };
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnAttachedToVisualTree(e);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnDetachedFromVisualTree(e);
        _timer?.Stop();
        _timer = null;
    }

    private void Refresh() {
        PseudoClasses.Set(":loading", State == QrCardState.Loading);
        PseudoClasses.Set(":active", State == QrCardState.Active);
        PseudoClasses.Set(":expired", State == QrCardState.Expired);
        PseudoClasses.Set(":done", State == QrCardState.Done);
        Tick();
        if(_timer == null) {
            return;
        }

        if(State == QrCardState.Active && ExpiresAt != null) {
            _timer.Start();
        } else {
            _timer.Stop();
        }
    }

    private void Tick() {
        ExpiresText = State == QrCardState.Active ? FormatRemaining(ExpiresAt, DateTimeOffset.Now) : null;
    }
}
