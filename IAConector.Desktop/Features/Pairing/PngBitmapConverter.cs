using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace IAConector.Desktop.Features.Pairing;

public sealed class PngBitmapConverter : IValueConverter {

    public static PngBitmapConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) {
        if(value is not byte[] { Length: > 0 } png) {
            return null;
        }

        using var stream = new MemoryStream(png);
        return new Bitmap(stream);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) {
        throw new NotSupportedException();
    }
}
