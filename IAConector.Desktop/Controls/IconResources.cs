using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace IAConector.Desktop.Controls;

public static class IconResources {

    public static Geometry? Find(string? key) {
        return !string.IsNullOrEmpty(key) && Avalonia.Application.Current is { } app && app.TryGetResource(key, null, out var value) ? value as Geometry : null;
    }
}

public sealed class IconKeyConverter : IValueConverter {

    public static IconKeyConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) {
        return IconResources.Find(value as string);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) {
        throw new NotSupportedException();
    }
}
