using System.Collections.Generic;
using System.Data;

namespace Hector.Excel
{
    /// <summary>
    /// One worksheet of a workbook written by <see cref="ExcelWriter.CreateExcelFileAsync(ExcelSheet[], System.IO.Stream, System.Threading.CancellationToken)"/>.
    /// Create one with <see cref="ExcelArraySheet{T}"/>, <see cref="ExcelAsyncSheet{T}"/> or <see cref="ExcelDataTableSheet"/>.
    /// </summary>
    public abstract class ExcelSheet
    {
        private protected ExcelSheet(string name, string[]? propertiesToExclude)
        {
            Name = name;
            PropertiesToExclude = propertiesToExclude;
        }

        /// <summary>The worksheet name, validated against Excel's rules before anything is written.</summary>
        public string Name { get; }

        /// <summary>Property names for the object sheets and column names for the <see cref="DataTable"/> sheet, compared ignoring case.</summary>
        public string[]? PropertiesToExclude { get; }

        internal abstract ExcelRowSource CreateSource(ExcelWriter writer);
    }

    /// <summary>A worksheet filled from an array.</summary>
    public sealed class ExcelArraySheet<T>(string name, T[] data, string[]? propertiesToExclude = null) : ExcelSheet(name, propertiesToExclude)
    {
        internal override ExcelRowSource CreateSource(ExcelWriter writer) => writer.CreateArraySource(data, PropertiesToExclude);
    }

    /// <summary>A worksheet filled from an async sequence, which is enumerated exactly once.</summary>
    public sealed class ExcelAsyncSheet<T>(string name, IAsyncEnumerable<T> data, string[]? propertiesToExclude = null) : ExcelSheet(name, propertiesToExclude)
    {
        internal override ExcelRowSource CreateSource(ExcelWriter writer) => writer.CreateAsyncSource(data, PropertiesToExclude);
    }

    /// <summary>A worksheet filled from a <see cref="DataTable"/>.</summary>
    public sealed class ExcelDataTableSheet(string name, DataTable data, string[]? propertiesToExclude = null) : ExcelSheet(name, propertiesToExclude)
    {
        internal override ExcelRowSource CreateSource(ExcelWriter writer) => writer.CreateDataTableSource(data, PropertiesToExclude);
    }
}
