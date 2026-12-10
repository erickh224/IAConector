namespace IAConector.Tests;

internal sealed class ManualTimeProvider : TimeProvider {
    private DateTimeOffset _now = new(2026, 12, 6, 3, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan delta) => _now += delta;
}
