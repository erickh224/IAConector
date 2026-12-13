using Avalonia;

namespace IAConector.Desktop.Controls;

public sealed class Motion : AvaloniaObject {

    public static readonly AttachedProperty<bool> ReduceProperty =
        AvaloniaProperty.RegisterAttached<Motion, Visual, bool>("Reduce", inherits: true);

    public static bool GetReduce(Visual visual) {
        return visual.GetValue(ReduceProperty);
    }

    public static void SetReduce(Visual visual, bool value) {
        visual.SetValue(ReduceProperty, value);
    }
}
