using IAConector.Application.Services.ResponseEnrichment;

namespace IAConector.Application.Modules.Users.Dtos;

public class UserDto : IEnrichWithLocalDates {
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string Email { get; set; } = null!;

    [LocalizableDate] public DateTime CreatedAt { get; set; }
    [LocalizableDate] public DateTime? UpdatedAt { get; set; }
}
