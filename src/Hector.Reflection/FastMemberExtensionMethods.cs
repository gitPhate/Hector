using FastMember;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Hector.Reflection
{
    public static class FastMemberExtensionMethods
    {
        public static bool CanWrite(this Member m)
        {
            try
            {
                return m.CanWrite;
            }
            catch
            {
                return false;
            }
        }

        // Member.CanWrite throws for fields, which the accessor can write nonetheless
        internal static bool IsGetOnlyProperty(this Member m)
        {
            try
            {
                return !m.CanWrite;
            }
            catch (NotSupportedException)
            {
                return false;
            }
        }

        public static bool CanRead(this Member m)
        {
            try
            {
                return m.CanRead;
            }
            catch
            {
                return false;
            }
        }

        public static Member[] GetMemberList<T>(this T obj, string[]? propertiesToExclude = null)
            where T : notnull =>
            TypeAccessor
                .Create(obj.GetType())
                .GetMemberList(propertiesToExclude);

        public static Member[] GetMemberList(this Type type, string[]? propertiesToExclude = null) =>
            TypeAccessor
                .Create(type)
                .GetMemberList(propertiesToExclude);

        public static Member[] GetMemberList(this TypeAccessor typeAccessor, string[]? propertiesToExclude = null)
        {
            MemberSet members = typeAccessor.GetMembers();
            HashSet<string> propertiesToExcludeSet = new(propertiesToExclude.ToEmptyIfNull(), StringComparer.OrdinalIgnoreCase);
            List<Member> returnList = [];

            foreach (Member member in members)
            {
                if (propertiesToExcludeSet.Contains(member.Name))
                {
                    continue;
                }

                returnList.Add(member);
            }

            return
                returnList
                    .OrderBy(x => x.Ordinal)
                    .ToArray();
        }

        private static readonly ConcurrentDictionary<(TypeAccessor, Type), Member[]> _visibleMembers = new();

        // A member hidden with "new" is listed once per declaration, while the accessor only reaches the most derived one.
        // Known limit: a property hidden by a public field is the exception, since the accessor still reaches the property.
        internal static Member[] GetVisibleMemberList(this TypeAccessor typeAccessor, Type type, string[]? propertiesToExclude = null)
        {
            Member[] members = _visibleMembers.GetOrAdd((typeAccessor, type), static x => BuildVisibleMemberList(x.Item1, x.Item2));

            if (propertiesToExclude is null || propertiesToExclude.Length == 0)
            {
                return members;
            }

            HashSet<string> propertiesToExcludeSet = new(propertiesToExclude, StringComparer.OrdinalIgnoreCase);
            return members.Where(x => !propertiesToExcludeSet.Contains(x.Name)).ToArray();
        }

        private static Member[] BuildVisibleMemberList(TypeAccessor typeAccessor, Type type)
        {
            var membersByName = typeAccessor.GetMemberList().GroupBy(x => x.Name);

            return
                membersByName
                    .Select(x => x.Count() == 1 ? x.First() : GetMostDerivedMember(type, x.ToArray()))
                    .ToArray();
        }

        private static Member GetMostDerivedMember(Type type, Member[] declarations)
        {
            for (Type? current = type; current is not null; current = current.BaseType)
            {
                MemberInfo[] declared = current.GetMember(declarations[0].Name, MemberTypes.Property | MemberTypes.Field, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

                // Member doesn't expose its declaring type, so the declaration is recognized by its type
                Member? match = declarations.FirstOrDefault(x => declared.Any(y => x.Type == (y is PropertyInfo property ? property.PropertyType : ((FieldInfo)y).FieldType)));
                if (match is not null)
                {
                    return match;
                }
            }

            return declarations[0];
        }

        // Pairs each source with the target of the same name, falling back to the first one matching according to the comparer.
        // A fallback is dropped when another source has the exact name of its target.
        internal static (TSource Source, Member? Target)[] MatchByName<TSource>(this TSource[] sources, Func<TSource, string> getName, Member[] targets, IEqualityComparer<string> comparer)
        {
            Dictionary<string, Member> exactTargets = targets.ToDictionary(x => x.Name, StringComparer.Ordinal);
            Dictionary<string, Member>? fallbackTargets = null;

            HashSet<string>? sourceNames = null;
            List<(TSource Source, Member? Target)> matches = [];

            foreach (TSource source in sources)
            {
                string name = getName(source);

                if (exactTargets.TryGetValue(name, out Member? target))
                {
                    matches.Add((source, target));
                    continue;
                }

                if (fallbackTargets is null)
                {
                    fallbackTargets = new(comparer);

                    foreach (Member candidate in targets)
                    {
                        fallbackTargets.TryAdd(candidate.Name, candidate);
                    }
                }

                target = fallbackTargets.GetValueOrDefault(name);
                sourceNames ??= new(sources.Select(getName), StringComparer.Ordinal);
                if (target is null || !sourceNames.Contains(target.Name))
                {
                    matches.Add((source, target));
                }
            }

            return matches.ToArray();
        }

        public static Dictionary<string, object> GetMemberValues<T>(this T item, TypeAccessor? typeAccessor = null, Member[]? propertyList = null, string[]? propertiesToExclude = null)
        {
            ArgumentNullException.ThrowIfNull(item);

            TypeAccessor accessor = typeAccessor ?? TypeAccessor.Create(item.GetType());

            Member[] properties = propertyList.ToNullIfEmptyArray() ?? accessor.GetMemberList(propertiesToExclude);
            HashSet<string> propertiesToExcludeSet = new(propertiesToExclude.ToEmptyIfNull(), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, object> propertyValues = [];

            foreach (Member property in properties)
            {
                if (propertiesToExcludeSet.Contains(property.Name) || propertyValues.ContainsKey(property.Name))
                {
                    continue;
                }

                object propertyValue = accessor[item, property.Name];
                propertyValues.Add(property.Name, propertyValue);
            }

            return propertyValues;
        }

        public static void SetMemberValue<T>(this T item, string propertyName, object value, TypeAccessor? typeAccessor = null)
            where T : class
        {
            ArgumentNullException.ThrowIfNull(item);

            TypeAccessor accessor = typeAccessor ?? TypeAccessor.Create(item.GetType());
            accessor[item, propertyName] = value;
        }
    }
}
