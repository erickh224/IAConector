using IAConector.Abstractions.LocalControl;
using IAConector.Infra.LocalControl;

namespace IAConector.Desktop.Services;

public enum AccessAction {
    Approve,
    ChangeRole,
    Block,
    Unblock
}

public static class ChannelErrorCodes {
    public const string BotUnavailable = "bot_unavailable";
    public const string ChannelBroken = "channel_broken";
}

public sealed record ChannelResult<T>(T? Value, LocalControlError? Error) where T : class {
    public bool Ok => Error == null && Value != null;

    public bool BotUnavailable => Error?.Code == ChannelErrorCodes.BotUnavailable;

    public static ChannelResult<T> Success(T value) {
        return new ChannelResult<T>(value, null);
    }

    public static ChannelResult<T> Failure(LocalControlError error) {
        return new ChannelResult<T>(null, error);
    }
}

public interface IBotChannel {
    Task<ChannelResult<BotStatusInfo>> GetStatusAsync(CancellationToken cancellationToken = default);

    Task<ChannelResult<PinStateInfo>> GetPinStateAsync(CancellationToken cancellationToken = default);

    Task<ChannelResult<AdminSessionInfo>> CreatePinAsync(string pin, CancellationToken cancellationToken = default);

    Task<ChannelResult<AdminSessionInfo>> UnlockAsync(string pin, CancellationToken cancellationToken = default);

    Task EndSessionAsync(string token, CancellationToken cancellationToken = default);

    Task<ChannelResult<IReadOnlyList<AccessPersonInfo>>> ListPeopleAsync(string token, CancellationToken cancellationToken = default);

    Task<ChannelResult<AccessPersonInfo>> ChangeAccessAsync(string token, AccessAction change, Guid personId, string? role, CancellationToken cancellationToken = default);

    Task<ChannelResult<PairingInfo>> StartPairingAsync(string? token, string kind, CancellationToken cancellationToken = default);

    Task<ChannelResult<PairingInfo>> GetPairingAsync(string? token, string pairingId, CancellationToken cancellationToken = default);

    Task<ChannelResult<PairingInfo>> CancelPairingAsync(string? token, string pairingId, CancellationToken cancellationToken = default);
}

internal sealed class LocalControlBotChannel : IBotChannel {

    private static readonly TimeSpan _connectTimeout = TimeSpan.FromSeconds(2);

    private readonly Func<LocalControlEndpoint?> _endpoint;
    private readonly Func<string?> _endpointProblem;
    private readonly Func<LocalControlEndpoint, LocalControlRequest, CancellationToken, Task<LocalControlResponse>> _exchange;

    public LocalControlBotChannel(IBotEnvironment environment) : this(() => environment.Current.Endpoint, () => environment.Current.EndpointProblem, ExchangeAsync) {
    }

    public LocalControlBotChannel(LocalControlEndpoint endpoint) : this(endpoint, ExchangeAsync) {
    }

    internal LocalControlBotChannel(LocalControlEndpoint endpoint, Func<LocalControlEndpoint, LocalControlRequest, CancellationToken, Task<LocalControlResponse>> exchange) : this(() => endpoint, () => null, exchange) {
    }

    private LocalControlBotChannel(Func<LocalControlEndpoint?> endpoint, Func<string?> endpointProblem, Func<LocalControlEndpoint, LocalControlRequest, CancellationToken, Task<LocalControlResponse>> exchange) {
        _endpoint = endpoint;
        _endpointProblem = endpointProblem;
        _exchange = exchange;
    }

    public async Task<ChannelResult<BotStatusInfo>> GetStatusAsync(CancellationToken cancellationToken = default) {
        return Pick(await SendAsync(new LocalControlRequest { Op = LocalControlOperations.Status }, cancellationToken), r => r.Status);
    }

    public async Task<ChannelResult<PinStateInfo>> GetPinStateAsync(CancellationToken cancellationToken = default) {
        return Pick(await SendAsync(new LocalControlRequest { Op = LocalControlOperations.PinStatus }, cancellationToken), r => r.Pin);
    }

    public async Task<ChannelResult<AdminSessionInfo>> CreatePinAsync(string pin, CancellationToken cancellationToken = default) {
        return Pick(await SendAsync(new LocalControlRequest { Op = LocalControlOperations.PinSet, Pin = pin }, cancellationToken), r => r.Session);
    }

