namespace IAConector.Domain.Models.Auditing;

public interface IModificationAudited : IHasModificationTime {
    int? LastModifiedUserId { get; set; }
}
