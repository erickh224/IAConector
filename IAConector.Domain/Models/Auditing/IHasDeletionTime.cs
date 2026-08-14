namespace IAConector.Domain.Models.Auditing;

public interface IHasDeletionTime {
    DateTime? DeletedAt { get; set; }
}
