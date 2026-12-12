using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace IAConector.Desktop.Controls;

public sealed record StepperStep(string Title, StepState State);

public sealed class StepperEntry {

    public StepperEntry(int number, int count, StepperStep step) {
        Number = number;
        Title = step.Title;
        State = step.State;
        IsLast = number == count;
    }

    public int Number { get; }

    public string Title { get; }

    public StepState State { get; }

    public bool IsLast { get; }

    public bool IsDone => State == StepState.Done;

    public bool IsCurrent => State == StepState.Current;

    public bool IsPending => State == StepState.Pending;

    public bool IsError => State == StepState.Error;

    public bool ShowsNumber => State is StepState.Pending or StepState.Current;

    public string NumberText => Number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public string AutomationName => $"Paso {Number}: {Title}";

    public string StatusText => State switch {
        StepState.Done => "Hecho",
        StepState.Current => "Paso actual",
        StepState.Error => "Con error",
        _ => "Pendiente"
    };
}

public sealed class Stepper : TemplatedControl {

    public static readonly StyledProperty<IEnumerable<StepperStep>?> StepsProperty =
        AvaloniaProperty.Register<Stepper, IEnumerable<StepperStep>?>(nameof(Steps));

    public static readonly StyledProperty<Orientation> OrientationProperty =
        AvaloniaProperty.Register<Stepper, Orientation>(nameof(Orientation), Orientation.Vertical);

    public static readonly DirectProperty<Stepper, IReadOnlyList<StepperEntry>> EntriesProperty =
        AvaloniaProperty.RegisterDirect<Stepper, IReadOnlyList<StepperEntry>>(nameof(Entries), stepper => stepper.Entries);

    public static readonly DirectProperty<Stepper, string?> SummaryProperty =
        AvaloniaProperty.RegisterDirect<Stepper, string?>(nameof(Summary), stepper => stepper.Summary);

    public static readonly DirectProperty<Stepper, double> ProgressProperty =
        AvaloniaProperty.RegisterDirect<Stepper, double>(nameof(Progress), stepper => stepper.Progress);

    private IReadOnlyList<StepperEntry> _entries = [];
    private string? _summary;
    private double _progress;
    private INotifyCollectionChanged? _observed;

    static Stepper() {
        StepsProperty.Changed.AddClassHandler<Stepper>((stepper, _) => stepper.Observe());
        OrientationProperty.Changed.AddClassHandler<Stepper>((stepper, _) => stepper.RefreshOrientation());
    }

    public Stepper() {
        RefreshOrientation();
    }

    public IEnumerable<StepperStep>? Steps {
        get => GetValue(StepsProperty);
        set => SetValue(StepsProperty, value);
    }

    public Orientation Orientation {
        get => GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    public IReadOnlyList<StepperEntry> Entries {
        get => _entries;
        private set => SetAndRaise(EntriesProperty, ref _entries, value);
    }

    public string? Summary {
        get => _summary;
        private set => SetAndRaise(SummaryProperty, ref _summary, value);
    }

    public double Progress {
        get => _progress;
        private set => SetAndRaise(ProgressProperty, ref _progress, value);
    }

    private void Observe() {
        if(_observed != null) {
            _observed.CollectionChanged -= OnStepsChanged;
        }

        _observed = Steps as INotifyCollectionChanged;
        if(_observed != null) {
            _observed.CollectionChanged += OnStepsChanged;
        }

        Rebuild();
    }

    private void OnStepsChanged(object? sender, NotifyCollectionChangedEventArgs e) {
        Rebuild();
    }

    private void Rebuild() {
        var steps = Steps?.ToList() ?? [];
        Entries = steps.Select((step, index) => new StepperEntry(index + 1, steps.Count, step)).ToList();
        var current = Entries.FirstOrDefault(entry => entry.IsCurrent || entry.IsError) ?? Entries.LastOrDefault(entry => entry.IsDone);
        Summary = current == null ? null : $"Paso {current.Number} de {Entries.Count} · {current.Title}";
        Progress = Entries.Count == 0 || current == null ? 0 : 100.0 * current.Number / Entries.Count;
    }

    private void RefreshOrientation() {
        PseudoClasses.Set(":vertical", Orientation == Orientation.Vertical);
        PseudoClasses.Set(":horizontal", Orientation == Orientation.Horizontal);
    }
}
