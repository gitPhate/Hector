using FastMember;
using Hector.Reflection;
using Sylvan.Data.Excel;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Excel
{
    public class ExcelReader(ExcelReaderOptions? options = null)
    {
        private readonly ExcelReaderOptions _options = options ?? new ExcelReaderOptions();

        // DateTime.FromOADate throws for values at or beyond either bound.
        const double OADateExclusiveMin = -657435.0;
        const double OADateExclusiveMax = 2958466.0;

        // Days between the OLE Automation epoch and 1 January 1904, where the 1904 date system starts counting.
        const double Date1904Offset = 1462;

        // Sylvan detects which date system a workbook uses, whatever its format, but does not expose it.
        private static readonly FieldInfo _dateModeField = typeof(ExcelDataReader).GetField("dateMode", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(nameof(ExcelDataReader), "dateMode");

        // Parsed rather than compared by name on each read, so that a renamed member throws instead of reading as 1900.
        private static readonly object _mode1904 = Enum.Parse(_dateModeField.FieldType, "Mode1904");

        // .xls files declare a Windows code page (usually 1252), which .NET only knows once this provider is registered.
        static ExcelReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        /// <param name="worksheet">Overrides <see cref="ExcelReaderOptions.Worksheet"/> for this read.</param>
        public T[] GetExcelWorksheet<T>(string filePath, ExcelWorksheetReadOptions? worksheet = null) =>
            EnumerateExcelWorksheet<T>(filePath, worksheet).ToArray();

        /// <param name="worksheet">Overrides <see cref="ExcelReaderOptions.Worksheet"/> for this read.</param>
        public IEnumerable<T> EnumerateExcelWorksheet<T>(string filePath, ExcelWorksheetReadOptions? worksheet = null)
        {
            ArgumentNullException.ThrowIfNull(filePath);
            return EnumerateFileRows<T>(filePath, worksheet ?? _options.Worksheet);
        }

        // An iterator runs nothing until the first element is asked for, so the public methods check their arguments
        // and leave the iteration to these.
        private IEnumerable<T> EnumerateFileRows<T>(string filePath, ExcelWorksheetReadOptions worksheet)
        {
            using ExcelDataReader reader = ExcelDataReader.Create(filePath, BuildOptions(worksheet.HeaderMode));

            foreach (T item in EnumerateRows<T>(reader, worksheet))
            {
                yield return item;
            }
        }

        /// <param name="worksheet">Overrides <see cref="ExcelReaderOptions.Worksheet"/> for this read.</param>
        /// <remarks>
        /// Only copying a non-seekable <paramref name="fileStream"/> to a temp file is asynchronous: the parser has no async
        /// members, so reading the worksheet itself is synchronous.
        /// </remarks>
        public async ValueTask<T[]> GetExcelWorksheetAsync<T>(Stream fileStream, ExcelWorksheetReadOptions? worksheet = null, CancellationToken ct = default)
        {
            List<T> items = [];

            await foreach (T item in EnumerateExcelWorksheetAsync<T>(fileStream, worksheet, ct).ConfigureAwait(false))
            {
                items.Add(item);
            }

            return items.ToArray();
        }

        /// <param name="worksheet">Overrides <see cref="ExcelReaderOptions.Worksheet"/> for this read.</param>
        /// <remarks>
        /// Only copying a non-seekable <paramref name="fileStream"/> to a temp file is asynchronous: the parser has no async
        /// members, so reading the worksheet itself is synchronous.
        /// </remarks>
        public IAsyncEnumerable<T> EnumerateExcelWorksheetAsync<T>(Stream fileStream, ExcelWorksheetReadOptions? worksheet = null, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(fileStream);
            return EnumerateStreamRowsAsync<T>(fileStream, worksheet ?? _options.Worksheet, ct);
        }

        private async IAsyncEnumerable<T> EnumerateStreamRowsAsync<T>(Stream fileStream, ExcelWorksheetReadOptions worksheet, [EnumeratorCancellation] CancellationToken ct)
        {
            (Stream seekableStream, bool ownsStream) = await EnsureSeekableAsync(fileStream, ct).ConfigureAwait(false);

            try
            {
                ExcelWorkbookType workbookType = SniffWorkbookType(seekableStream);
                using ExcelDataReader reader = ExcelDataReader.Create(seekableStream, workbookType, BuildOptions(worksheet.HeaderMode));

                foreach (T item in EnumerateRows<T>(reader, worksheet))
                {
                    ct.ThrowIfCancellationRequested();
                    yield return item;
                }
            }
            finally
            {
                if (ownsStream)
                {
                    seekableStream.Dispose();
                }
            }
        }

        public static string[] GetSheetNames(string filePath)
        {
            ArgumentNullException.ThrowIfNull(filePath);

            using ExcelDataReader reader = ExcelDataReader.Create(filePath, new ExcelDataReaderOptions { ReadHiddenWorksheets = true });
            return reader.WorksheetNames.ToArray();
        }

        public static string[] GetSheetNames(Stream fileStream)
        {
            ArgumentNullException.ThrowIfNull(fileStream);

            (Stream seekableStream, bool ownsStream) = EnsureSeekable(fileStream);

            try
            {
                ExcelWorkbookType workbookType = SniffWorkbookType(seekableStream);
                using ExcelDataReader reader = ExcelDataReader.Create(seekableStream, workbookType, new ExcelDataReaderOptions { ReadHiddenWorksheets = true });
                return reader.WorksheetNames.ToArray();
            }
            finally
            {
                if (ownsStream)
                {
                    seekableStream.Dispose();
                }
            }
        }

        private static ExcelDataReaderOptions BuildOptions(HeaderMode headerMode) =>
            new()
            {
                Schema = headerMode == HeaderMode.NoHeader ? ExcelSchema.DynamicNoHeaders : ExcelSchema.Dynamic,
                ReadHiddenWorksheets = true
            };

        // Core routine over an already-created ExcelDataReader, shared by both the sync and the Stream-based
        // async overloads - Sylvan's parser has no async members of its own (ReadAsync/GetFieldValueAsync fall
        // through to DbDataReader's synchronous default implementation), so the mapping logic never changes
        // shape between sync and async; only how the underlying seekable stream was obtained differs.
        private IEnumerable<T> EnumerateRows<T>(ExcelDataReader reader, ExcelWorksheetReadOptions worksheet)
        {
            OpenSheet(reader, worksheet.SheetIndex, worksheet.SheetName);

            ColumnReader[] columnReaders = BuildColumnReaders(BuildPropertyByOrdinalMap<T>(reader, worksheet.HeaderMode));
            bool uses1904Dates = _mode1904.Equals(_dateModeField.GetValue(reader));
            TypeAccessor typeAccessor = TypeAccessor.Create(typeof(T));
            ObjectConstructor typeConstructorDelegate = ObjectActivator.CreateILConstructorDelegate<T>();
            bool hasCells = reader.FieldCount > 0;

            while (reader.Read())
            {
                if (reader.RowFieldCount == 0)
                {
                    continue;
                }

                hasCells = true;
                T item = (T)typeConstructorDelegate();

                foreach (ColumnReader column in columnReaders)
                {
                    object? value = ReadValue(reader, column, uses1904Dates);

                    // FastMember cannot assign a property that has no getter at all
                    if (column.Property.CanRead)
                    {
                        typeAccessor[item!, column.Property.Name] = value;
                    }
                    else
                    {
                        column.Property.SetValue(item, value);
                    }
                }

                yield return item;
            }

            // Without a header nothing is expected from a sheet that has no cell at all, such as the one written for an empty
            // source. With one to skip, its absence is reported: it is usually the wrong file or sheet.
            if (worksheet.HeaderMode == HeaderMode.SkipHeader && !hasCells)
            {
                throw new NotSupportedException("The worksheet has no header row to skip: it has no cell at all");
            }
        }

        private static void OpenSheet(ExcelDataReader reader, int? requestedSheetIndex, string? sheetName)
        {
            int sheetIndex = requestedSheetIndex ?? 0;

            if (reader.WorksheetCount < 1)
            {
                throw new NotSupportedException("No excel sheets have been found");
            }

            if (sheetName is not null)
            {
                if (!reader.TryOpenWorksheet(sheetName))
                {
                    throw new ArgumentOutOfRangeException(nameof(sheetName), sheetName, $"The workbook does not contain a worksheet named '{sheetName}'.");
                }

                return;
            }

            if (sheetIndex < 0 || sheetIndex >= reader.WorksheetCount)
            {
                throw new ArgumentOutOfRangeException(nameof(sheetIndex), sheetIndex, $"The workbook has {reader.WorksheetCount} worksheet(s).");
            }

            for (int i = 0; i < sheetIndex; ++i)
            {
                reader.NextResult();
            }
        }

        // The layout gives every column a name and a position (see ExcelFieldLayout). With a header the worksheet header
        // must have each column's name at its position; without one (or when the header row is skipped) the layout is trusted:
        // FieldCount is then only the width of the first row, so a column beyond it is still read, and is empty in the rows
        // that do not reach it.
        private static Dictionary<int, PropertyInfo> BuildPropertyByOrdinalMap<T>(ExcelDataReader reader, HeaderMode headerMode)
        {
            ExcelColumn[] columns = ExcelFieldLayout.Resolve<T>();
            int fieldCount = reader.FieldCount;

            Dictionary<int, PropertyInfo> map = [];

            for (int position = 0; position < columns.Length; ++position)
            {
                ExcelColumn column = columns[position];

                // A get-only property is never read. Its column is required only when the property itself carries [ExcelField],
                // which makes it part of the contract.
                bool isRequired = column.Property.SetMethod?.IsPublic == true || column.IsAttributed;

                if (headerMode == HeaderMode.HasHeader && isRequired)
                {
                    if (position >= fieldCount)
                    {
                        throw new NotSupportedException($"Property '{column.Property.Name}'{(column.Order is ushort order ? $" (Order = {order})" : string.Empty)} has no worksheet column left to read: the worksheet has only {fieldCount} column(s)");
                    }

                    string headerName = reader.GetName(position) ?? string.Empty;
                    if (!string.Equals(headerName, column.ColumnName, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new NotSupportedException($"Worksheet column {position + 1} should be '{column.ColumnName}' (property '{column.Property.Name}') but its header is '{headerName}'");
                    }
                }

                map.Add(position, column.Property);
            }

            return map;
        }

        private enum ValueKind { Convert, TimeSpan, DateTimeOffset, DateOnly, TimeOnly, Enum }

        // Everything about a column that only depends on its property type, resolved once per read
        // instead of once per cell.
        private sealed class ColumnReader(int ordinal, PropertyInfo property, bool isDateTime, ValueKind kind, Type underlyingType)
        {
            public int Ordinal { get; } = ordinal;
            public PropertyInfo Property { get; } = property;
            public bool IsDateTime { get; } = isDateTime;
            public ValueKind Kind { get; } = kind;
            public Type UnderlyingType { get; } = underlyingType;
            public object? DefaultValue { get; } = property.PropertyType.GetDefaultValue();
        }

        // A get-only property (e.g. a computed one) is written like any other, but there is nothing to assign on read:
        // its column is left unread. It is dropped here, after the ordinals are fixed, so the other columns keep their
        // positions.
        private static ColumnReader[] BuildColumnReaders(Dictionary<int, PropertyInfo> propertyByOrdinal) =>
            propertyByOrdinal
                .Where(entry => entry.Value.SetMethod?.IsPublic == true)
                .Select(entry =>
                {
                    Type propertyType = entry.Value.PropertyType;
                    Type underlyingType = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
                    return new ColumnReader(entry.Key, entry.Value, underlyingType == typeof(DateTime), ClassifyKind(underlyingType), underlyingType);
                })
                .ToArray();

        private static ValueKind ClassifyKind(Type underlyingType)
        {
            if (underlyingType == typeof(TimeSpan))
            {
                return ValueKind.TimeSpan;
            }

            if (underlyingType == typeof(DateTimeOffset))
            {
                return ValueKind.DateTimeOffset;
            }

            if (underlyingType == typeof(DateOnly))
            {
                return ValueKind.DateOnly;
            }

            if (underlyingType == typeof(TimeOnly))
            {
                return ValueKind.TimeOnly;
            }

            return underlyingType.IsEnum ? ValueKind.Enum : ValueKind.Convert;
        }

        private object? ReadValue(ExcelDataReader reader, ColumnReader column, bool uses1904Dates)
        {
            int ordinal = column.Ordinal;
            PropertyInfo property = column.Property;
            Type propertyType = property.PropertyType;
            Type underlyingType = column.UnderlyingType;

            // Stays null when the failure comes from reading the cell itself (e.g. a formula error cell),
            // so the catch never has to read the cell a second time.
            object? rawCellValue = null;

            try
            {
                if (reader.IsDBNull(ordinal))
                {
                    return column.DefaultValue;
                }

                bool isDateTimeProperty = column.IsDateTime;

                if (isDateTimeProperty && reader.GetExcelDataType(ordinal) == ExcelDataType.Numeric)
                {
                    return FromExcelSerial(reader.GetDouble(ordinal), uses1904Dates);
                }

                object cellValue = reader.GetValue(ordinal);
                rawCellValue = cellValue;

                // A date serial stored as text (e.g. "46096") converts like a numeric cell. Limited to the
                // OLE Automation date range, since DateTime.FromOADate throws outside it.
                if (isDateTimeProperty
                    && cellValue is string text
                    && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double oaDate)
                    && oaDate > OADateExclusiveMin && oaDate < OADateExclusiveMax)
                {
                    return FromExcelSerial(oaDate, uses1904Dates);
                }

                // ExcelWriter writes TimeSpan, DateTimeOffset and enums as invariant text, parsed explicitly here: ConvertTo cannot
                // convert to the first two, and for an enum it rejects numbers written as text, which is what a numeric cell
                // becomes here. Files from other programs can also hold the first two as numbers: days and date serials.
                return column.Kind switch
                {
                    ValueKind.TimeSpan => cellValue switch
                    {
                        int or double => FromExcelDays(Convert.ToDouble(cellValue, CultureInfo.InvariantCulture)),
                        _ => TimeSpan.Parse(Convert.ToString(cellValue, CultureInfo.InvariantCulture) ?? string.Empty, CultureInfo.InvariantCulture)
                    },
                    ValueKind.DateTimeOffset => cellValue switch
                    {
                        // A date serial has no offset: it takes the local one, like a date cell or a text without offset
                        int or double => new DateTimeOffset(FromExcelSerial(Convert.ToDouble(cellValue, CultureInfo.InvariantCulture), uses1904Dates)),
                        _ => DateTimeOffset.Parse(Convert.ToString(cellValue, CultureInfo.InvariantCulture) ?? string.Empty, CultureInfo.InvariantCulture)
                    },
                    ValueKind.DateOnly => cellValue switch
                    {
                        DateTime dateTime => DateOnly.FromDateTime(dateTime),
                        // Sylvan returns a whole number as an int, not as a double
                        int or double => DateOnly.FromDateTime(FromExcelSerial(Convert.ToDouble(cellValue, CultureInfo.InvariantCulture), uses1904Dates)),
                        _ => DateOnly.Parse(Convert.ToString(cellValue, CultureInfo.InvariantCulture) ?? string.Empty, CultureInfo.InvariantCulture)
                    },
                    ValueKind.TimeOnly => cellValue switch
                    {
                        DateTime dateTime => TimeOnly.FromDateTime(dateTime),
                        TimeSpan timeSpan => TimeOnly.FromTimeSpan(timeSpan),
                        int or double => TimeOnly.FromTimeSpan(FromExcelDays(Convert.ToDouble(cellValue, CultureInfo.InvariantCulture))),
                        _ => TimeOnly.Parse(Convert.ToString(cellValue, CultureInfo.InvariantCulture) ?? string.Empty, CultureInfo.InvariantCulture)
                    },
                    ValueKind.Enum => Enum.Parse(underlyingType, Convert.ToString(cellValue, CultureInfo.InvariantCulture) ?? string.Empty),
                    _ => RestoreWholeNumber(cellValue).ConvertTo(propertyType, CultureInfo.InvariantCulture),
                };
            }
            catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException or ArgumentException or ExcelFormulaException)
            {
                return _options.ConversionErrorHandler(new ExcelConversionError(property, reader.RowNumber, ordinal + 1, rawCellValue), ex);
            }
        }

        // A numeric cell is a double, and a whole one comes back as the long nearest to it: above 2^53 that can differ from
        // the number that was written, e.g. 123456789012344992 for 123456789012345000. The 15 digit form (what a double to
        // decimal conversion gives) replaces it only when it is the same double.
        private static object RestoreWholeNumber(object cellValue)
        {
            const long MaxExactWholeNumber = 1L << 53;

            // Beyond long.MaxValue the whole number comes back as a double
            if (cellValue is double large && large >= long.MaxValue && large <= ulong.MaxValue)
            {
                decimal roundedLarge = (decimal)large;

                return roundedLarge <= ulong.MaxValue && (double)roundedLarge == large ? (ulong)roundedLarge : cellValue;
            }

            if (cellValue is not long number || (number <= MaxExactWholeNumber && number >= -MaxExactWholeNumber))
            {
                return cellValue;
            }

            decimal rounded = (decimal)(double)number;

            return rounded >= long.MinValue && rounded <= long.MaxValue && (double)rounded == number
                ? (long)rounded
                : cellValue;
        }

        // In the 1900 date system Excel counts a 29 February 1900 (serial 60) that never existed, so from 1 January to
        // 28 February 1900 its serials are one lower than the OLE Automation dates DateTime.FromOADate expects.
        private static DateTime FromExcelSerial(double serial, bool uses1904Dates)
        {
            if (uses1904Dates)
            {
                return DateTime.FromOADate(serial + Date1904Offset);
            }

            return DateTime.FromOADate(serial >= 1 && serial < 60 ? serial + 1 : serial);
        }

        // TimeSpan.FromDays truncates, so many fractions of a day would come out a tick short, e.g. 00:12:59.9999999 for 13
        // minutes. Rounded to the millisecond, like DateTime.FromOADate does.
        private static TimeSpan FromExcelDays(double days) =>
            TimeSpan.FromMilliseconds(Math.Round(days * TimeSpan.MillisecondsPerDay));

        private static (Stream Stream, bool OwnsStream) EnsureSeekable(Stream stream)
        {
            if (stream.CanSeek)
            {
                return (stream, false);
            }

            string tempFilePath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            FileStream tempFileStream = new(tempFilePath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, bufferSize: 4096, FileOptions.DeleteOnClose);

            try
            {
                stream.CopyTo(tempFileStream);
            }
            catch
            {
                tempFileStream.Dispose();
                throw;
            }

            tempFileStream.Position = 0;

            return (tempFileStream, true);
        }

        private static async Task<(Stream Stream, bool OwnsStream)> EnsureSeekableAsync(Stream stream, CancellationToken ct)
        {
            if (stream.CanSeek)
            {
                return (stream, false);
            }

            string tempFilePath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            FileStream tempFileStream = new(tempFilePath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, ExcelColsXmlRewriter.DefaultBufferSize, FileOptions.DeleteOnClose);

            try
            {
                await stream.CopyToAsync(tempFileStream, 81920, ct).ConfigureAwait(false);
            }
            catch
            {
                tempFileStream.Dispose();
                throw;
            }

            tempFileStream.Position = 0;

            return (tempFileStream, true);
        }

        private static ExcelWorkbookType SniffWorkbookType(Stream seekableStream)
        {
            byte[] header = new byte[8];
            long originalPosition = seekableStream.Position;
            int read = ReadFully(seekableStream, header);
            seekableStream.Position = originalPosition;

            if (read >= 4 && header[0] == 0x50 && header[1] == 0x4B && header[2] == 0x03 && header[3] == 0x04)
            {
                return ContainsWorkbookBinEntry(seekableStream) ? ExcelWorkbookType.ExcelBinary : ExcelWorkbookType.ExcelXml;
            }

            if (read == 8 && header[0] == 0xD0 && header[1] == 0xCF && header[2] == 0x11 && header[3] == 0xE0
                && header[4] == 0xA1 && header[5] == 0xB1 && header[6] == 0x1A && header[7] == 0xE1)
            {
                return ExcelWorkbookType.Excel;
            }

            throw new NotSupportedException("The stream does not contain a recognized Excel file format.");
        }

        private static int ReadFully(Stream stream, byte[] buffer)
        {
            int totalRead = 0;
            while (totalRead < buffer.Length)
            {
                int read = stream.Read(buffer, totalRead, buffer.Length - totalRead);
                if (read == 0)
                {
                    break;
                }

                totalRead += read;
            }

            return totalRead;
        }

        private static bool ContainsWorkbookBinEntry(Stream seekableStream)
        {
            long originalPosition = seekableStream.Position;

            try
            {
                using ZipArchive archive = new(seekableStream, ZipArchiveMode.Read, leaveOpen: true);
                return archive.GetEntry("xl/workbook.bin") is not null;
            }
            finally
            {
                seekableStream.Position = originalPosition;
            }
        }
    }
}
