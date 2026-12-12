using System.Collections.ObjectModel;
using IAConector.Desktop.Controls;

namespace IAConector.Desktop.Services;

public sealed record ToastMessage(string Text, MessageSeverity Severity);

public interface IToastService {
    void Show(string text, MessageSeverity severity = MessageSeverity.Success);
}

public sealed class ToastService : IToastService {

    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(4);

    private const int _maxVisible = 3;

    private readonly IUiTicker _ticker;

    public ToastService(IUiTicker ticker) {
        _ticker = ticker;
    }

    public ObservableCollection<ToastMessage> Items { get; } = [];

    public void Show(string text, MessageSeverity severity = MessageSeverity.Success) {
        var toast = new ToastMessage(text, severity);
        while(Items.Count >= _maxVisible) {
            Items.RemoveAt(0);
        }

        Items.Add(toast);
        IDisposable? timer = null;
        timer = _ticker.Every(Duration, () => {
            timer?.Dispose();
            Items.Remove(toast);
        });
    }
}
