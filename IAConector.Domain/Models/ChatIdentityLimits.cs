namespace IAConector.Domain.Models;

/// <summary>Topes de las solicitudes de acceso: que un desconocido insistiendo no llene la base ni el chat del owner.</summary>
public static class ChatIdentityLimits {

    /// <summary>Solicitudes pendientes a la vez. Pasado esto, los desconocidos nuevos se ignoran sin registrarlos.</summary>
    public const int MaxPending = 20;

    /// <summary>Una solicitud que nadie aprobó se borra con la retención pasado este tiempo.</summary>
    public static readonly TimeSpan PendingLifetime = TimeSpan.FromDays(30);

    /// <summary>A una persona pendiente se le contesta «pendiente de aprobación» a lo más una vez en este lapso.</summary>
    public static readonly TimeSpan PendingNoticeInterval = TimeSpan.FromDays(1);
}
