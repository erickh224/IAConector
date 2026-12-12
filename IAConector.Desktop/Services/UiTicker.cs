using Avalonia.Threading;

namespace IAConector.Desktop.Services;

public interface IUiTicker {
    IDisposable Every(TimeSpan interval, Action tick);
}

internal sealed class DispatcherTicker : IUiTicker {

    public IDisposable Every(TimeSpan interval, Action tick) {
        var timer = new DispatcherTimer { Interval = interval };
        timer.Tick += (_, _) => tick();
        timer.Start();
        return new Stopper(timer);
    }

    private sealed class Stopper(DispatcherTimer timer) : IDisposable {
        public void Dispose() {
            timer.Stop();
        }
    }
}