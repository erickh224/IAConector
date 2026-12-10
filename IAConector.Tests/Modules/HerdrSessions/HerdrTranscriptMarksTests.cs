using FluentAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace IAConector.Tests.Modules.HerdrSessions;

public class HerdrTranscriptMarksTests {

    private const string Key = "term_1";
    private const string File = "C:/t/s1.jsonl";

    private static readonly TimeSpan NeverStale = TimeSpan.FromDays(1);

    private readonly InMemoryHerdrTranscriptMarkStore _store = new();
    private readonly ManualTimeProvider _time = new();

    private HerdrTranscriptMarks CreateSut() {
        var services = new ServiceCollection();
        services.AddSingleton<IHerdrTranscriptMarkStore>(_store);
        return new HerdrTranscriptMarks(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), _time, NullLogger<HerdrTranscriptMarks>.Instance);
    }

    private static async Task<HerdrTranscriptMarks> LoadedAsync(HerdrTranscriptMarks sut) {
        await sut.EnsureLoadedAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        return sut;
    }

    [Fact]
    public async Task A_session_seen_for_the_first_time_starts_where_it_is_told() {
        var sut = await LoadedAsync(CreateSut());

        sut.Window(Key, File, () => 120, NeverStale).Should().Be(new HerdrMirrorWindow(120, null, false));
    }

    [Fact]
    public void Nothing_is_mirrored_until_the_saved_marks_load() {
        CreateSut().Window(Key, File, () => 0, NeverStale).Should().BeNull();
    }

    [Fact]
    public async Task A_new_transcript_for_a_known_session_is_read_from_its_beginning() {
        var sut = await LoadedAsync(CreateSut());
        sut.Window(Key, File, () => 500, NeverStale);

        sut.Window(Key, "C:/t/s2.jsonl", () => 900, NeverStale)!.Mark.Should().Be(0);
    }

    [Fact]
    public async Task An_open_claim_stops_the_mirror_and_its_release_skips_what_the_delegation_reported() {
        var sut = await LoadedAsync(CreateSut());
        sut.Window(Key, File, () => 100, NeverStale);

        sut.Claim(Key, File, 100);
        sut.Window(Key, File, () => 0, NeverStale).Should().Be(new HerdrMirrorWindow(100, 100, false));

        sut.Release(Key, File, 400);
        sut.Window(Key, File, () => 0, NeverStale).Should().Be(new HerdrMirrorWindow(400, null, false));
    }

    [Fact]
    public async Task Turns_before_a_claim_are_mirrored_first_and_then_the_claim_is_skipped() {
        var sut = await LoadedAsync(CreateSut());
        sut.Window(Key, File, () => 100, NeverStale);
        sut.Claim(Key, File, 250);
        sut.Release(Key, File, 400);

        sut.Window(Key, File, () => 0, NeverStale).Should().Be(new HerdrMirrorWindow(100, 250, true));
        sut.Advance(Key, File, 250);

        sut.Window(Key, File, () => 0, NeverStale).Should().Be(new HerdrMirrorWindow(400, null, false));
    }

    [Fact]
    public async Task A_claim_left_open_too_long_is_released_at_the_current_end() {
        var sut = await LoadedAsync(CreateSut());
        var file = Path.Combine(Path.GetTempPath(), $"iac-marks-{Guid.NewGuid():N}.jsonl");
        await System.IO.File.WriteAllTextAsync(file, new string('x', 300));
        sut.Window(Key, file, () => 100, NeverStale);
        sut.Claim(Key, file, 100);

        _time.Advance(TimeSpan.FromHours(3));

        sut.Window(Key, file, () => 0, TimeSpan.FromHours(2)).Should().Be(new HerdrMirrorWindow(300, null, false));
    }

    [Fact]
    public async Task Marks_and_claims_survive_a_restart() {
        var sut = await LoadedAsync(CreateSut());
        sut.Window(Key, File, () => 100, NeverStale);
        sut.Advance(Key, File, 180);
        sut.Claim(Key, File, 180);
        await sut.FlushAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        var restarted = await LoadedAsync(CreateSut());

        restarted.Window(Key, File, () => 999, NeverStale).Should().Be(new HerdrMirrorWindow(180, 180, false));
    }

    [Fact]
    public async Task A_claim_made_before_the_marks_load_keeps_the_saved_mark() {
        var before = await LoadedAsync(CreateSut());
        before.Window(Key, File, () => 100, NeverStale);
        await before.FlushAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        var sut = CreateSut();
        sut.Claim(Key, File, 300);
        await LoadedAsync(sut);

        sut.Window(Key, File, () => 999, NeverStale).Should().Be(new HerdrMirrorWindow(100, 300, false));
    }

    [Fact]
    public async Task If_the_store_never_loads_the_mirror_goes_on_without_it() {
        _store.FailLoads = true;
        var sut = CreateSut();

        await sut.EnsureLoadedAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        sut.IsLoaded.Should().BeFalse();
        await sut.EnsureLoadedAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        await sut.EnsureLoadedAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        sut.IsLoaded.Should().BeTrue();
    }

    [Fact]
    public async Task A_failed_save_is_retried_on_the_next_flush() {
        var sut = await LoadedAsync(CreateSut());
        sut.Window(Key, File, () => 100, NeverStale);
        _store.FailSaves = true;
        await sut.FlushAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        _store.Rows.Should().BeEmpty();

        _store.FailSaves = false;
        await sut.FlushAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        _store.Rows[Key].Mark.Should().Be(100);
    }

    [Fact]
    public async Task Marks_of_sessions_unseen_for_a_week_are_purged() {
        var sut = await LoadedAsync(CreateSut());
        sut.Window("term_viejo", File, () => 10, NeverStale);
        await sut.FlushAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        _time.Advance(HerdrTranscriptMarks.Retention + TimeSpan.FromDays(1));
        sut.Window(Key, File, () => 10, NeverStale);
        await sut.FlushAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        _store.Rows.Keys.Should().Equal(Key);
    }
}
