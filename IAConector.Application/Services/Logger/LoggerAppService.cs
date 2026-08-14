using IAConector.Domain.Models;
using Maxxa.Shared.Abstractions.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace IAConector.Application.Services.Logger;

public class LoggerAppService : ILoggerAppService {

    private readonly IUnitOfWork _unitOfWork;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public IConfiguration Configuration { get; }

    public LoggerAppService(IConfiguration valConfiguration, IUnitOfWork valUnitOfWork, IHttpContextAccessor httpContextAccessor) {
        Configuration = valConfiguration;
        _unitOfWork = valUnitOfWork;
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task WriteExceptionOnTable(Exception valEx, string valEntityName) {
        var vFecha = DateTime.Now;
        var vMessage = !string.IsNullOrEmpty(valEx.Message) ? valEx.Message : string.Empty;
        var vInnerException = valEx.InnerException != null ? valEx.InnerException.ToString() : string.Empty;
        var vStackTrace = valEx.StackTrace != null ? valEx.StackTrace.ToString() : string.Empty;
        var vSource = valEx.Source != null ? valEx.Source.ToString() : string.Empty;
        var traceIdentifier = _httpContextAccessor.HttpContext?.TraceIdentifier;
        var vRecord = new DataLog() {
            TraceIdentifier = traceIdentifier,
            DateOccurrence = vFecha,
            Entity = valEntityName,
            Title = "Excepción",
            Message = vMessage,
            InnerException = vInnerException,
            StackTrace = vStackTrace,
            Source = vSource
        };
        await _unitOfWork.Repository<DataLog>().AddAsync(vRecord);
    }

    public async Task WriteExceptionOnTable(string valTitle, string valMessage, string valEntityName) {
        var vFecha = DateTime.Now;
        var traceIdentifier = _httpContextAccessor.HttpContext?.TraceIdentifier;
        var vRecord = new DataLog() {
            TraceIdentifier = traceIdentifier,
            DateOccurrence = vFecha,
            Entity = valEntityName,
            Title = valTitle,
            Message = valMessage
        };
        await _unitOfWork.Repository<DataLog>().AddAsync(vRecord);
    }
}