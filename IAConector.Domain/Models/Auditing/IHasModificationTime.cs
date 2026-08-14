namespace IAConector.Domain.Models.Auditing;

public interface IHasModificationTime {
    DateTime? UpdatedAt { get; set; }
}
