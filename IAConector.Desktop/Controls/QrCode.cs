using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using QRCoder;

namespace IAConector.Desktop.Controls;

public sealed class QrCode : Control {

    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<QrCode, string?>(nameof(Text));

    public static readonly StyledProperty<IBrush?> InkProperty = AvaloniaProperty.Register<QrCode, IBrush?>(nameof(Ink), Brushes.Black);

    public static readonly StyledProperty<IBrush?> PaperProperty = AvaloniaProperty.Register<QrCode, IBrush?>(nameof(Paper), Brushes.White);

    private bool[,]? _modules;

    static QrCode() {
        AffectsRender<QrCode>(TextProperty, InkProperty, PaperProperty);
        TextProperty.Changed.AddClassHandler<QrCode>((code, _) => code._modules = Encode(code.Text));
    }

    public QrCode() {
        AutomationProperties.SetName(this, "Código QR para vincular; también puedes copiar el enlace");
    }

    public string? Text {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public IBrush? Ink {
        get => GetValue(InkProperty);
        set => SetValue(InkProperty, value);
    }

    public IBrush? Paper {
        get => GetValue(PaperProperty);
        set => SetValue(PaperProperty, value);
    }

    public int ModuleCount => _modules?.GetLength(0) ?? 0;

    public static bool[,]? Encode(string? text) {
        if(string.IsNullOrEmpty(text)) {
            return null;
        }

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var rows = data.ModuleMatrix;
        var modules = new bool[rows.Count, rows.Count];
        for(var y = 0; y < rows.Count; y++) {
            for(var x = 0; x < rows.Count; x++) {
                modules[y, x] = rows[y][x];
            }
        }

        return modules;
    }

    public override void Render(DrawingContext context) {
        var bounds = new Rect(Bounds.Size);
        if(Paper != null) {
            context.DrawRectangle(Paper, null, bounds);
        }

        if(_modules is not { } modules || Ink == null) {
            return;
        }

        var count = modules.GetLength(0);
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var available = Math.Min(bounds.Width, bounds.Height) * scaling;
        var pixelsPerModule = Math.Floor(available / count);
        if(pixelsPerModule < 1) {
            return;
        }

        var module = pixelsPerModule / scaling;
        var size = module * count;
        var left = Math.Round((bounds.Width - size) / 2 * scaling) / scaling;
        var top = Math.Round((bounds.Height - size) / 2 * scaling) / scaling;
        var geometry = new StreamGeometry();
        using(var builder = geometry.Open()) {
            for(var y = 0; y < count; y++) {
                var x = 0;
                while(x < count) {
                    if(!modules[y, x]) {
                        x++;
                        continue;
                    }

                    var start = x;
                    while(x < count && modules[y, x]) {
                        x++;
                    }

                    var rect = new Rect(left + start * module, top + y * module, (x - start) * module, module);
                    builder.BeginFigure(rect.TopLeft, true);
                    builder.LineTo(rect.TopRight);
                    builder.LineTo(rect.BottomRight);
                    builder.LineTo(rect.BottomLeft);
                    builder.EndFigure(true);
                }
            }
        }

        context.DrawGeometry(Ink, null, geometry);
    }
}
