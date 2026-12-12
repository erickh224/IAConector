using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;

namespace IAConector.Desktop.Controls;

public sealed class ProgressRing : TemplatedControl {

    public static readonly StyledProperty<bool> IsActiveProperty = AvaloniaProperty.Register<ProgressRing, bool>(nameof(IsActive), true);

    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<ProgressRing, double>(nameof(Thickness), 2.5);

    public ProgressRing() {
        AutomationProperties.SetName(this, "Cargando");
    }

    public bool IsActive {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public double Thickness {
        get => GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }
}
