using OfficeOpenXml;
using Hector.Reflection;
using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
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

        internal static void AutoFitColumns(ExcelWorksheet sheet)
        {
            using Font stringFont = new(sheet.Cells.Style.Font.Name, sheet.Cells.Style.Font.Size, FontStyle.Regular);
            using Graphics g = Graphics.FromHwnd(IntPtr.Zero);

            g.PageUnit = GraphicsUnit.Pixel;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

            for (int i = 1; i < sheet.Dimension.Columns + 1; ++i)
            {
                string longestString = string.Empty;

                foreach (ExcelRangeBase c in sheet.Cells[1, i, sheet.Dimension.End.Row, i])
                {
                    string cellText = c.Text.Trim();
                    longestString = cellText.Length > longestString.Length ? cellText : longestString;
                }

                //use the empty strings to give the cells a little padding so its not so cramped 
                SizeF stringSize = g.MeasureString(longestString, stringFont, int.MaxValue, StringFormat.GenericDefault);

                // the measured width is always 7.76 times greater than it should be
                sheet.Column(i).Width = (stringSize.Width / 5.8f);
            }
        }

        internal static void ColorRows(ExcelWorksheet sheet, ExcelWriterOptions options)
        {
            if (options.HeaderStyleFx is not null && options.CreateHeaderRow)
            {
                using ExcelRange headerRange = sheet.Cells[1, 1, 1, sheet.Dimension.End.Column];
                options.HeaderStyleFx(headerRange.Style);
            }

            if (options.RowStyleFx is not null)
            {
                for (int row = sheet.Dimension.Start.Row; row <= sheet.Dimension.End.Row; ++row)
                {
                    using ExcelRange rowRange = sheet.Cells[row, 1, row, sheet.Dimension.End.Column];
                    options.RowStyleFx(row, rowRange.Style);
                }
            }
        }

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
                if (row.ItemArray.IsNullOrEmpty())
                {
                    continue;
                }

                cellMatrixList.Add(CreateExcelCellRow(columnList, row));
            }

            return cellMatrixList.ToArray();
        }

        public static ExcelCell[] CreateExcelCellRow(string[] columnList, DataRow row)
        {
            if (row.ItemArray.IsNullOrEmpty())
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
