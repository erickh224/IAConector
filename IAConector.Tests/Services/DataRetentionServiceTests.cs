using AwesomeAssertions;
using IAConector.Abstractions.Persistence;
using IAConector.Application.Options;
using IAConector.Application.Services.Maintenance;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Services;

public class DataRetentionServiceTests {

    private readonly Mock<IDataRetentionStore> _store = new();
    private readonly ManualTimeProvider _time = new();

    [Fact]
    public async Task Purges_what_is_older_than_the_configured_days() {
        _store.Setup(x => x.PurgeOlderThanAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(new DataRetentionResult(1, 2, 1, 0, 0, 0));

        var result = await Service(days: 7).PurgeOnceAsync(CancellationToken.None);

        result!.Total.Should().Be(4);
        _store.Verify(x => x.PurgeOlderThanAsync(_time.GetUtcNow().UtcDateTime.AddDays(-7), _time.GetUtcNow().UtcDateTime.AddDays(-30), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Zero_or_negative_days_turn_retention_off(int days) {
        var service = Service(days);

        (await service.PurgeOnceAsync(CancellationToken.None)).Should().BeNull();

        service.Enabled.Should().BeFalse();
        _store.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task A_failed_purge_is_logged_and_does_not_stop_the_service() {
        _store.Setup(x => x.PurgeOlderThanAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("database is locked"));

        (await Service(days: 7).PurgeOnceAsync(CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public void Defaults_keep_a_week_and_run_every_hour() {
        new RetentionOptions().Days.Should().Be(7);
        DataRetentionService.Interval.Should().Be(TimeSpan.FromHours(1));
    }

    private DataRetentionService Service(int days) {
        var services = new ServiceCollection().AddSingleton(_store.Object).BuildServiceProvider();
        return new DataRetentionService(
            services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new RetentionOptions { Days = days }),
            _time,
            NullLogger<DataRetentionService>.Instance);
    }
}
