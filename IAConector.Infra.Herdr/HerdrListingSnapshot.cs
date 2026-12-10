namespace IAConector.Infra.Herdr;

/// <summary>
/// Último listado de herdr, compartido entre quienes lo piden dentro de la ventana de vigencia (contada desde que se
/// lanzó la consulta). Quien llega mientras la consulta está en curso se suma a ella en vez de lanzar otra. Un listado
/// que falló no se reutiliza, e Invalidate obliga a consultar de nuevo. La consulta compartida no usa el token de
/// ningún llamador: si uno cancela, los demás siguen esperando el mismo resultado.
/// </summary>
internal sealed class HerdrListingSnapshot<T> {

    private readonly Lock _gate = new();
    private readonly TimeProvider _timeProvider;
    private Task<T>? _current;
    private DateTimeOffset _startedAt;

    public HerdrListingSnapshot(TimeProvider timeProvider) {
        _timeProvider = timeProvider;
    }

    public Task<T> GetAsync(Func<CancellationToken, Task<T>> fetch, TimeSpan lifetime, CancellationToken cancellationToken) {
        if(lifetime <= TimeSpan.Zero) {
            return fetch(cancellationToken);
        }

        Task<T> current;
        lock(_gate) {
            if(_current == null || IsStale(_current, lifetime)) {
                _startedAt = _timeProvider.GetUtcNow();
                _current = Task.Run(() => fetch(CancellationToken.None), CancellationToken.None);
            }

            current = _current;
        }

        return current.WaitAsync(cancellationToken);
    }

    public void Invalidate() {
        lock(_gate) {
            _current = null;
        }
    }

    private bool IsStale(Task<T> task, TimeSpan lifetime) {
        if(!task.IsCompleted) {
            return false;
        }

        return !task.IsCompletedSuccessfully || _timeProvider.GetUtcNow() - _startedAt >= lifetime;
    }
}
