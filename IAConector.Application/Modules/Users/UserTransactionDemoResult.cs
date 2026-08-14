using IAConector.Domain.Models;

namespace IAConector.Application.Modules.Users;

public class UserTransactionDemoResult {
    public string Message { get; set; } = null!;
    public List<User> Users { get; set; } = new();
    public DataLog DataLog { get; set; } = null!;
}
