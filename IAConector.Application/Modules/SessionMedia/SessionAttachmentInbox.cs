using System.Globalization;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.SessionMedia;

/// <summary>
/// Guarda cada adjunto en <c>&lt;carpeta de la sesión&gt;/.iaconector/inbox</c> si esa carpeta está dentro de la permitida
/// (si no, en inbox/&lt;terminal&gt; dentro de la carpeta local de IAConector), nunca pisa un archivo y le pasa las rutas al agente por el
/// mismo camino que el texto: misma regla de sesiones writable y misma cola si está ocupada. Solo escribe en la carpeta de
/// una sesión writable. Las fotos de un álbum llegan como mensajes sueltos: se juntan hasta que pasa
/// <see cref="AlbumWindow"/> sin novedades y van en un solo prompt. Como con el texto, el acuse es una reacción sobre el
/// mensaje (el primero del álbum) y la respuesta del agente vuelve como respuesta a él; solo si no se puede reaccionar
/// se contesta con texto.
/// </summary>
internal sealed class SessionAttachmentInbox : ISessionAttachmentInbox {

    public const long MaxDownloadBytes = 20L * 1024 * 1024;

    private const string AppFolder = ".iaconector";
    private const string InboxFolder = "inbox";
    private const int MaxNameAttempts = 100;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHerdrDelegationCoordinator _coordinator;
    private readonly IEnumerable<IChatMediaDownloader> _downloaders;
    private readonly IEnumerable<IChatOutboundClient> _outboundClients;
    private readonly IEnumerable<IChatReactions> _reactions;
    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SessionAttachmentInbox> _logger;
    private readonly object _sync = new();
    private readonly Dictionary<string, PendingAlbum> _albums = new(StringComparer.Ordinal);
    private readonly List<PendingAlbum> _delivering = [];

