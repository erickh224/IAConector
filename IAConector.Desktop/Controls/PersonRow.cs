using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;

namespace IAConector.Desktop.Controls;

public sealed class PersonRow : TemplatedControl {

    public static readonly StyledProperty<string?> DisplayNameProperty = AvaloniaProperty.Register<PersonRow, string?>(nameof(DisplayName));

    public static readonly StyledProperty<string?> MetaProperty = AvaloniaProperty.Register<PersonRow, string?>(nameof(Meta));

    public static readonly StyledProperty<object?> PillsProperty = AvaloniaProperty.Register<PersonRow, object?>(nameof(Pills));

    public static readonly StyledProperty<object?> ActionsProperty = AvaloniaProperty.Register<PersonRow, object?>(nameof(Actions));

    public static readonly DirectProperty<PersonRow, string> InitialsProperty =
        AvaloniaProperty.RegisterDirect<PersonRow, string>(nameof(Initials), row => row.Initials);

    private string _initials = "?";

    static PersonRow() {
        DisplayNameProperty.Changed.AddClassHandler<PersonRow>((row, _) => row.Refresh());
        MetaProperty.Changed.AddClassHandler<PersonRow>((row, _) => row.Refresh());
    }

    public string? DisplayName {
        get => GetValue(DisplayNameProperty);
        set => SetValue(DisplayNameProperty, value);
    }

    public string? Meta {
        get => GetValue(MetaProperty);
        set => SetValue(MetaProperty, value);
    }

    public object? Pills {
        get => GetValue(PillsProperty);
        set => SetValue(PillsProperty, value);
    }

    public object? Actions {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }

    public string Initials {
        get => _initials;
        private set => SetAndRaise(InitialsProperty, ref _initials, value);
    }

    public static string InitialsOf(string? name) {
        var words = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(word => word.TrimStart('@'))
            .Where(word => word.Length > 0 && char.IsLetterOrDigit(word[0]))
            .ToList();
        return words.Count switch {
            0 => "?",
            1 => words[0][..Math.Min(2, words[0].Length)].ToUpperInvariant(),
            _ => string.Concat(char.ToUpperInvariant(words[0][0]), char.ToUpperInvariant(words[^1][0]))
        };
    }

    private void Refresh() {
        Initials = InitialsOf(DisplayName);
        AutomationProperties.SetName(this, string.Join(", ", new[] { DisplayName, Meta }.Where(part => !string.IsNullOrWhiteSpace(part))));
    }
}
