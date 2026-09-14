using Hector.Reflection;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Reflection;

namespace Hector.Excel
{
    public static class ExcelWriterHelper
    {
        internal static readonly Dictionary<Type, string> TypeFormatMap =
            new()
            {
                { typeof(decimal), "#,##0.00" },
                { typeof(DateTime), "yyyy-MM-dd" },
                { typeof(DateTime?), "yyyy-MM-dd" },
            };

        public static ExcelCell[][] CreateExcelCellMatrix<T>(T[] data, string[]? propertiesToExclude)
        {
            PropertyInfo[] properties = typeof(T).GetHierarchicalOrderedPropertyList(propertiesToExclude);

            List<ExcelCell[]> cellMatrixList = [];

            for (int i = 0; i < data.Length; ++i)
            {
                T item = data[i];
                if (item is null)
                {
                    continue;
                }

                ExcelCell[] rowCellList = CreateExcelCellRow(properties, item);
                cellMatrixList.Add(rowCellList);
            }

            return cellMatrixList.ToArray();
        }

        public static ExcelCell[] CreateExcelCellRow<T>(PropertyInfo[] properties, T data)
        {
            List<ExcelCell[]> cellMatrixList = [];

            if (data is null)
            {
                return [];
            }

            Dictionary<string, object?> currentItemPropertyValues = data.GetPropertyValues(properties);

            ExcelCell[] rowCellList =
                currentItemPropertyValues
                    .Select(x => new ExcelCell(x.Key, x.Value))
                    .ToArray();

            return rowCellList;
        }

        public static ExcelCell[][] CreateExcelCellMatrix(DataTable table, string[]? propertiesToExclude)
        {
            HashSet<string> propertiesToExcludeSet = new(propertiesToExclude.ToEmptyIfNull(), StringComparer.OrdinalIgnoreCase);

            string[] columnList =
                table
                    .Columns
                    .Cast<DataColumn>()
                    .Select(x => x.ColumnName)
                    .Where(x => !propertiesToExcludeSet.Contains(x))
                    .ToArray();

            List<ExcelCell[]> cellMatrixList = [];

            foreach (DataRow row in table.Rows)
            {
                if (row.ItemArray.IsNullOrEmptyList())
                {
                    continue;
                }

                cellMatrixList.Add(CreateExcelCellRow(columnList, row));
            }

            return cellMatrixList.ToArray();
        }

        public static ExcelCell[] CreateExcelCellRow(string[] columnList, DataRow row)
        {
            if (row.ItemArray.IsNullOrEmptyList())
            {
                return [];
            }

            List<ExcelCell> rowCellList = [];

            foreach (string columnName in columnList)
            {
                rowCellList.Add(new(columnName, row[columnName]));
            }

            return rowCellList.ToArray();
        }
    }
}
