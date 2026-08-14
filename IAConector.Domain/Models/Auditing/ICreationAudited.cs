namespace IAConector.Domain.Models.Auditing;

public interface ICreationAudited : IHasCreationTime {
    int? CreatorUserId { get; set; }
}
