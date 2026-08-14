namespace IAConector.Domain.Models.Auditing;

public interface IHasCreationTime {
    DateTime CreatedAt { get; set; }
}