    public async Task<ChannelResult<AdminSessionInfo>> UnlockAsync(string pin, CancellationToken cancellationToken = default) {
        return Pick(await SendAsync(new LocalControlRequest { Op = LocalControlOperations.PinVerify, Pin = pin }, cancellationToken), r => r.Session);
    }

    public async Task EndSessionAsync(string token, CancellationToken cancellationToken = default) {
        await SendAsync(new LocalControlRequest { Op = LocalControlOperations.SessionEnd, Token = token }, cancellationToken);
    }

    public async Task<ChannelResult<IReadOnlyList<AccessPersonInfo>>> ListPeopleAsync(string token, CancellationToken cancellationToken = default) {
        return Pick(await SendAsync(new LocalControlRequest { Op = LocalControlOperations.PeopleList, Token = token }, cancellationToken), r => r.People);
    }

    public async Task<ChannelResult<AccessPersonInfo>> ChangeAccessAsync(string token, AccessAction change, Guid personId, string? role, CancellationToken cancellationToken = default) {
        var op = change switch {
            AccessAction.Approve => LocalControlOperations.AccessApprove,
            AccessAction.ChangeRole => LocalControlOperations.AccessRole,
            AccessAction.Block => LocalControlOperations.AccessBlock,
            _ => LocalControlOperations.AccessUnblock
        };
        var request = new LocalControlRequest { Op = op, Token = token, PersonId = personId, Role = role };
        return Pick(await SendAsync(request, cancellationToken), r => r.Person);
    }

    public async Task<ChannelResult<PairingInfo>> StartPairingAsync(string? token, string kind, CancellationToken cancellationToken = default) {
        return Pick(await SendAsync(new LocalControlRequest { Op = LocalControlOperations.PairingStart, Token = token, Kind = kind }, cancellationToken), r => r.Pairing);
    }

    public async Task<ChannelResult<PairingInfo>> GetPairingAsync(string? token, string pairingId, CancellationToken cancellationToken = default) {
        return Pick(await SendAsync(new LocalControlRequest { Op = LocalControlOperations.PairingStatus, Token = token, PairingId = pairingId }, cancellationToken), r => r.Pairing);
    }

    public async Task<ChannelResult<PairingInfo>> CancelPairingAsync(string? token, string pairingId, CancellationToken cancellationToken = default) {
        return Pick(await SendAsync(new LocalControlRequest { Op = LocalControlOperations.PairingCancel, Token = token, PairingId = pairingId }, cancellationToken), r => r.Pairing);
    }

    private async Task<ChannelResult<LocalControlResponse>> SendAsync(LocalControlRequest request, CancellationToken cancellationToken) {
        if(_endpoint() is not { } endpoint) {
            return ChannelResult<LocalControlResponse>.Failure(new LocalControlError(ChannelErrorCodes.BotUnavailable,
                _endpointProblem() ?? "No sé dónde escucha el bot."));
        }

        try {
            return ChannelResult<LocalControlResponse>.Success(await _exchange(endpoint, request, cancellationToken));
        } catch(LocalControlUnavailableException ex) {
            return ChannelResult<LocalControlResponse>.Failure(new LocalControlError(ChannelErrorCodes.BotUnavailable, ex.Message));
        } catch(Exception ex) when(ex is LocalControlProtocolException or IOException) {
            return ChannelResult<LocalControlResponse>.Failure(new LocalControlError(ChannelErrorCodes.ChannelBroken, $"La conversación con el bot se cortó: {ex.Message}"));
        }
    }

    private static async Task<LocalControlResponse> ExchangeAsync(LocalControlEndpoint endpoint, LocalControlRequest request, CancellationToken cancellationToken) {
        await using var client = await LocalControlClient.ConnectAsync(endpoint, _connectTimeout, cancellationToken);
        return await client.SendAsync(request, cancellationToken);
    }

    private static ChannelResult<T> Pick<T>(ChannelResult<LocalControlResponse> sent, Func<LocalControlResponse, T?> select) where T : class {
        if(sent.Value is not { } response) {
            return ChannelResult<T>.Failure(sent.Error!);
        }

        if(!response.Ok || select(response) is not { } value) {
            return ChannelResult<T>.Failure(response.Error ?? new LocalControlError(LocalControlErrorCodes.Internal, "El bot respondió sin datos."));
        }

        return ChannelResult<T>.Success(value);
    }
}