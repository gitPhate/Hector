using FastMember;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace Hector.Reflection
{
    public static class ReflectionExtensionMethods
    {
        public static PropertyInfo[] GetPropertyInfoList(this Type type, params string[]? propertiesToExclude)
        {
            HashSet<string> propsToExclude = new(propertiesToExclude.ToEmptyArrayIfNull(), StringComparer.OrdinalIgnoreCase);
            PropertyInfo[] properties = type.GetProperties();
            return properties.Where(x => !propsToExclude.Contains(x.Name)).ToArray();
        }

        public static Member[] GetUnorderedPropertyList<T>(this T obj, string[]? propertiesToExclude = null)
            where T : notnull =>
            TypeAccessor
                .Create(obj.GetType())
                .GetUnorderedPropertyList(propertiesToExclude);

        public static Member[] GetUnorderedPropertyList(this Type type, string[]? propertiesToExclude = null) =>
            TypeAccessor
                .Create(type)
                .GetUnorderedPropertyList(propertiesToExclude);

        public static Member[] GetUnorderedPropertyList(this TypeAccessor typeAccessor, string[]? propertiesToExclude = null)
        {
            MemberSet members = typeAccessor.GetMembers();
            HashSet<string> propertiesToExcludeSet = new(propertiesToExclude.ToEmptyIfNull(), StringComparer.OrdinalIgnoreCase);
            return members.Where(x => !propertiesToExcludeSet.Contains(x.Name)).ToArray();
        }

        public static Type[] GetTypeHierarchy(this Type type)
        {
            List<Type> typesHierarchyList = [];
            Type? loopType = type;

            do
            {
                typesHierarchyList.Add(loopType);
                loopType = loopType.BaseType;
            }
            while (loopType is not null && loopType != typeof(object));

            typesHierarchyList.Reverse();

            return typesHierarchyList.ToArray();
        }

        private static readonly ConcurrentDictionary<Type, PropertyInfo[]> _orderedProperties = new();

        public static PropertyInfo[] GetHierarchicalOrderedPropertyList(this Type type, string[]? propertiesToExclude = null)
        {
            PropertyInfo[] properties = _orderedProperties.GetOrAdd(type, static x => x.IsInterface ? GetInterfaceOrderedPropertyList(x) : GetClassOrderedPropertyList(x));

            // the cached array is never handed out, so that callers can't change it
            if (propertiesToExclude is null || propertiesToExclude.Length == 0)
            {
                return properties.ToArray();
            }

            HashSet<string> propertiesToExcludeSet = new(propertiesToExclude, StringComparer.OrdinalIgnoreCase);
            return properties.Where(x => !propertiesToExcludeSet.Contains(x.Name)).ToArray();
        }

        private static PropertyInfo[] GetClassOrderedPropertyList(Type type)
        {
            Type[] typesHierarchyList = type.GetTypeHierarchy();

            Dictionary<int, List<PropertyInfo>> baseTypePropList = [];
            List<PropertyInfo> concreteTypePropList = [];

            var properties =
                type.GetProperties()
                    // An indexer has no value without arguments, so it can't be a column
                    .Where(x => x.GetIndexParameters().Length == 0)
                    // A name can only be one column: the most derived declaration hides the others
                    .GroupBy(x => x.Name)
                    .Select(x => x.MaxBy(y => Array.IndexOf(typesHierarchyList, y.DeclaringType))!);

            foreach (PropertyInfo prop in properties)
            {
                bool isBaseTypeProperty = prop.DeclaringType != prop.ReflectedType;
                if (isBaseTypeProperty)
                {
                    int typeHirearchyOrder = prop.DeclaringType is null ? -1 : Array.IndexOf(typesHierarchyList, prop.DeclaringType);
                    if (!baseTypePropList.TryAdd(typeHirearchyOrder, new(prop.AsArray())))
                    {
                        baseTypePropList[typeHirearchyOrder].Add(prop);
                    }
                }
                else
                {
                    concreteTypePropList.Add(prop);
                }
            }

            return
                baseTypePropList
                    .OrderBy(x => x.Key)
                    .SelectMany(x => x.Value)
                    .Union(concreteTypePropList)
                    .ToArray();
        }

        // Type.GetProperties() doesn't return the properties an interface inherits
        private static PropertyInfo[] GetInterfaceOrderedPropertyList(Type type)
        {
            var properties =
                type.GetInterfaces()
                    // A derived interface inherits more interfaces than any of its bases, so this puts the bases first
                    .OrderBy(x => x.GetInterfaces().Length)
                    .Append(type)
                    .SelectMany(x => x.GetProperties())
                    .Where(x => x.GetIndexParameters().Length == 0);

            // A name can only be one column: the most derived declaration hides the others
            return
                properties
                    .Reverse()
                    .DistinctBy(x => x.Name)
                    .Reverse()
                    .ToArray();
        }

        public static Dictionary<string, object?> GetPropertyValues(this object item, PropertyInfo[]? propertyList = null, string[]? propertiesToExclude = null)
        {
            TypeAccessor typeAccessor = TypeAccessor.Create(item.GetType());
            PropertyInfo[] properties = propertyList.ToNullIfEmptyArray() ?? item.GetType().GetHierarchicalOrderedPropertyList(propertiesToExclude);
            HashSet<string> propertiesToExcludeSet = new(propertiesToExclude.ToEmptyIfNull(), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, object?> propertyValues = [];

            foreach (PropertyInfo property in properties)
            {
                if (propertiesToExcludeSet.Contains(property.Name) || propertyValues.ContainsKey(property.Name))
                {
                    continue;
                }

                object? propertyValue = typeAccessor[item, property.Name];
                propertyValues.Add(property.Name, propertyValue);
            }

            return propertyValues;
        }

        public static bool HasAttribute<TAttrib>(this Type type, bool inherit = false) where TAttrib : Attribute =>
            HasAttribute(type, typeof(TAttrib), inherit);

        public static bool HasAttribute(this Type type, Type attributeType, bool inherit = false) =>
            type.IsDefined(attributeType, inherit);

        public static bool HasPropertyAttribute<TAttrib>(this Type type) =>
            type.HasPropertyAttribute(typeof(TAttrib));

        public static bool HasPropertyAttribute(this Type type, Type attributeType) =>
            type.GetProperties()
                .Any(prop => prop.IsDefined(attributeType, false));

        public static TAttrib? GetAttributeOfType<TAttrib>(this Type type, bool inherit = false)
            where TAttrib : Attribute =>
            type.GetCustomAttributes(typeof(TAttrib), inherit).OfType<TAttrib>().FirstOrDefault();

        public static TAttrib? GetAttributeOfType<TAttrib>(this PropertyInfo propertyInfo, bool inherit = false)
            where TAttrib : Attribute =>
            GetAttributeOfTypeImpl<TAttrib>(propertyInfo, inherit);

        public static bool HasAttribute<TAttrib>(this PropertyInfo propertyInfo, bool inherit = false) where TAttrib : Attribute =>
            propertyInfo.GetAttributeOfType<TAttrib>(inherit) is not null;

        public static TAttrib? GetAttributeOfType<TAttrib>(this FieldInfo fieldInfo, bool inherit = false)
            where TAttrib : Attribute =>
            GetAttributeOfTypeImpl<TAttrib>(fieldInfo, inherit);

        private static TAttrib? GetAttributeOfTypeImpl<TAttrib>(this MemberInfo memberInfo, bool inherit)
            where TAttrib : Attribute =>
            // MemberInfo.GetCustomAttributes ignores inherit on properties, unlike Attribute.GetCustomAttributes
            Attribute.GetCustomAttributes(memberInfo, typeof(TAttrib), inherit).OfType<TAttrib>().FirstOrDefault();

        public static TAttrib[] GetAllAttributesOfType<TAttrib>(this Type type, bool inherit = false)
            where TAttrib : Attribute =>
            type.GetCustomAttributes(typeof(TAttrib), inherit).OfType<TAttrib>().ToArray();

        public static IEnumerable<T> ToEntityList<T>(this IEnumerable<DataRow> rows, bool throwIfPropertyNotFound = false, IEqualityComparer<string>? propertyNameComparer = null, Dictionary<Type, Func<object, object>>? typesMap = null, Dictionary<string, string>? propertyNamesMap = null, IFormatProvider? formatProvider = null)
            where T : new()
        {
            IEqualityComparer<string> comparer = propertyNameComparer ?? StringComparer.OrdinalIgnoreCase;
            DataTable? mappedTable = null;
            (DataColumn Column, Member? Member)[] columnMatches = [];

            foreach (DataRow dr in rows)
            {
                if (dr.RowState == DataRowState.Deleted)
                {
                    continue;
                }

                if (dr.Table != mappedTable)
                {
                    mappedTable = dr.Table;
                    columnMatches = MatchColumns(mappedTable, typeof(T), comparer, propertyNamesMap);
                }

                yield return CreateEntity<T>(dr, columnMatches, throwIfPropertyNotFound, typesMap, formatProvider);
            }
        }

        public static IEnumerable<T> ToEntityList<T>(this DataTable table, bool throwIfPropertyNotFound = false, IEqualityComparer<string>? propertyNameComparer = null, Dictionary<Type, Func<object, object>>? typesMap = null, Dictionary<string, string>? propertyNamesMap = null, IFormatProvider? formatProvider = null)
            where T : new() =>
            table
                .Rows
                .Cast<DataRow>()
                .ToEntityList<T>(throwIfPropertyNotFound, propertyNameComparer ?? StringComparer.OrdinalIgnoreCase, typesMap, propertyNamesMap, formatProvider);

        public static T ToEntity<T>(this DataRow tableRow, bool throwIfPropertyNotFound, IEqualityComparer<string> propertyNameComparer, Dictionary<Type, Func<object, object>>? typesMap, Dictionary<string, string>? propertyNamesMap, IFormatProvider? formatProvider = null) =>
            CreateEntity<T>(tableRow, MatchColumns(tableRow.Table, typeof(T), propertyNameComparer, propertyNamesMap), throwIfPropertyNotFound, typesMap, formatProvider);

        private static (DataColumn Column, Member? Member)[] MatchColumns(DataTable table, Type type, IEqualityComparer<string> propertyNameComparer, Dictionary<string, string>? propertyNamesMap) =>
            table.Columns
                .Cast<DataColumn>()
                .ToArray()
                .MatchByName(x => propertyNamesMap?.GetValueOrDefault(x.ColumnName) ?? x.ColumnName, GetColumnTargets(type), propertyNameComparer);

        private static readonly ConcurrentDictionary<Type, Member[]> _columnTargets = new();

        // cached because telling a field apart costs an exception
        private static Member[] GetColumnTargets(Type type) =>
            _columnTargets.GetOrAdd(type, static x => TypeAccessor.Create(x).GetVisibleMemberList(x).Where(y => !y.IsGetOnlyProperty()).ToArray());

        private static T CreateEntity<T>(DataRow tableRow, (DataColumn Column, Member? Member)[] columnMatches, bool throwIfPropertyNotFound, Dictionary<Type, Func<object, object>>? typesMap, IFormatProvider? formatProvider)
        {
            formatProvider ??= CultureInfo.InvariantCulture;
            Type type = typeof(T);

            T returnObj =
                (T)Activator
                    .CreateInstance(type)
                    .GetNonNullOrThrow(nameof(returnObj));

            // boxed once so that struct entities receive the values on the same instance
            object boxedReturnObj = returnObj!;

            TypeAccessor typeAccessor = TypeAccessor.Create(type);
            foreach ((DataColumn col, Member? member) in columnMatches)
            {
                if (member is null)
                {
                    if (throwIfPropertyNotFound)
                    {
                        throw new ArgumentException($"The property '{col.ColumnName}' has not been found");
                    }

                    continue;
                }

                object? cell = tableRow[col];
                object? value;

                if (cell is null || cell is DBNull)
                {
                    if (member.Type.IsValueType && !member.Type.IsNullableType())
                    {
                        throw new InvalidCastException($"The column '{col.ColumnName}' is NULL but the property '{member.Name}' is of the non-nullable type {member.Type.Name}");
                    }

                    value = null;
                }
                else if (typesMap is not null
                    && (typesMap.TryGetValue(member.Type, out Func<object, object>? typeConverter) || typesMap.TryGetValue(member.Type.GetNonNullableType(), out typeConverter)))
                {
                    value = typeConverter(cell);
                }
                else
                {
                    value = cell.ConvertTo(member.Type, formatProvider);
                }

                typeAccessor[boxedReturnObj, member.Name] = value;
            }

            return (T)boxedReturnObj;
        }

        public static void CopyPropertyValues(this object? src, object? dst, TypeAccessor? srcTypeAccessor = null, TypeAccessor? dstTypeAccessor = null, string[]? propertiesToExclude = null, IFormatProvider? formatProvider = null)
        {
            if (src is null || dst is null)
            {
                return;
            }

            formatProvider ??= CultureInfo.InvariantCulture;

            // public fields are skipped because FastMember cannot read or write them: CanRead()/CanWrite() are false
            TypeAccessor srcAcc = srcTypeAccessor ?? TypeAccessor.Create(src.GetType());
            TypeAccessor dstAcc = dstTypeAccessor ?? TypeAccessor.Create(dst.GetType());

            Member[] dstProps =
                dstAcc
                    .GetVisibleMemberList(dst.GetType(), propertiesToExclude)
                    .Where(x => x.CanWrite())
                    .ToArray();

            (Member Source, Member? Target)[] propMatches =
                srcAcc
                    .GetVisibleMemberList(src.GetType(), propertiesToExclude)
                    .Where(x => x.CanRead())
                    .ToArray()
                    .MatchByName(x => x.Name, dstProps, StringComparer.InvariantCultureIgnoreCase);

            foreach ((Member p, Member? dstProp) in propMatches)
            {
                if (dstProp is null)
                {
                    continue;
                }

                object? value = srcAcc[src, p.Name];

                if (value is null)
                {
                    value = dstProp.Type.GetDefaultValue();
                }
                else if (dstProp.Type == typeof(string))
                {
                    value = Convert.ToString(value, formatProvider);
                }
                else if (!dstProp.Type.IsInstanceOfType(value))
                {
                    value = value.ConvertTo(dstProp.Type, formatProvider);
                }

                dstAcc[dst, dstProp.Name] = value;
            }
        }

        // A struct destination would be boxed and the values written to the copy, so these overloads turn it into a compile error.
        // A "where T : class" constraint on the method above would not allow passing a null literal as destination.
        [Obsolete(StructDestinationError, error: true)]
        public static void CopyPropertyValues<T>(this object? src, T dst, TypeAccessor? srcTypeAccessor = null, TypeAccessor? dstTypeAccessor = null, string[]? propertiesToExclude = null, IFormatProvider? formatProvider = null)
            where T : struct =>
            throw new NotSupportedException(StructDestinationError);

        [Obsolete(StructDestinationError, error: true)]
        public static void CopyPropertyValues<T>(this object? src, T? dst, TypeAccessor? srcTypeAccessor = null, TypeAccessor? dstTypeAccessor = null, string[]? propertiesToExclude = null, IFormatProvider? formatProvider = null)
            where T : struct =>
            throw new NotSupportedException(StructDestinationError);

        private const string StructDestinationError = "The destination cannot be a struct: the values would be written to a boxed copy";
    }
}
