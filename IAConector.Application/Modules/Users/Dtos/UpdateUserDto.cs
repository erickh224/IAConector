namespace IAConector.Application.Modules.Users.Dtos;

public class UpdateUserDto {
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string Email { get; set; } = null!;
}