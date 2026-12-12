using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Modules.Pairing;
using IAConector.Application.Options;
using IAConector.Domain.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.LocalAdmin;

public sealed class LocalAdminRequestHandler : ILocalControlHandler {

    public const int MaxListed = AccessAdministrationManager.MaxListed;

    private const string _resetHint = "Si lo olvidaste, el dueño del PC puede borrarlo con «iaconector admin pin --reset».";

    private readonly AdminPinFile _pin;
    private readonly AdminSessions _sessions;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PairingCoordinator _pairing;
    private readonly bool _startedWithOwners;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<LocalAdminRequestHandler> _logger;

    public LocalAdminRequestHandler(AdminPinFile pin, AdminSessions sessions, IServiceScopeFactory scopeFactory, PairingCoordinator pairing, IOptions<ChatAccessOptions> access, TimeProvider timeProvider, ILogger<LocalAdminRequestHandler> logger) {
        _pin = pin;
        _sessions = sessions;
        _scopeFactory = scopeFactory;
        _pairing = pairing;
        _startedWithOwners = access.Value.Owners.Any(owner => !string.IsNullOrWhiteSpace(owner.Channel) && !string.IsNullOrWhiteSpace(owner.ExternalUserId));
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<LocalControlResponse> HandleAsync(LocalControlRequest request, CancellationToken cancellationToken = default) {
        if(request.V != LocalControlProtocol.Version) {
            return LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.UnsupportedVersion,
                $"Este bot habla la versión {LocalControlProtocol.Version} del protocolo y el pedido llegó con la {request.V}. Actualiza el programa que se conecta.");
        }

        return request.Op switch {
            LocalControlOperations.Ping => LocalControlResponse.Success(request.Id),
            LocalControlOperations.Status => await StatusAsync(request, cancellationToken),
            LocalControlOperations.PinStatus => PinStatus(request),
            LocalControlOperations.PinSet => SetPin(request),
            LocalControlOperations.PinVerify => VerifyPin(request),
            LocalControlOperations.PinChange => ChangePin(request),
            LocalControlOperations.SessionEnd => EndSession(request),
            LocalControlOperations.PeopleList or LocalControlOperations.PeoplePending
                or LocalControlOperations.AccessApprove or LocalControlOperations.AccessRole
                or LocalControlOperations.AccessBlock or LocalControlOperations.AccessUnblock => await AdministerAsync(request, cancellationToken),
            LocalControlOperations.PairingStart or LocalControlOperations.PairingStatus or LocalControlOperations.PairingCancel => await PairAsync(request, cancellationToken),
            null or "" => LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.BadRequest, "Falta la operación («op»)."),
            _ => LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.UnknownOperation, $"No conozco la operación «{Shorten(request.Op)}».")
        };
    }

    private async Task<LocalControlResponse> StatusAsync(LocalControlRequest request, CancellationToken cancellationToken) {
        using var scope = _scopeFactory.CreateScope();
        var status = await scope.ServiceProvider.GetRequiredService<IBotStatusManager>().GetAsync(cancellationToken);
        return new LocalControlResponse { Id = request.Id, Ok = true, Status = status };
    }

    private LocalControlResponse PinStatus(LocalControlRequest request) {
        var state = CurrentPinState();
        if(!state.Readable) {
            return Unreadable(request);
        }

        return new LocalControlResponse { Id = request.Id, Ok = true, Pin = new PinStateInfo(state.Configured, state.LockedUntil) };
    }

    private LocalControlResponse SetPin(LocalControlRequest request) {
        var check = _pin.Set(request.Pin);
        if(check.Kind != PinCheckKind.Ok) {
            return PinFailure(request, check);
        }

        _sessions.DropOtherThan(check.Stamp);
        _logger.LogInformation("PIN de administración local creado.");
        return Opened(request, check.Stamp!);
    }

    private LocalControlResponse VerifyPin(LocalControlRequest request) {
        var check = _pin.Verify(request.Pin);
        if(check.Kind != PinCheckKind.Ok) {
            LogFailedCheck(check);
            return PinFailure(request, check);
        }

        return Opened(request, check.Stamp!);
    }

    private LocalControlResponse ChangePin(LocalControlRequest request) {
        if(!AdminPinFile.IsValidPin(request.NewPin)) {
            return LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.PinInvalid, InvalidPinMessage("nuevo "));
        }

        var check = _pin.Change(request.Pin, request.NewPin);
        if(check.Kind != PinCheckKind.Ok) {
            LogFailedCheck(check);
            return PinFailure(request, check);
        }

        var closed = _sessions.DropOtherThan(check.Stamp);
        _logger.LogInformation("PIN de administración local cambiado; cerré {Sessions} sesiones abiertas con el anterior.", closed);
        return Opened(request, check.Stamp!);
    }

    private LocalControlResponse EndSession(LocalControlRequest request) {
        _sessions.End(request.Token);
        return LocalControlResponse.Success(request.Id);
    }

    private async Task<LocalControlResponse> AdministerAsync(LocalControlRequest request, CancellationToken cancellationToken) {
        var state = CurrentPinState();
        if(!state.Readable) {
            return Unreadable(request);
        }

        if(!state.Configured) {
            return LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.PinNotSet, "Todavía no hay PIN de administración: créalo primero.");
        }

        if(!_sessions.Validate(request.Token, state.Stamp)) {
            _logger.LogDebug("Pedido de administración local sin sesión válida: {Operation}.", request.Op);
            return LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.Unauthorized, "La sesión no existe o venció: ingresa el PIN otra vez.");
        }

        using var scope = _scopeFactory.CreateScope();
        var administration = scope.ServiceProvider.GetRequiredService<IAccessAdministrationManager>();
        if(request.Op is LocalControlOperations.PeopleList or LocalControlOperations.PeoplePending) {
            var people = await administration.ListAsync(request.Op == LocalControlOperations.PeoplePending, MaxListed, cancellationToken);
            return new LocalControlResponse { Id = request.Id, Ok = true, People = people.Select(ToInfo).ToList() };
        }

        if(request.PersonId is not { } personId) {
            return LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.BadRequest, "Falta «person_id»: el id de la persona.");
        }

        var operation = request.Op switch {
            LocalControlOperations.AccessApprove => AccessOperation.Approve,
            LocalControlOperations.AccessRole => AccessOperation.ChangeRole,
            LocalControlOperations.AccessBlock => AccessOperation.Block,
            _ => AccessOperation.Unblock
        };
        var role = operation == AccessOperation.Approve ? request.Role ?? ChatRoles.Reader : request.Role;
        var change = await administration.ApplyAsync(new AccessCommand(personId, operation, role), AccessActor.LocalAdmin, cancellationToken);
        return ToResponse(request, operation, change);
    }

    private async Task<LocalControlResponse> PairAsync(LocalControlRequest request, CancellationToken cancellationToken) {
        var state = CurrentPinState();
        if(!state.Readable) {
            return Unreadable(request);
        }

        if(state.Configured) {
            if(!_sessions.Validate(request.Token, state.Stamp)) {
                return LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.Unauthorized, "La sesión no existe o venció: ingresa el PIN otra vez.");
            }
        } else if(_startedWithOwners || (request.Op == LocalControlOperations.PairingStart && _pairing.OwnerPaired)) {
            return LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.PinNotSet, "Este bot ya tiene owners: crea un PIN de administración antes de vincular algo más.");
        }

        if(request.Op == LocalControlOperations.PairingStart) {
            if(!PairingCoordinator.IsKind(request.Kind)) {
                return LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.BadRequest, $"Falta «kind»: «{PairingKinds.Owner}» o «{PairingKinds.Group}».");
            }

            var started = await _pairing.StartAsync(request.Kind!, cancellationToken);
            return started.Pairing is { } pairing
                ? new LocalControlResponse { Id = request.Id, Ok = true, Pairing = pairing }
                : LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.PairingUnavailable, started.Problem!);
        }

        var found = request.Op == LocalControlOperations.PairingStatus
            ? await _pairing.StatusAsync(request.PairingId, cancellationToken)
            : await _pairing.CancelAsync(request.PairingId, cancellationToken);
        return found is { } info
            ? new LocalControlResponse { Id = request.Id, Ok = true, Pairing = info }
            : LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.NotFound, "Esa vinculación ya no existe: empieza una nueva.");
    }

    private static LocalControlResponse ToResponse(LocalControlRequest request, AccessOperation operation, AccessChange change) {
        var person = change.Person is { } changed ? ToInfo(changed) : null;
        var (code, message) = change.Outcome switch {
            AccessChangeOutcome.Changed => (null, null),
            AccessChangeOutcome.NotFound => (LocalControlErrorCodes.NotFound, "No encontré a esa persona: puede que la retención la haya borrado."),
            AccessChangeOutcome.Protected => (LocalControlErrorCodes.Protected, "Los owners de la configuración no se cambian desde aquí."),
            AccessChangeOutcome.InvalidRole => (LocalControlErrorCodes.InvalidRole, "Rol inválido: usa «reader» (lector) u «operator» (operador)."),
            AccessChangeOutcome.Unchanged => (LocalControlErrorCodes.Unchanged, "No hubo cambios: ya estaba así."),
            _ => (LocalControlErrorCodes.InvalidState, InvalidStateMessage(operation))
        };
        if(code == null) {
            return new LocalControlResponse { Id = request.Id, Ok = true, Person = person };
        }

        return new LocalControlResponse { Id = request.Id, Ok = false, Error = new LocalControlError(code, message!), Person = person };
    }

    private static string InvalidStateMessage(AccessOperation operation) {
        return operation switch {
            AccessOperation.Approve => "Solo se aprueban solicitudes pendientes. Para alguien activo usa «rol»; para alguien bloqueado, «desbloquear».",
            AccessOperation.ChangeRole => "Solo se cambia el rol de alguien activo. Una solicitud pendiente se aprueba con «aprobar».",
            _ => "Esa persona no está bloqueada."
        };
    }

    private AdminPinState CurrentPinState() {
        var state = _pin.State();
        var closed = _sessions.DropOtherThan(state.Stamp);
        if(closed > 0) {
            _logger.LogWarning("El PIN de administración local cambió o se borró fuera del bot: cerré {Sessions} sesiones abiertas.", closed);
        }

        return state;
    }

    private LocalControlResponse Opened(LocalControlRequest request, string stamp) {
        return new LocalControlResponse { Id = request.Id, Ok = true, Session = _sessions.Open(stamp) };
    }

    private LocalControlResponse PinFailure(LocalControlRequest request, PinCheck check) {
        return check.Kind switch {
            PinCheckKind.NotSet => LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.PinNotSet, "Todavía no hay PIN de administración: créalo primero."),
            PinCheckKind.AlreadySet => LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.PinAlreadySet, "Ya hay un PIN de administración: para cambiarlo necesitas el actual. " + _resetHint),
            PinCheckKind.Invalid => LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.PinInvalid, InvalidPinMessage(string.Empty)),
            PinCheckKind.Wrong => LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.PinWrong,
                $"PIN incorrecto. Te quedan {check.AttemptsLeft} intentos antes de una pausa.", attemptsLeft: check.AttemptsLeft),
            PinCheckKind.Locked => Locked(request, check.LockedUntil!.Value),
            _ => Unreadable(request)
        };
    }

    private LocalControlResponse Locked(LocalControlRequest request, DateTimeOffset until) {
        var seconds = (int)Math.Ceiling(Math.Max(1, (until - _timeProvider.GetUtcNow()).TotalSeconds));
        return LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.PinLocked,
            $"Demasiados intentos fallidos: espera {DescribeWait(seconds)} antes de probar otra vez. " + _resetHint, retryAfterSeconds: seconds);
    }

    private static LocalControlResponse Unreadable(LocalControlRequest request) {
        return LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.PinUnreadable, "No pude leer el archivo del PIN de administración. " + _resetHint);
    }

    private void LogFailedCheck(PinCheck check) {
        if(check.Kind == PinCheckKind.Wrong) {
            _logger.LogWarning("PIN de administración local incorrecto; quedan {Attempts} intentos antes de la pausa.", check.AttemptsLeft);
        } else if(check.Kind == PinCheckKind.Locked) {
            _logger.LogWarning("PIN de administración local en pausa hasta {Until} por intentos fallidos.", check.LockedUntil);
        }
    }

    private static string InvalidPinMessage(string which) {
        return $"El PIN {which}debe tener entre {AdminPinFile.MinPinLength} y {AdminPinFile.MaxPinLength} dígitos, solo números.";
    }

    private static string DescribeWait(int seconds) {
        return seconds < 120 ? $"{seconds} s" : seconds < 7200 ? $"{(int)Math.Ceiling(seconds / 60.0)} min" : $"{(int)Math.Ceiling(seconds / 3600.0)} h";
    }

    private static string Shorten(string value) {
        return value.Length <= 40 ? value : value[..39] + "…";
    }

    private static AccessPersonInfo ToInfo(AccessPerson person) {
        return new AccessPersonInfo(person.Id, person.DisplayName, person.Username, person.Channel, person.ExternalUserId, person.Role, person.State, person.LastSeenAt, person.IsOwner);
    }
}
