namespace IAConector.Domain.Services.Security;

public interface ICurrentUserContext {
    int? UserId { get; }
    string? ClientIp { get; }
}
