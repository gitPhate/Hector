using System;
using System.Collections.Generic;
using System.Data;

namespace Hector.Excel
{
    /// <summary>
    /// One worksheet of a workbook written by <see cref="ExcelWriter.CreateExcelFileAsync(ExcelSheet[], System.IO.Stream, System.Threading.CancellationToken)"/>.
    /// Create one with <see cref="ExcelArraySheet{T}"/>, <see cref="ExcelAsyncSheet{T}"/>, <see cref="ExcelAsyncSheet"/> or <see cref="ExcelDataTableSheet"/>.
    /// </summary>
    public abstract class ExcelSheet
    {
        private protected ExcelSheet(string name, string[]? propertiesToExclude)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            PropertiesToExclude = propertiesToExclude;
        }

        /// <summary>The worksheet name, validated against Excel's rules before anything is written.</summary>
        public string Name { get; }

        /// <summary>Property names for the object sheets and column names for the <see cref="DataTable"/> sheet, compared ignoring case. Always <c>null</c> for <see cref="ExcelAsyncSheet"/>, whose caller already shapes the rows.</summary>
        public string[]? PropertiesToExclude { get; }

        internal abstract ExcelRowSource CreateSource(ExcelWriter writer);
    }

    /// <summary>A worksheet filled from an array.</summary>
    public sealed class ExcelArraySheet<T>(string name, T[] data, string[]? propertiesToExclude = null) : ExcelSheet(name, propertiesToExclude)
    {
        private readonly T[] _data = data ?? throw new ArgumentNullException(nameof(data));

        internal override ExcelRowSource CreateSource(ExcelWriter writer) => writer.CreateArraySource(_data, PropertiesToExclude);
    }

    /// <summary>
    /// A worksheet filled from an async sequence of typed items, which is enumerated exactly once.
    /// For rows whose columns are only known at runtime use <see cref="ExcelAsyncSheet"/>.
    /// </summary>
    public sealed class ExcelAsyncSheet<T>(string name, IAsyncEnumerable<T> data, string[]? propertiesToExclude = null) : ExcelSheet(name, propertiesToExclude)
    {
        private readonly IAsyncEnumerable<T> _data = data ?? throw new ArgumentNullException(nameof(data));

        internal override ExcelRowSource CreateSource(ExcelWriter writer) => writer.CreateAsyncSource(_data, PropertiesToExclude);
    }

    /// <summary>
    /// A worksheet filled from an async sequence of rows whose shape is only known at runtime (e.g. a stored procedure result set).
    /// The sequence is enumerated exactly once, so rows are written as they arrive and are never all held in memory.
    /// </summary>
    /// <remarks>
    /// Each row must hold exactly one value per entry of <c>columnNames</c>, in the same order. Number formats are taken from the
    /// runtime type of each value (there is no declared column type), so a <c>null</c>/<see cref="DBNull"/> cell is written empty.
    /// The writer turns each row into cells before asking for the next one, so the producer may reuse the same array for every row.
    /// </remarks>
    public sealed class ExcelAsyncSheet(string name, string[] columnNames, IAsyncEnumerable<object?[]> rows) : ExcelSheet(name, null)
    {
        private readonly string[] _columnNames = columnNames ?? throw new ArgumentNullException(nameof(columnNames));
        private readonly IAsyncEnumerable<object?[]> _rows = rows ?? throw new ArgumentNullException(nameof(rows));

        internal override ExcelRowSource CreateSource(ExcelWriter writer) => writer.CreateUntypedAsyncSource(_columnNames, _rows);
    }

    /// <summary>A worksheet filled from a <see cref="DataTable"/>.</summary>
    public sealed class ExcelDataTableSheet(string name, DataTable data, string[]? propertiesToExclude = null) : ExcelSheet(name, propertiesToExclude)
    {
        private readonly DataTable _data = data ?? throw new ArgumentNullException(nameof(data));

        internal override ExcelRowSource CreateSource(ExcelWriter writer) => writer.CreateDataTableSource(_data, PropertiesToExclude);
    }
}
