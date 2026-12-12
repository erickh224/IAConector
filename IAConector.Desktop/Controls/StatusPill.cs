using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace IAConector.Desktop.Controls;

public sealed class StatusPill : TemplatedControl {

    public static readonly StyledProperty<StatusKind> KindProperty = AvaloniaProperty.Register<StatusPill, StatusKind>(nameof(Kind));

    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<StatusPill, string?>(nameof(Text));

    public static readonly StyledProperty<Geometry?> IconProperty = AvaloniaProperty.Register<StatusPill, Geometry?>(nameof(Icon));

    public static readonly DirectProperty<StatusPill, Geometry?> ResolvedIconProperty =
        AvaloniaProperty.RegisterDirect<StatusPill, Geometry?>(nameof(ResolvedIcon), pill => pill.ResolvedIcon);

    private Geometry? _resolvedIcon;

    static StatusPill() {
        KindProperty.Changed.AddClassHandler<StatusPill>((pill, _) => pill.Refresh());
        IconProperty.Changed.AddClassHandler<StatusPill>((pill, _) => pill.Refresh());
        TextProperty.Changed.AddClassHandler<StatusPill>((pill, _) => pill.Refresh());
    }

    public StatusPill() {
        Refresh();
    }

    public StatusKind Kind {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public string? Text {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public Geometry? Icon {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public Geometry? ResolvedIcon {
        get => _resolvedIcon;
        private set => SetAndRaise(ResolvedIconProperty, ref _resolvedIcon, value);
    }

    public static string DefaultIconKey(StatusKind kind) {
        return kind switch {
            StatusKind.Ok => "Icon.CheckmarkCircleFilled",
            StatusKind.Warning => "Icon.WarningFilled",
            StatusKind.Error => "Icon.ErrorCircleFilled",
            StatusKind.Info => "Icon.InfoFilled",
            StatusKind.Busy => "Icon.Circle",
            _ => "Icon.Circle"
        };
    }

    private void Refresh() {
        PseudoClasses.Set(":neutral", Kind == StatusKind.Neutral);
        PseudoClasses.Set(":ok", Kind == StatusKind.Ok);
        PseudoClasses.Set(":warning", Kind == StatusKind.Warning);
        PseudoClasses.Set(":error", Kind == StatusKind.Error);
        PseudoClasses.Set(":info", Kind == StatusKind.Info);
        PseudoClasses.Set(":busy", Kind == StatusKind.Busy);
        ResolvedIcon = Icon ?? IconResources.Find(DefaultIconKey(Kind));
        AutomationProperties.SetName(this, Text);
        AutomationProperties.SetItemStatus(this, Text);
    }
}
