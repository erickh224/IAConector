namespace IAConector.Application.Modules.Users.Dtos;

public class UserTransactionDemoResultDto {
    public string Message { get; set; } = null!;
    public List<UserDto> Users { get; set; } = new();
    public DataLogSummaryDto DataLog { get; set; } = null!;
}

public class DataLogSummaryDto {
    public Guid Id { get; set; }
    public string? Title { get; set; }
    public string Entity { get; set; } = null!;
}
