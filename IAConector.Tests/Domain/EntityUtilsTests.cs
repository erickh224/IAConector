using AwesomeAssertions;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;

namespace IAConector.Tests.Domain;

public class EntityUtilsTests {

    [Fact]
    public void GetTableName_ReturnsTableFromAttribute() {
        EntityUtils.GetTableName<ChatIdentity>().Should().Be("chat_identities");
    }

    [Fact]
    public void GetTableName_WithoutTableAttribute_ThrowsInvalidOperationException() {
        var act = () => EntityUtils.GetTableName<EntityWithoutTable>();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*EntityWithoutTable*Table attribute*");
    }

    [Fact]
    public void AssignNewGuidIfEmpty_WhenGuidKeyIsEmpty_AssignsNewGuid() {
        var entity = new EntityWithGuidKey { Id = Guid.Empty };

        EntityUtils.AssignNewGuidIfEmpty(entity);

        entity.Id.Should().NotBe(Guid.Empty);
    }

    [Fact]
    public void AssignNewGuidIfEmpty_WhenGuidKeyAlreadySet_KeepsExistingValue() {
        var existingId = Guid.NewGuid();
        var entity = new EntityWithGuidKey { Id = existingId };

        EntityUtils.AssignNewGuidIfEmpty(entity);

        entity.Id.Should().Be(existingId);
    }

    private class EntityWithoutTable {
        public int Id { get; set; }
    }

    private class EntityWithGuidKey {
        [System.ComponentModel.DataAnnotations.Key]
        public Guid Id { get; set; }
    }
}