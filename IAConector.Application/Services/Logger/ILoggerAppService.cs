namespace IAConector.Application.Services.Logger;

public interface ILoggerAppService {
    Task WriteExceptionOnTable(Exception valEx, string valEntityName);
    Task WriteExceptionOnTable(string valTitle, string valMessage, string valEntityName);

}