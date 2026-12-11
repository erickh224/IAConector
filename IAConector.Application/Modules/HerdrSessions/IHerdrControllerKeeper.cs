namespace IAConector.Application.Modules.HerdrSessions;

public interface IHerdrControllerKeeper {
    /// <summary>Revisa que la sesión controlador esté abierta y la abre si falta. Devuelve cuánto esperar hasta la próxima revisión.</summary>
    Task<TimeSpan> CheckAsync(CancellationToken cancellationToken = default);
}
