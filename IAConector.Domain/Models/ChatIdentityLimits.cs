namespace IAConector.Domain.Models;

public static class ChatIdentityLimits {

    public const int MaxPending = 20;

    public static readonly TimeSpan PendingLifetime = TimeSpan.FromDays(30);

    public static readonly TimeSpan PendingNoticeInterval = TimeSpan.FromDays(1);
}
