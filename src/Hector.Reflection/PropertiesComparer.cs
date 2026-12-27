using FastMember;
using System;
using System.Collections.Generic;
using System.Linq;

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

            TypeAccessor xAccessor = TypeAccessor.Create(xType);
            TypeAccessor yAccessor = TypeAccessor.Create(yType);

            Dictionary<string, Member> xMembers =
                xAccessor
                    .GetVisibleMemberList(xType)
                    .ToDictionary(x => x.Name);

            Dictionary<string, Member> yMembers =
                yAccessor
                    .GetVisibleMemberList(yType)
                    .ToDictionary(x => x.Name);

            IEnumerable<string>? properties = orderedProperties.ToNullIfEmpty();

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
                Member xMember = xMembers[property];
                Member yMember = yMembers[property];

                Type xMemberType = useUnderlyingTypeForNullables ? Nullable.GetUnderlyingType(xMember.Type) ?? xMember.Type : xMember.Type;
                Type yMemberType = useUnderlyingTypeForNullables ? Nullable.GetUnderlyingType(yMember.Type) ?? yMember.Type : yMember.Type;

                if (xMemberType != yMemberType)
                {
                    return false;
                }

                object xValue = xAccessor[x, property];
                object yValue = yAccessor[y, property];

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
    }
}
