using System.Globalization;
using Avalonia.Data.Converters;

namespace IAConector.Desktop.Controls;

public sealed class FailedToSeverityConverter : IValueConverter {

    public static FailedToSeverityConverter ErrorOrSuccess { get; } = new(MessageSeverity.Success);

    public static FailedToSeverityConverter ErrorOrInfo { get; } = new(MessageSeverity.Info);

    private readonly MessageSeverity _otherwise;

    private FailedToSeverityConverter(MessageSeverity otherwise) {
        _otherwise = otherwise;
    }

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) {
        return value is true ? MessageSeverity.Error : _otherwise;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) {
        throw new NotSupportedException();
    }
}
