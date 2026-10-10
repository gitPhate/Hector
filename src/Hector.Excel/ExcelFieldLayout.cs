using Hector.Reflection;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Hector.Excel
{
    internal sealed record ExcelColumn(PropertyInfo Property, string ColumnName, ushort? Order);

    /// <summary>
    /// Single source of truth for how a type maps to worksheet columns, shared by <see cref="ExcelReader"/> and <see cref="ExcelWriter"/>.
    /// </summary>
    internal static class ExcelFieldLayout
    {
        /// <summary>
        /// When at least one property carries <see cref="ExcelFieldAttribute"/>, only attributed properties are columns, sorted by
        /// <see cref="ExcelFieldAttribute.Order"/> (properties without an order follow, in declaration order). Otherwise every property
        /// is a column, in declaration order, named after the property.
        /// </summary>
        /// <param name="propertiesToExclude">Property names (not column names) to leave out.</param>
        public static ExcelColumn[] Resolve<T>(string[]? propertiesToExclude = null)
        {
            Type type = typeof(T);
            PropertyInfo[] properties = type.GetHierarchicalOrderedPropertyList();
            HashSet<string> excluded = new(propertiesToExclude ?? [], StringComparer.Ordinal);

            if (!type.HasPropertyAttribute<ExcelFieldAttribute>())
            {
                return properties
                    .Where(p => !excluded.Contains(p.Name))
                    .Select(p => new ExcelColumn(p, p.Name, null))
                    .ToArray();
            }

            ExcelColumn[] columns = properties
                .Select(p => (Property: p, Attribute: p.GetCustomAttribute<ExcelFieldAttribute>()))
                .Where(x => x.Attribute is not null)
                .Select(x => new ExcelColumn(
                    x.Property,
                    x.Attribute!.ColumnName.ToNullIfBlank() ?? x.Property.Name,
                    x.Attribute.HasOrder ? x.Attribute.Order : null))
                .Where(c => !excluded.Contains(c.Property.Name))
                .OrderBy(c => c.Order.HasValue ? 0 : 1)
                .ThenBy(c => c.Order ?? 0)
                .ToArray();

            Validate(columns);
            return columns;
        }

        private static void Validate(ExcelColumn[] columns)
        {
            Dictionary<ushort, ExcelColumn> byOrder = [];
            Dictionary<string, ExcelColumn> byName = new(StringComparer.OrdinalIgnoreCase);

            foreach (ExcelColumn column in columns)
            {
                if (column.Order is ushort order)
                {
                    if (byOrder.TryGetValue(order, out ExcelColumn? sameOrder))
                    {
                        throw new NotSupportedException($"Properties '{sameOrder.Property.Name}' and '{column.Property.Name}' both declare Order = {order}");
                    }

                    byOrder.Add(order, column);
                }

                if (byName.TryGetValue(column.ColumnName, out ExcelColumn? sameName))
                {
                    throw new NotSupportedException($"Properties '{sameName.Property.Name}' and '{column.Property.Name}' both map to column '{column.ColumnName}'");
                }

                byName.Add(column.ColumnName, column);
            }
        }
    }
}
