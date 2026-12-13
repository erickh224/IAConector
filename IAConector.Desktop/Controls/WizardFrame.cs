using System.Windows.Input;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;

namespace IAConector.Desktop.Controls;

public sealed class WizardFrame : ContentControl {

    public const double WideWidth = 1008;

    public const double CompactWidth = 720;

    public const double StepTransitionOffset = 8;

    public static readonly TimeSpan StepTransitionDuration = TimeSpan.FromMilliseconds(200);

    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<WizardFrame, string?>(nameof(Title));

    public static readonly StyledProperty<string?> DescriptionProperty = AvaloniaProperty.Register<WizardFrame, string?>(nameof(Description));

    public static readonly StyledProperty<IEnumerable<StepperStep>?> StepsProperty =
        AvaloniaProperty.Register<WizardFrame, IEnumerable<StepperStep>?>(nameof(Steps));

    public static readonly StyledProperty<string> BackTextProperty = AvaloniaProperty.Register<WizardFrame, string>(nameof(BackText), "Atrás");

    public static readonly StyledProperty<ICommand?> BackCommandProperty = AvaloniaProperty.Register<WizardFrame, ICommand?>(nameof(BackCommand));

    public static readonly StyledProperty<bool> BackIsCancelProperty = AvaloniaProperty.Register<WizardFrame, bool>(nameof(BackIsCancel));

    public static readonly StyledProperty<string?> PrimaryTextProperty = AvaloniaProperty.Register<WizardFrame, string?>(nameof(PrimaryText));

    public static readonly StyledProperty<ICommand?> PrimaryCommandProperty = AvaloniaProperty.Register<WizardFrame, ICommand?>(nameof(PrimaryCommand));

    public static readonly StyledProperty<bool> IsBusyProperty = AvaloniaProperty.Register<WizardFrame, bool>(nameof(IsBusy));

    public static readonly StyledProperty<object?> SecondaryContentProperty = AvaloniaProperty.Register<WizardFrame, object?>(nameof(SecondaryContent));

    public static readonly StyledProperty<string> ExitTextProperty = AvaloniaProperty.Register<WizardFrame, string>(nameof(ExitText), "Salir y terminar después");

    public static readonly StyledProperty<ICommand?> ExitCommandProperty = AvaloniaProperty.Register<WizardFrame, ICommand?>(nameof(ExitCommand));

    private TextBlock? _title;
    private TopLevel? _topLevel;
    private UserInteraction? _interaction;
    private Control? _body;
    private CancellationTokenSource? _stepTransition;

    static WizardFrame() {
        TitleProperty.Changed.AddClassHandler<WizardFrame>((frame, _) => frame.FocusTitle());
        StepsProperty.Changed.AddClassHandler<WizardFrame>((frame, _) => frame.PseudoClasses.Set(":steps", frame.Steps != null));
        ContentProperty.Changed.AddClassHandler<WizardFrame>((frame, _) => frame.PlayStepTransition());
    }

    public string? Title {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Description {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public IEnumerable<StepperStep>? Steps {
        get => GetValue(StepsProperty);
        set => SetValue(StepsProperty, value);
    }

    public string BackText {
        get => GetValue(BackTextProperty);
        set => SetValue(BackTextProperty, value);
    }

    public ICommand? BackCommand {
        get => GetValue(BackCommandProperty);
        set => SetValue(BackCommandProperty, value);
    }

    public bool BackIsCancel {
        get => GetValue(BackIsCancelProperty);
        set => SetValue(BackIsCancelProperty, value);
    }

    public string? PrimaryText {
        get => GetValue(PrimaryTextProperty);
        set => SetValue(PrimaryTextProperty, value);
    }

    public ICommand? PrimaryCommand {
        get => GetValue(PrimaryCommandProperty);
        set => SetValue(PrimaryCommandProperty, value);
    }

    public bool IsBusy {
        get => GetValue(IsBusyProperty);
        set => SetValue(IsBusyProperty, value);
    }

    public object? SecondaryContent {
        get => GetValue(SecondaryContentProperty);
        set => SetValue(SecondaryContentProperty, value);
    }

    public string ExitText {
        get => GetValue(ExitTextProperty);
        set => SetValue(ExitTextProperty, value);
    }

    public ICommand? ExitCommand {
        get => GetValue(ExitCommandProperty);
        set => SetValue(ExitCommandProperty, value);
    }

    public void FocusTitle() {
        _title?.Focus(NavigationMethod.Tab);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e) {
        base.OnApplyTemplate(e);
        _title = e.NameScope.Find<TextBlock>("PART_Title");
        _body = e.NameScope.Find<Control>("PART_Body");
        if(_body != null) {
            _body.RenderTransform = new TranslateTransform();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        if(_topLevel != null) {
            _interaction = UserInteraction.For(_topLevel);
            _topLevel.AddHandler(KeyDownEvent, OnWindowKeyDown);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnDetachedFromVisualTree(e);
        _topLevel?.RemoveHandler(KeyDownEvent, OnWindowKeyDown);
        _topLevel = null;
        _interaction = null;
        StopStepTransition();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e) {
        base.OnSizeChanged(e);
        var width = e.NewSize.Width;
        PseudoClasses.Set(":wide", width >= WideWidth);
        PseudoClasses.Set(":compact", width < CompactWidth);
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        if(e.Handled || e.Key != Key.Left || !e.KeyModifiers.HasFlag(KeyModifiers.Alt)) {
            return;
        }

        if(BackCommand?.CanExecute(null) == true) {
            BackCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void PlayStepTransition() {
        StopStepTransition();
        if(_body == null || _topLevel == null || Motion.GetReduce(this)) {
            return;
        }

        var transition = new CancellationTokenSource();
        _stepTransition = transition;
        _ = RunStepTransitionAsync(_body, transition);
    }

    private async Task RunStepTransitionAsync(Control body, CancellationTokenSource transition) {
        var animation = new Animation {
            Duration = StepTransitionDuration,
            Easing = new CubicEaseOut(),
            Children = {
                new KeyFrame { Cue = new Cue(0), Setters = { new Setter(OpacityProperty, 0d), new Setter(TranslateTransform.YProperty, StepTransitionOffset) } },
                new KeyFrame { Cue = new Cue(1), Setters = { new Setter(OpacityProperty, 1d), new Setter(TranslateTransform.YProperty, 0d) } }
            }
        };
        try {
            await animation.RunAsync(body, transition.Token);
        } finally {
            if(_stepTransition == transition) {
                _stepTransition = null;
            }

            transition.Dispose();
        }
    }

    private void StopStepTransition() {
        _stepTransition?.Cancel();
        _stepTransition = null;
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e) {
        if(e.Handled || e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || !IsEffectivelyVisible || string.IsNullOrEmpty(PrimaryText)
            || _interaction is not { HasInteracted: true } || PrimaryCommand?.CanExecute(null) != true) {
            return;
        }

        PrimaryCommand.Execute(null);
        e.Handled = true;
    }
}
