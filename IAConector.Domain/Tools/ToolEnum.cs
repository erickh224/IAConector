using System.ComponentModel;
using System.Reflection;

namespace IAConector.Domain.Tools;

public static class EnumHelper {
    public static string GetDescription<TEnum>(TEnum value) where TEnum : Enum {
        FieldInfo? fieldInfo = value.GetType().GetField(value.ToString());
        if(fieldInfo != null) {
            if(Attribute.GetCustomAttribute(fieldInfo, typeof(DescriptionAttribute)) is DescriptionAttribute descriptionAttribute) {
                return descriptionAttribute.Description;
            }
        }
        return value.ToString();
    }
}