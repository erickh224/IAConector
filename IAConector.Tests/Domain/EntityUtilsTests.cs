using FluentAssertions;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;

namespace IAConector.Tests.Domain;

public class EntityUtilsTests {

    [Fact]
    public void GetTableInfo_User_ReturnsTableAndSchemaFromAttribute() {
        var (tableName, schema) = EntityUtils.GetTableInfo<User>();

        tableName.Should().Be("users");
        schema.Should().Be("api");
    }

    [Fact]
    public void GetTableInfo_WithoutTableAttribute_ThrowsInvalidOperationException() {
        var act = () => EntityUtils.GetTableInfo<EntityWithoutTable>();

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