using FastMember;
using System;
using System.Collections.Generic;
using System.Data;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Excel
{
    /// <summary>
    /// Where <see cref="ExcelWriter"/> reads its rows from. Each row is exposed as one values array, indexed by column;
    /// the array is reused between rows, so callers must consume it before asking for the next one.
    /// </summary>
    internal abstract class ExcelRowSource(string[] columnNames, string?[] numberFormats)
    {
        public string[] ColumnNames { get; } = columnNames;

        /// <summary>Number format implied by each column's declared type; <c>null</c> when it must come from the runtime value.</summary>
        public string?[] NumberFormats { get; } = numberFormats;

        public int ColumnCount => ColumnNames.Length;

        /// <summary>True for fully materialised data, which lets the writer measure column widths in a separate upfront pass.</summary>
        public abstract bool CanEnumerateTwice { get; }

        public abstract IAsyncEnumerable<object?[]> ReadRowsAsync(CancellationToken ct);

        protected static void ReadProperties(TypeAccessor[] accessors, PropertyInfo[] properties, object item, object?[] values)
        {
            for (int c = 0; c < properties.Length; ++c)
            {
                values[c] = accessors[c][item, properties[c].Name];
            }
        }
    }

    internal abstract class MaterialisedRowSource(string[] columnNames, string?[] numberFormats) : ExcelRowSource(columnNames, numberFormats)
    {
        public sealed override bool CanEnumerateTwice => true;

        protected abstract IEnumerable<object?[]> ReadRows();

        // The rows are already in memory, so there is nothing to await: the iterator only adapts them to the async contract.
#pragma warning disable CS1998
        public sealed override async IAsyncEnumerable<object?[]> ReadRowsAsync([EnumeratorCancellation] CancellationToken ct)
        {
            foreach (object?[] values in ReadRows())
            {
                ct.ThrowIfCancellationRequested();
                yield return values;
            }
        }
#pragma warning restore CS1998
    }

    internal sealed class ArrayRowSource<T>(T[] data, PropertyInfo[] properties, TypeAccessor[] accessors, string[] columnNames, string?[] numberFormats)
        : MaterialisedRowSource(columnNames, numberFormats)
    {
        protected override IEnumerable<object?[]> ReadRows()
        {
            object?[] values = new object?[properties.Length];

            foreach (T item in data)
            {
                if (item is null)
                {
                    continue;
                }

                ReadProperties(accessors, properties, item, values);
                yield return values;
            }
        }
    }

    internal sealed class DataTableRowSource(DataTable data, DataColumn[] columns, string[] columnNames, string?[] numberFormats)
        : MaterialisedRowSource(columnNames, numberFormats)
    {
        protected override IEnumerable<object?[]> ReadRows()
        {
            object?[] values = new object?[columns.Length];

            foreach (DataRow row in data.Rows)
            {
                // A deleted row stays in Rows until AcceptChanges, but its values cannot be read
                if (row.RowState == DataRowState.Deleted)
                {
                    continue;
                }

                for (int c = 0; c < columns.Length; ++c)
                {
                    values[c] = row[columns[c]];
                }

                yield return values;
            }
        }
    }

    internal sealed class AsyncRowSource<T>(IAsyncEnumerable<T> data, PropertyInfo[] properties, TypeAccessor[] accessors, string[] columnNames, string?[] numberFormats)
        : ExcelRowSource(columnNames, numberFormats)
    {
        public override bool CanEnumerateTwice => false;

        public override async IAsyncEnumerable<object?[]> ReadRowsAsync([EnumeratorCancellation] CancellationToken ct)
        {
            object?[] values = new object?[properties.Length];

            await foreach (T item in data.WithCancellation(ct).ConfigureAwait(false))
            {
                if (item is null)
                {
                    continue;
                }

                ReadProperties(accessors, properties, item, values);
                yield return values;
            }
        }
    }

    internal sealed class UntypedAsyncRowSource(IAsyncEnumerable<object?[]> rows, string[] columnNames)
        : ExcelRowSource(columnNames, new string?[columnNames.Length])
    {
        public override bool CanEnumerateTwice => false;

        public override async IAsyncEnumerable<object?[]> ReadRowsAsync([EnumeratorCancellation] CancellationToken ct)
        {
            await foreach (object?[] values in rows.WithCancellation(ct).ConfigureAwait(false))
            {
                if (values.Length != ColumnCount)
                {
                    throw new InvalidOperationException($"A row has {values.Length} values but the sheet declares {ColumnCount} columns.");
                }

                yield return values;
            }
        }
    }
}
