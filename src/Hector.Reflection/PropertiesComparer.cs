using FastMember;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Hector.Reflection
{
    public static class PropertiesComparer
    {
        public static bool CompareProperties<T, R>(T x, R y, string[]? orderedProperties = null, bool useUnderlyingTypeForNullables = true)
        {
            if (x is null && y is null)
            {
                return true;
            }

            if (x is null || y is null)
            {
                return false;
            }

            Type xType = x.GetType();
            Type yType = y.GetType();

            IEnumerable<string>? properties = orderedProperties.ToNullIfEmpty();

            // The members of a simple value don't expose the value itself (an int has none, a decimal only its scale)
            if (properties is null && (IsSimpleValue(xType) || IsSimpleValue(yType)))
            {
                return x.Equals(y);
            }

            Dictionary<string, (Type Type, Func<object?> Read)> xMembers = GetMembers(x, typeof(T));
            Dictionary<string, (Type Type, Func<object?> Read)> yMembers = GetMembers(y, typeof(R));

            if (properties is null)
            {
                if (!xMembers.Keys.ToHashSet().SetEquals(yMembers.Keys))
                {
                    return false;
                }

                properties = xMembers.Keys.ToArray();
            }
            else
            {
                foreach (string property in properties)
                {
                    if (!xMembers.ContainsKey(property))
                    {
                        throw new ArgumentException($"Property '{property}' not found on type {xType.FullName}", nameof(orderedProperties));
                    }

                    if (!yMembers.ContainsKey(property))
                    {
                        throw new ArgumentException($"Property '{property}' not found on type {yType.FullName}", nameof(orderedProperties));
                    }
                }
            }

            foreach (string property in properties)
            {
                (Type Type, Func<object?> Read) xMember = xMembers[property];
                (Type Type, Func<object?> Read) yMember = yMembers[property];

                Type xMemberType = useUnderlyingTypeForNullables ? Nullable.GetUnderlyingType(xMember.Type) ?? xMember.Type : xMember.Type;
                Type yMemberType = useUnderlyingTypeForNullables ? Nullable.GetUnderlyingType(yMember.Type) ?? yMember.Type : yMember.Type;

                if (xMemberType != yMemberType)
                {
                    return false;
                }

                object? xValue = xMember.Read();
                object? yValue = yMember.Read();

                if (xValue is null && yValue is null)
                {
                    continue;
                }
                else if (xValue is null || yValue is null)
                {
                    return false;
                }

                if (!xValue.Equals(yValue))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsSimpleValue(Type type) =>
            type.IsSimpleType() || type == typeof(Guid);

        private static Dictionary<string, (Type Type, Func<object?> Read)> GetMembers(object item, Type declaredType)
        {
            Type runtimeType = item.GetType();
            TypeAccessor accessor = TypeAccessor.Create(runtimeType);

            Dictionary<string, (Type Type, Func<object?> Read)> members =
                accessor
                    .GetVisibleMemberList(runtimeType)
                    .ToDictionary(x => x.Name, x => (Type: x.Type, Read: new Func<object?>(() => accessor[item, x.Name])));

            // An explicitly implemented interface property is not visible on the runtime type, so the readable properties of a declared interface are added; the runtime type's members win on the same name
            if (declaredType.IsInterface)
            {
                foreach (PropertyInfo property in declaredType.GetHierarchicalOrderedPropertyList())
                {
                    if (property.CanRead)
                    {
                        members.TryAdd(property.Name, (Type: property.PropertyType, Read: new Func<object?>(() => property.GetValue(item))));
                    }
                }
            }

            return members;
        }
    }
}
