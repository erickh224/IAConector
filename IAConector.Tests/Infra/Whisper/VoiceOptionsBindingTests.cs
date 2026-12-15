using AwesomeAssertions;
using IAConector.Infra.Whisper;
using IAConector.Infra.Whisper.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace IAConector.Tests.Infra.Whisper;

public class VoiceOptionsBindingTests {

    [Fact]
    public void Without_a_Voice_section_transcription_is_on_with_the_small_model_in_spanish() {
        var options = Bind(new Dictionary<string, string?>());

        options.Enabled.Should().BeTrue();
        options.Model.Should().Be("small");
        options.Language.Should().Be("es");
        options.ModelPath.Should().BeEmpty();
        options.MaxSeconds.Should().Be(300);
        WhisperModelCatalog.Find(options.Model).Should().NotBeNull();
    }

    [Fact]
    public void The_Voice_section_overrides_every_default() {
        var options = Bind(new Dictionary<string, string?> {
            ["Voice:Enabled"] = "false",
            ["Voice:Model"] = "base",
            ["Voice:Language"] = "auto",
            ["Voice:ModelPath"] = @"D:\modelos\ggml-base.bin",
            ["Voice:MaxSeconds"] = "120"
        });

        options.Enabled.Should().BeFalse();
        options.Model.Should().Be("base");
        options.Language.Should().Be("auto");
        options.ModelPath.Should().Be(@"D:\modelos\ggml-base.bin");
        options.MaxSeconds.Should().Be(120);
    }

    [Fact]
    public void The_bot_registers_the_whisper_transcriber_with_its_options() {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Voice:Model"] = "tiny" }).Build();
        var services = new ServiceCollection();
        services.AddLogging();

        services.AddWhisperTranscription(configuration);

        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IAConector.Abstractions.Speech.IVoiceTranscriber>().Should().BeOfType<WhisperVoiceTranscriber>();
        provider.GetRequiredService<IOptions<VoiceOptions>>().Value.Model.Should().Be("tiny");
    }

    private static VoiceOptions Bind(Dictionary<string, string?> values) {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.Configure<VoiceOptions>(configuration.GetSection(VoiceOptions.SectionName));
        return services.BuildServiceProvider().GetRequiredService<IOptions<VoiceOptions>>().Value;
    }
}
