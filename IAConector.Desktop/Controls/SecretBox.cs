using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;

namespace IAConector.Desktop.Controls;

public sealed class SecretBox : TemplatedControl {

    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<SecretBox, string?>(nameof(Text), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> IsRevealedProperty =
        AvaloniaProperty.Register<SecretBox, bool>(nameof(IsRevealed), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<string?> PlaceholderTextProperty = AvaloniaProperty.Register<SecretBox, string?>(nameof(PlaceholderText));

    public static readonly StyledProperty<bool> CanPasteProperty = AvaloniaProperty.Register<SecretBox, bool>(nameof(CanPaste), true);

    public static readonly StyledProperty<FieldValidation> ValidationProperty = AvaloniaProperty.Register<SecretBox, FieldValidation>(nameof(Validation));

    public static readonly StyledProperty<string?> ValidationMessageProperty = AvaloniaProperty.Register<SecretBox, string?>(nameof(ValidationMessage));

    private TextBox? _box;

    static SecretBox() {
        ValidationProperty.Changed.AddClassHandler<SecretBox>((box, _) => box.Refresh());
        FocusableProperty.OverrideDefaultValue<SecretBox>(false);
    }

    public SecretBox() {
        Refresh();
    }

    public string? Text {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public bool IsRevealed {
        get => GetValue(IsRevealedProperty);
        set => SetValue(IsRevealedProperty, value);
    }

    public string? PlaceholderText {
        get => GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    public bool CanPaste {
        get => GetValue(CanPasteProperty);
        set => SetValue(CanPasteProperty, value);
    }

    public FieldValidation Validation {
        get => GetValue(ValidationProperty);
        set => SetValue(ValidationProperty, value);
    }

    public string? ValidationMessage {
        get => GetValue(ValidationMessageProperty);
        set => SetValue(ValidationMessageProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e) {
        base.OnApplyTemplate(e);
        _box = e.NameScope.Find<TextBox>("PART_TextBox");
        Refresh();
        if(e.NameScope.Find<Button>("PART_Paste") is { } paste) {
            paste.Click += async (_, _) => {
                if(await ClipboardText.ReadAsync(this) is { } text) {
                    SetCurrentValue(TextProperty, text.Trim());
                    _box?.Focus();
                }
            };
        }
    }

    protected override void OnGotFocus(Avalonia.Input.FocusChangedEventArgs e) {
        base.OnGotFocus(e);
        if(e.Source == this) {
            _box?.Focus();
        }
    }

    private void Refresh() {
        PseudoClasses.Set(":valid", Validation == FieldValidation.Valid);
        PseudoClasses.Set(":invalid", Validation == FieldValidation.Invalid);
        _box?.Classes.Set("invalid", Validation == FieldValidation.Invalid);
    }
}
