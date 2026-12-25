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

            TypeAccessor TTypeAccessor = TypeAccessor.Create(xType);
            TypeAccessor RTypeAccessor = TypeAccessor.Create(yType);

            Dictionary<string, Member> TmemberDict =
                TTypeAccessor
                    .GetVisibleMemberList(xType)
                    .ToDictionary(x => x.Name);

            Dictionary<string, Member> RmemberDict =
                RTypeAccessor
                    .GetVisibleMemberList(yType)
                    .ToDictionary(x => x.Name);

            IEnumerable<string>? properties = orderedProperties.ToNullIfEmpty();

            if (properties is null)
            {
                if (!TmemberDict.Keys.ToHashSet().SetEquals(RmemberDict.Keys))
                {
                    return false;
                }

                properties = TmemberDict.Keys.ToArray();
            }
            else
            {
                foreach (string property in properties)
                {
                    if (!TmemberDict.ContainsKey(property))
                    {
                        throw new ArgumentException($"Property '{property}' not found on type {xType.FullName}", nameof(orderedProperties));
                    }

                    if (!RmemberDict.ContainsKey(property))
                    {
                        throw new ArgumentException($"Property '{property}' not found on type {yType.FullName}", nameof(orderedProperties));
                    }
                }
            }

            foreach (string property in properties)
            {
                Member TMember = TmemberDict[property];
                Member RMember = RmemberDict[property];

                Type tMemberType = useUnderlyingTypeForNullables ? Nullable.GetUnderlyingType(TMember.Type) ?? TMember.Type : TMember.Type;
                Type rMemberType = useUnderlyingTypeForNullables ? Nullable.GetUnderlyingType(RMember.Type) ?? RMember.Type : RMember.Type;

                if (tMemberType != rMemberType)
                {
                    return false;
                }

                object xValue = TTypeAccessor[x, property];
                object yValue = RTypeAccessor[y, property];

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
