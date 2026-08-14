namespace IAConector.Domain.Models.Auditing;

public interface ISoftDelete {
    bool IsDeleted { get; set; }
}
