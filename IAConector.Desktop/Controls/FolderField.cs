using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Platform.Storage;

namespace IAConector.Desktop.Controls;

public sealed class FolderField : TemplatedControl {

    public static readonly StyledProperty<string?> PathProperty =
        AvaloniaProperty.Register<FolderField, string?>(nameof(Path), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<string?> PlaceholderTextProperty = AvaloniaProperty.Register<FolderField, string?>(nameof(PlaceholderText));

    public static readonly StyledProperty<string> PickerTitleProperty = AvaloniaProperty.Register<FolderField, string>(nameof(PickerTitle), "Elige la carpeta de trabajo");

    public static readonly StyledProperty<string> PickTextProperty = AvaloniaProperty.Register<FolderField, string>(nameof(PickText), "Elegir carpeta…");

    public static readonly StyledProperty<FieldValidation> ValidationProperty = AvaloniaProperty.Register<FolderField, FieldValidation>(nameof(Validation));

    public static readonly StyledProperty<string?> ValidationMessageProperty = AvaloniaProperty.Register<FolderField, string?>(nameof(ValidationMessage));

    private TextBox? _box;

    static FolderField() {
        ValidationProperty.Changed.AddClassHandler<FolderField>((field, _) => field.Refresh());
        FocusableProperty.OverrideDefaultValue<FolderField>(false);
    }

    public FolderField() {
        Refresh();
    }

    public string? Path {
        get => GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    public string? PlaceholderText {
        get => GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    public string PickerTitle {
        get => GetValue(PickerTitleProperty);
        set => SetValue(PickerTitleProperty, value);
    }

    public string PickText {
        get => GetValue(PickTextProperty);
        set => SetValue(PickTextProperty, value);
    }

    public FieldValidation Validation {
        get => GetValue(ValidationProperty);
        set => SetValue(ValidationProperty, value);
    }

    public string? ValidationMessage {
        get => GetValue(ValidationMessageProperty);
        set => SetValue(ValidationMessageProperty, value);
    }

    public async Task PickAsync() {
        if(TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } storage) {
            return;
        }

        var start = string.IsNullOrWhiteSpace(Path) ? null : await storage.TryGetFolderFromPathAsync(Path);
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = PickerTitle, AllowMultiple = false, SuggestedStartLocation = start });
        if(folders.Count > 0 && folders[0].TryGetLocalPath() is { } chosen) {
            SetCurrentValue(PathProperty, chosen);
        }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e) {
        base.OnApplyTemplate(e);
        _box = e.NameScope.Find<TextBox>("PART_TextBox");
        Refresh();
        if(e.NameScope.Find<Button>("PART_Pick") is { } pick) {
            pick.Click += async (_, _) => await PickAsync();
        }
    }

    private void Refresh() {
        PseudoClasses.Set(":valid", Validation == FieldValidation.Valid);
        PseudoClasses.Set(":invalid", Validation == FieldValidation.Invalid);
        _box?.Classes.Set("invalid", Validation == FieldValidation.Invalid);
    }
}