    public SessionAttachmentInbox(
        IServiceScopeFactory scopeFactory,
        IHerdrDelegationCoordinator coordinator,
        IEnumerable<IChatMediaDownloader> downloaders,
        IEnumerable<IChatOutboundClient> outboundClients,
        IEnumerable<IChatReactions> reactions,
        IOptionsMonitor<HerdrSessionsOptions> options,
        TimeProvider timeProvider,
        ILogger<SessionAttachmentInbox> logger) {
        _scopeFactory = scopeFactory;
        _coordinator = coordinator;
        _downloaders = downloaders;
        _outboundClients = outboundClients;
        _reactions = reactions;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public TimeSpan AlbumWindow { get; init; } = TimeSpan.FromMilliseconds(1500);

    /// <summary>Donde van los archivos de una sesión cuya carpeta no está dentro de la permitida.</summary>
    public string FallbackRoot { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IAConector", "inbox");

    public async Task<string?> AcceptAsync(InboundChatMessage message, string sessionSelector, CancellationToken cancellationToken = default) {
        var albumKey = string.IsNullOrWhiteSpace(message.MediaGroupId) ? null : $"{ConversationKey(message.Channel, message.ConversationId)}|{message.MediaGroupId}";
        await FlushPendingAsync(ConversationKey(message.Channel, message.ConversationId), albumKey, cancellationToken);
        var album = albumKey == null ? null : JoinAlbum(albumKey, message, sessionSelector);
        try {
            var batch = await SaveAsync(message, sessionSelector, cancellationToken);
            if(album == null) {
                var reply = await DeliverAsync(sessionSelector, RequesterOf(message), batch.Paths, batch.Caption, batch.Failures, cancellationToken);
                return reply.Length == 0 ? null : reply;
            }

            lock(_sync) {
                album.Batches.Add(batch);
            }

            return null;
        } finally {
            if(album != null) {
                LeaveAlbum(album);
            }
        }
    }

    private async Task<AttachmentBatch> SaveAsync(InboundChatMessage message, string sessionSelector, CancellationToken cancellationToken) {
        var batch = new AttachmentBatch(message.MessageId, OrderOf(message), message.Text?.Trim());
        var session = await FindSessionAsync(sessionSelector, cancellationToken);
        if(session == null) {
            batch.Failures.Add("No encuentro abierta la sesión de este tema: no guardé el archivo.");
            return batch;
        }

        if(!session.Writable) {
            batch.Failures.Add($"La sesión {session.DisplayName} es de solo lectura: no le guardé el archivo.");
            return batch;
        }

        var downloader = _downloaders.FirstOrDefault(d => d.Channel == message.Channel);
        if(downloader == null) {
            batch.Failures.Add("No puedo bajar archivos de este canal.");
            return batch;
        }

        var folder = InboxFolderFor(session);
        foreach(var attachment in message.Attachments) {
            var label = Label(attachment);
            try {
                if(attachment.SizeBytes > MaxDownloadBytes) {
                    throw new ChatAttachmentTooLargeException(attachment.SizeBytes, MaxDownloadBytes);
                }

                var media = await downloader.DownloadAsync(attachment, cancellationToken);
                if(media.Content.LongLength > MaxDownloadBytes) {
                    throw new ChatAttachmentTooLargeException(media.Content.LongLength, MaxDownloadBytes);
                }

                batch.Paths.Add(await WriteAsync(folder, media.FileName ?? attachment.FileName, attachment.MimeType, media.Content, cancellationToken));
            } catch(ChatAttachmentTooLargeException ex) {
                var weight = ex.SizeBytes is { } size ? $"pesa {FormatMegabytes(size)}" : "pesa demasiado";
                batch.Failures.Add($"{Capitalize(label)} {weight} y Telegram solo me deja bajar hasta {ex.MaxBytes / (1024 * 1024)} MB: no se lo envié al agente.");
            } catch(Exception ex) when(ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested) {
                _logger.LogWarning(ex, "No se pudo bajar o guardar un adjunto para la sesión {Session}.", sessionSelector);
                batch.Failures.Add($"No pude bajar {label}: intenta de nuevo.");
            }
        }

        return batch;
    }

    private async Task<HerdrSession?> FindSessionAsync(string sessionSelector, CancellationToken cancellationToken) {
        try {
            using var scope = _scopeFactory.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IHerdrSessionManager>().FindAsync(sessionSelector, cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning("No se pudo buscar la sesión {Session} para guardar un adjunto: {Error}", sessionSelector, ex.Message);
            return null;
        }
    }

    private string InboxFolderFor(HerdrSession session) {
        return SessionInbox(session.Agent.Cwd)
            ?? Path.Combine(FallbackRoot, SessionFilePaths.SafeFileName(session.Agent.TerminalId.Length > 0 ? session.Agent.TerminalId : session.Agent.PaneId, "sesion"));
    }

    /// <summary>La bandeja dentro de la carpeta de la sesión, o null si esa carpeta no está (ya resuelta, sin enlaces) dentro de la permitida.</summary>
    private string? SessionInbox(string cwd) {
        var allowedRoot = _options.CurrentValue.AllowedRootPath;
        if(string.IsNullOrWhiteSpace(cwd) || string.IsNullOrWhiteSpace(allowedRoot) || !Directory.Exists(cwd)) {
            return null;
        }

        var realCwd = SessionFilePaths.ResolveReal(cwd);
        var realRoot = SessionFilePaths.ResolveReal(allowedRoot);
        var realAppFolder = SessionFilePaths.ResolveReal(Path.Combine(cwd, AppFolder));
        if(realCwd == null || realRoot == null || realAppFolder == null
            || !SessionFilePaths.IsUnder(realCwd, realRoot) || !SessionFilePaths.IsUnder(realAppFolder, realCwd)) {
            return null;
        }

        try {
            var inbox = Directory.CreateDirectory(Path.Combine(realAppFolder, InboxFolder)).FullName;
            var realInbox = SessionFilePaths.ResolveReal(inbox);
            if(realInbox == null || !SessionFilePaths.IsUnder(realInbox, realCwd)) {
                return null;
            }

            return realInbox;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            _logger.LogWarning("No se pudo preparar la bandeja de adjuntos en {Folder}: {Error}", cwd, ex.Message);
            return null;
        }
    }

    private async Task<string> WriteAsync(string folder, string? name, string mimeType, byte[] content, CancellationToken cancellationToken) {
        Directory.CreateDirectory(folder);
        var safeName = SessionFilePaths.SafeFileName(name, "archivo");
        if(Path.GetExtension(safeName).Length == 0) {
            safeName += ExtensionFor(mimeType);
        }

        var stamp = _timeProvider.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var stem = Path.GetFileNameWithoutExtension(safeName);
        var extension = Path.GetExtension(safeName);
        for(var attempt = 1; attempt <= MaxNameAttempts; attempt++) {
            var candidate = Path.Combine(folder, attempt == 1 ? $"{stamp}-{safeName}" : $"{stamp}-{stem}-{attempt}{extension}");
            FileStream stream;
            try {
                stream = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            } catch(IOException) when(File.Exists(candidate)) {
                continue;
            }

            try {
                await using(stream) {
                    await stream.WriteAsync(content, cancellationToken);
                }

                return candidate;
            } catch {
                File.Delete(candidate);
                throw;
            }
        }

        throw new IOException($"No hay un nombre libre para {safeName} en {folder}.");
    }

    private async Task<string> DeliverAsync(
        string sessionSelector,
        HerdrRequester requester,
        IReadOnlyList<string> paths,
        string? caption,
        IReadOnlyList<string> failures,
        CancellationToken cancellationToken) {
        var lines = new List<string>();
        if(paths.Count > 0) {
            try {
                var ticket = await _coordinator.DelegateDirectAsync(sessionSelector, BuildPrompt(caption, paths), requester, cancellationToken);
                if(!await ReactAsync(requester, ticket.Queued ? ChatReactionEmojis.Queued : ChatReactionEmojis.Seen, cancellationToken)) {
                    lines.Add(Acknowledge(ticket, paths.Count));
                }
            } catch(InvalidOperationException ex) {
                lines.Add($"⚠️ {ex.Message}");
            }
        }

        lines.AddRange(failures.Select(failure => $"⚠️ {failure}"));
        return string.Join("\n", lines);
    }

    private async Task<bool> ReactAsync(HerdrRequester requester, string emoji, CancellationToken cancellationToken) {
        var reactions = _reactions.FirstOrDefault(r => r.Channel == requester.Channel);
        return reactions != null && requester.MessageId != null && await reactions.ReactAsync(requester.ConversationId, requester.MessageId, emoji, cancellationToken);
    }

    public static string BuildPrompt(string? caption, IReadOnlyList<string> paths) {
        var body = string.IsNullOrWhiteSpace(caption)
            ? paths.Count == 1 ? "Te envié un archivo" : "Te envié unos archivos"
            : caption.Trim();
        return paths.Count == 1
            ? $"{body}\n\nArchivo adjunto: {paths[0]}"
            : $"{body}\n\nArchivos adjuntos:\n{string.Join("\n", paths.Select(path => $"- {path}"))}";
    }

    private static string Acknowledge(HerdrDelegationTicket ticket, int files) {
        if(!ticket.Queued) {
            return files == 1 ? "📤 Enviado." : $"📤 Envié {files} archivos.";
        }

        var reason = ticket.Session.Agent.Status.Equals("blocked", StringComparison.OrdinalIgnoreCase)
            ? "está esperando un permiso: respóndelo (/si, /no) y"
            : "está ocupada:";
        var what = files == 1 ? "tu archivo" : $"tus {files} archivos";
        return $"⏳ {ticket.Session.DisplayName} {reason} le envío {what} apenas se libere.";
    }

    public Task FlushPendingAsync(ChatChannel channel, string conversationId, CancellationToken cancellationToken = default) {
        return FlushPendingAsync(ConversationKey(channel, conversationId), null, cancellationToken);
    }

    private async Task FlushPendingAsync(string conversation, string? exceptAlbumKey, CancellationToken cancellationToken) {
        var claimed = new List<PendingAlbum>();
        var others = new List<Task>();
        lock(_sync) {
            foreach(var album in _albums.Values.Where(a => a.Conversation == conversation && a.Key != exceptAlbumKey).ToList()) {
                if(album.InFlight > 0) {
                    others.Add(album.Delivered.Task);
                    continue;
                }

                Claim(album);
                claimed.Add(album);
            }

            others.AddRange(_delivering.Where(a => a.Conversation == conversation && !claimed.Contains(a)).Select(a => a.Delivered.Task));
        }

        foreach(var album in claimed) {
            await DeliverAlbumAsync(album);
        }

        await Task.WhenAll(others).WaitAsync(cancellationToken);
    }

    /// <summary>Sale de los álbumes abiertos: un archivo que llegue tarde con el mismo grupo arma uno nuevo.</summary>
    private void Claim(PendingAlbum album) {
        album.Claimed = true;
        _albums.Remove(album.Key);
        _delivering.Add(album);
    }

    private static string ConversationKey(ChatChannel channel, string conversationId) {
        return $"{channel}|{conversationId}";
    }

    private PendingAlbum JoinAlbum(string key, InboundChatMessage message, string sessionSelector) {
        PendingAlbum album;
        var started = false;
        lock(_sync) {
            if(!_albums.TryGetValue(key, out album!)) {
                album = new PendingAlbum(key, ConversationKey(message.Channel, message.ConversationId), sessionSelector, RequesterOf(message));
                _albums[key] = album;
                started = true;
            }

            album.InFlight++;
            album.LastActivity = _timeProvider.GetUtcNow();
        }

        if(started) {
            _ = RunAlbumAsync(album);
        }

        return album;
    }

    private void LeaveAlbum(PendingAlbum album) {
        lock(_sync) {
            album.InFlight--;
            album.LastActivity = _timeProvider.GetUtcNow();
        }
    }

    private async Task RunAlbumAsync(PendingAlbum album) {
        try {
            while(true) {
                TimeSpan wait;
                lock(_sync) {
                    if(album.Claimed) {
                        return;
                    }

                    var quiet = _timeProvider.GetUtcNow() - album.LastActivity;
                    if(album.InFlight == 0 && quiet >= AlbumWindow) {
                        Claim(album);
                        break;
                    }

                    wait = album.InFlight > 0 || quiet < TimeSpan.Zero ? AlbumWindow : AlbumWindow - quiet;
                }

                await Task.Delay(wait, _timeProvider);
            }

            await DeliverAlbumAsync(album);
        } catch(Exception ex) {
            _logger.LogError(ex, "No se pudo esperar el álbum de adjuntos para la sesión {Session}.", album.Selector);
        }
    }

    private async Task DeliverAlbumAsync(PendingAlbum album) {
        try {
            await FlushAlbumAsync(album);
        } catch(Exception ex) {
            _logger.LogError(ex, "No se pudo entregar el álbum de adjuntos para la sesión {Session}.", album.Selector);
        } finally {
            lock(_sync) {
                _delivering.Remove(album);
            }

            album.Delivered.TrySetResult();
        }
    }

    private async Task FlushAlbumAsync(PendingAlbum album) {
        List<AttachmentBatch> batches;
        lock(_sync) {
            batches = album.Batches.OrderBy(b => b.Order).ToList();
        }

        if(batches.Count == 0) {
            return;
        }

        var caption = string.Join("\n\n", batches.Select(b => b.Caption).Where(c => !string.IsNullOrWhiteSpace(c)));
        var requester = album.Requester with { MessageId = batches[0].MessageId };
        var reply = await DeliverAsync(
            album.Selector,
            requester,
            batches.SelectMany(b => b.Paths).ToList(),
            caption,
            batches.SelectMany(b => b.Failures).Distinct().ToList(),
            CancellationToken.None);

        var client = _outboundClients.FirstOrDefault(c => c.Channel == album.Requester.Channel);
        if(client == null || reply.Length == 0) {
            return;
        }

        try {
            await client.SendTextAsync(new OutboundChatMessage {
                Channel = album.Requester.Channel,
                ConversationId = album.Requester.ConversationId,
                ReplyToMessageId = batches[0].MessageId,
                Text = reply
            });
        } catch(Exception ex) {
            _logger.LogWarning("No se pudo responder el álbum de adjuntos de la sesión {Session}: {Error}", album.Selector, ex.Message);
        }
    }

    private static HerdrRequester RequesterOf(InboundChatMessage message) {
        return new HerdrRequester(message.Channel, message.ConversationId, message.Sender.Id, message.MessageId);
    }

    private static long OrderOf(InboundChatMessage message) {
        return long.TryParse(message.MessageId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : long.MaxValue;
    }

    private static string Label(ChatAttachment attachment) {
        if(!string.IsNullOrWhiteSpace(attachment.FileName) && attachment.FileName is not ("voice.ogg" or "video_note.mp4")) {
            return $"«{SessionFilePaths.SafeFileName(attachment.FileName, "archivo")}»";
        }

        var mime = attachment.MimeType ?? string.Empty;
        return mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase) ? "la foto"
            : mime.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) ? "el audio"
            : mime.StartsWith("video/", StringComparison.OrdinalIgnoreCase) ? "el video"
            : "el archivo";
    }

    private static string ExtensionFor(string? mimeType) {
        return (mimeType ?? string.Empty).ToLowerInvariant() switch {
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            "application/pdf" => ".pdf",
            "audio/ogg" => ".ogg",
            "audio/mpeg" => ".mp3",
            "video/mp4" => ".mp4",
            _ => string.Empty
        };
    }

    private static string FormatMegabytes(long bytes) {
        return $"{(bytes / (1024d * 1024d)).ToString("0.0", CultureInfo.GetCultureInfo("es-CL"))} MB";
    }

    private static string Capitalize(string text) {
        return text.Length == 0 || text[0] == '«' ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }

    private sealed class AttachmentBatch(string messageId, long order, string? caption) {
        public string MessageId { get; } = messageId;
        public long Order { get; } = order;
        public string? Caption { get; } = caption;
        public List<string> Paths { get; } = [];
        public List<string> Failures { get; } = [];
    }

    private sealed class PendingAlbum(string key, string conversation, string selector, HerdrRequester requester) {
        public string Key { get; } = key;
        public string Conversation { get; } = conversation;
        public string Selector { get; } = selector;
        public HerdrRequester Requester { get; } = requester;
        public List<AttachmentBatch> Batches { get; } = [];
        public int InFlight { get; set; }
        public DateTimeOffset LastActivity { get; set; }
        public bool Claimed { get; set; }
        public TaskCompletionSource Delivered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
