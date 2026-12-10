using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.SessionMedia;

internal sealed class SessionMediaSender : ISessionMediaSender {

    private readonly IEnumerable<IChatFileSender> _senders;
    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;
    private readonly ILogger<SessionMediaSender> _logger;

    public SessionMediaSender(IEnumerable<IChatFileSender> senders, IOptionsMonitor<HerdrSessionsOptions> options, ILogger<SessionMediaSender> logger) {
        _senders = senders;
        _options = options;
        _logger = logger;
    }

    public async Task<int> SendReferencedFilesAsync(string answer, string? sessionFolder, ChatChannel channel, string conversationId, CancellationToken cancellationToken = default) {
        var sender = _senders.FirstOrDefault(s => s.Channel == channel);
        if(sender == null) {
            return 0;
        }

        var files = new List<OutboundChatFile>();
        foreach(var referenced in ReferencedFileFinder.Find(answer, sessionFolder, _options.CurrentValue.AllowedRootPath)) {
            var content = await ReadAsync(referenced.Path, cancellationToken);
            if(content == null) {
                continue;
            }

            var name = Path.GetFileName(referenced.Path);
            files.Add(new OutboundChatFile {
                FileName = name,
                Content = content,
                MimeType = referenced.MimeType,
                Kind = referenced.Kind,
                Caption = referenced.Kind == OutboundChatFileKind.Photo ? name : null
            });
        }

        if(files.Count == 0) {
            return 0;
        }

        try {
            await sender.SendFilesAsync(new OutboundChatFiles { Channel = channel, ConversationId = conversationId, Silent = true, Files = files }, cancellationToken);
            return files.Count;
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _logger.LogWarning("No se pudieron mandar {Count} archivo(s) que menciona la respuesta: {Error}", files.Count, ex.Message);
            return 0;
        }
    }

    /// <summary>Se relee el tamaño al leer: el archivo pudo crecer después de revisarlo.</summary>
    private async Task<byte[]?> ReadAsync(string path, CancellationToken cancellationToken) {
        try {
            var content = await File.ReadAllBytesAsync(path, cancellationToken);
            return content.LongLength is > 0 and <= ReferencedFileFinder.MaxFileBytes ? content : null;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            _logger.LogWarning("No se pudo leer {Path} para mandarlo al chat: {Error}", path, ex.Message);
            return null;
        }
    }
}
