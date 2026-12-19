using OfficeOpenXml.Style;
using System;
using System.Collections.Generic;

namespace Hector.Excel
{
    public record ExcelCell(string ColumnName, object? Value);

    public record ExcelWriterOptions(string Author, string Title, bool FormatIntegerValues = false, bool CreateHeaderRow = true, bool AutoFilterHeader = true,
        Action<ExcelStyle>? HeaderStyleFx = null, Action<int, ExcelStyle>? RowStyleFx = null, Dictionary<Type, string>? TypeFormatMap = null);

    [AttributeUsage(AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
    public class ExcelFieldAttribute : Attribute
    {
        public string ColumnName { get; set; }
        public short Order { get; set; }

        public ExcelFieldAttribute(short order)
            : this(string.Empty, order)
        {
        }

        public ExcelFieldAttribute(string columnName)
            : this(columnName, -1)
        {
        }

        public ExcelFieldAttribute(string columnName, short order)
        {
            if (columnName.IsNullOrBlankString() && order < 0)
            {
                throw new NotSupportedException("Invalid values provided");
            }

            ColumnName = columnName;
            Order = order;
        }
    }

    public enum HeaderMode { HasHeader, NoHeader, IgnoreHeader, SkipHeader }
}
