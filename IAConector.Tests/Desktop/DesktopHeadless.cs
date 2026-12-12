using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using IAConector.Desktop;

namespace IAConector.Tests.Desktop;

public static class HeadlessDesktopApp {
    public static AppBuilder BuildAvaloniaApp() {
        return AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont();
    }
}

internal static class DesktopHeadless {

    public const string CaptureFolderVariable = "IACONECTOR_CAPTURES";

    private static readonly Lazy<HeadlessUnitTestSession> _session = new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessDesktopApp)));

    public static HeadlessUnitTestSession Session => _session.Value;

    public static IEnumerable<ThemeVariant> Themes => [ThemeVariant.Light, ThemeVariant.Dark];

    public static Window Show(Control content, double width, double height, ThemeVariant theme) {
        var window = new Window { Width = width, Height = height, Content = content, RequestedThemeVariant = theme, SizeToContent = SizeToContent.Manual };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    public static bool Capture(Window window, string area, string name) {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame();
        if(frame == null) {
            return false;
        }

        if(System.Environment.GetEnvironmentVariable(CaptureFolderVariable) is { Length: > 0 } root) {
            var folder = Path.Combine(root, area);
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }

        return frame.PixelSize.Width > 0;
    }

    public static string ThemeName(ThemeVariant theme) {
        return theme == ThemeVariant.Dark ? "oscuro" : "claro";
    }
}
