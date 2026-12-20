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

            TypeAccessor TTypeAccessor = TypeAccessor.Create(typeof(T));
            TypeAccessor RTypeAccessor = TypeAccessor.Create(typeof(R));

            Dictionary<string, Member> TmemberDict =
                TTypeAccessor
                    .GetMemberList()
                    .ToDictionary(x => x.Name);

            Dictionary<string, Member> RmemberDict =
                RTypeAccessor
                    .GetMemberList()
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
                        throw new ArgumentException($"Property '{property}' not found on type {typeof(T).FullName}", nameof(orderedProperties));
                    }

                    if (!RmemberDict.ContainsKey(property))
                    {
                        throw new ArgumentException($"Property '{property}' not found on type {typeof(R).FullName}", nameof(orderedProperties));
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

                bool areEqual =
                    xValue
                        .ConvertTo(TMember.Type)
                        ?.Equals(yValue.ConvertTo(RMember.Type))
                        ?? false;

                if (!areEqual)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
