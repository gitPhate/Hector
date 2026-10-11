using Hector.Reflection;
using System;
using System.Reflection;

namespace Hector.Excel
{
    /// <summary>Where a cell value could not be converted to the type of the property it maps to.</summary>
    /// <param name="Property">The property being filled.</param>
    /// <param name="Row">1-based worksheet row.</param>
    /// <param name="Column">1-based worksheet column.</param>
    /// <param name="CellValue">The raw cell value.</param>
    public sealed record ExcelConversionError(PropertyInfo Property, int Row, int Column, object? CellValue);

    /// <summary>How a single worksheet is read. Can be set globally on <see cref="ExcelReaderOptions"/> or overridden per read.</summary>
    public sealed record ExcelWorksheetReadOptions
    {
        public HeaderMode HeaderMode { get; init; } = HeaderMode.HasHeader;

        /// <summary>0-based sheet position. Ignored when <see cref="SheetName"/> is set; defaults to the first sheet when both are null.</summary>
        public int? SheetIndex { get; init; }

        public string? SheetName { get; init; }
    }

    public sealed record ExcelReaderOptions
    {
        /// <summary>Worksheet settings used by reads that don't pass their own <see cref="ExcelWorksheetReadOptions"/>.</summary>
        public ExcelWorksheetReadOptions Worksheet { get; init; } = new();

        /// <summary>Property types whose numeric cells are read as OLE Automation dates.</summary>
        public Type[] DateTimeTypes { get; init; } = [typeof(DateTime), typeof(DateTime?)];

        /// <summary>
        /// Called when a cell value cannot be converted (<see cref="InvalidCastException"/>, <see cref="FormatException"/>,
        /// <see cref="OverflowException"/> or <see cref="ArgumentException"/>) or when the cell holds a formula error such as
        /// <c>#N/A</c> (<see cref="Sylvan.Data.Excel.ExcelFormulaException"/>, with a null <see cref="ExcelConversionError.CellValue"/>);
        /// returns the value to assign to the property. The default assigns the default value of the property type. A handler may throw to abort the read.
        /// </summary>
        public Func<ExcelConversionError, Exception, object?> ConversionErrorHandler { get; init; } = DefaultConversionErrorHandler;

        private static object? DefaultConversionErrorHandler(ExcelConversionError error, Exception exception) =>
            error.Property.PropertyType.GetDefaultValue();
    }
}
