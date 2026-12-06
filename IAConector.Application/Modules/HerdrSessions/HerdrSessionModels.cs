using Maxxa.Shared.Abstractions.Herdr;

namespace IAConector.Application.Modules.HerdrSessions;

public sealed record HerdrSession(int Number, HerdrAgent Agent);

public sealed record HerdrSessionReading(HerdrSession Session, int Lines, string Text, bool Truncated);

public sealed record HerdrRadarEntry(HerdrSession Session, string? Recap, string Tail);
