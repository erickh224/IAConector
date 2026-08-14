using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;

namespace IAConector.Domain.Tools;
public static class EntityUtils {
    public static (string TableName, string Schema) GetTableInfo<T>() {
        var type = typeof(T);
        var tableAttribute = type.GetCustomAttribute<TableAttribute>();
        if(tableAttribute == null) {
            throw new InvalidOperationException($"The entity {type.Name} requires the Table attribute.");
        }

        var tableName = tableAttribute.Name;
        var schema = tableAttribute.Schema ?? "api";

        return (tableName, schema);
    }

    public static void AssignNewGuidIfEmpty<T>(T entity) where T : class {
        if(entity is null) return;
        var keyProperties = entity.GetType().GetProperties()
            .Where(prop => Attribute.IsDefined(prop, typeof(KeyAttribute)));

        foreach(var keyProperty in keyProperties) {
            if(keyProperty.PropertyType == typeof(Guid)) {
                var currentValue = (Guid)(keyProperty.GetValue(entity) ?? Guid.Empty);
                if(currentValue == Guid.Empty) {
                    keyProperty.SetValue(entity, Guid.NewGuid());
                }
            }
        }
    }
}