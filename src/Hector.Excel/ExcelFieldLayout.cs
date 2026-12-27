using Hector.Reflection;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Hector.Excel
{
    /// <param name="Order">The order declared on the attribute, if any.</param>
    /// <param name="SortOrder">The order the column sorts by: the declared one, or the property's declaration index among the columns.</param>
    /// <param name="IsAttributed">Whether the property carries <see cref="ExcelFieldAttribute"/>.</param>
    internal sealed record ExcelColumn(PropertyInfo Property, string ColumnName, ushort? Order, int SortOrder, bool IsAttributed);

    /// <summary>
    /// Single source of truth for how a type maps to worksheet columns, shared by <see cref="ExcelReader"/> and <see cref="ExcelWriter"/>.
    /// </summary>
    internal static class ExcelFieldLayout
    {
        /// <summary>
        /// When at least one property carries <see cref="ExcelFieldAttribute"/>, only attributed properties are columns. Otherwise every
        /// property is a column. Each column has a name and a sort order: the ones declared by the attribute, or else the property name
        /// and its declaration index among the columns. Names (ignoring case) and sort orders must be unique, and the columns are
        /// returned sorted by sort order.
        /// </summary>
        /// <param name="propertiesToExclude">Property names (not column names) to leave out, compared ignoring case. Applied after the names and orders are
        /// resolved and checked, so excluding a property never changes the others.</param>
        public static ExcelColumn[] Resolve<T>(string[]? propertiesToExclude = null)
        {
            PropertyInfo[] properties = typeof(T).GetHierarchicalOrderedPropertyList();
            // Looked up on the list, since on an interface the attributed properties can all be inherited ones
            bool attributed = properties.Any(p => p.IsDefined(typeof(ExcelFieldAttribute), false));

            (PropertyInfo Property, ExcelFieldAttribute? Attribute)[] candidates = properties
                .Select(p => (p, Attribute: (ExcelFieldAttribute?)p.GetCustomAttribute<ExcelFieldAttribute>()))
                .Where(x => !attributed || x.Attribute is not null)
                .ToArray();

            ExcelColumn[] columns = candidates
                .Select((x, index) =>
                {
                    ushort? declaredOrder = x.Attribute is { HasOrder: true } ? x.Attribute.Order : null;
                    return new ExcelColumn(
                        x.Property,
                        x.Attribute?.ColumnName.ToNullIfBlank() ?? x.Property.Name,
                        declaredOrder,
                        declaredOrder ?? index,
                        x.Attribute is not null);
                })
                .ToArray();

            Validate(columns);

            HashSet<string> excluded = new(propertiesToExclude ?? [], StringComparer.OrdinalIgnoreCase);

            return columns
                .Where(c => !excluded.Contains(c.Property.Name))
                .OrderBy(c => c.SortOrder)
                .ToArray();
        }

        private static void Validate(ExcelColumn[] columns)
        {
            Dictionary<int, ExcelColumn> byOrder = [];
            Dictionary<string, ExcelColumn> byName = new(StringComparer.OrdinalIgnoreCase);

            foreach (ExcelColumn column in columns)
            {
                if (byOrder.TryGetValue(column.SortOrder, out ExcelColumn? sameOrder))
                {
                    throw new NotSupportedException($"Properties '{sameOrder.Property.Name}' and '{column.Property.Name}' both resolve to Order = {column.SortOrder}");
                }

                byOrder.Add(column.SortOrder, column);

                if (byName.TryGetValue(column.ColumnName, out ExcelColumn? sameName))
                {
                    throw new NotSupportedException($"Properties '{sameName.Property.Name}' and '{column.Property.Name}' both map to column '{column.ColumnName}'");
                }

                byName.Add(column.ColumnName, column);
            }
        }
    }
}
