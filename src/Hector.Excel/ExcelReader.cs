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

        /// <param name="worksheet">Overrides <see cref="ExcelReaderOptions.Worksheet"/> for this read.</param>
        public T[] GetExcelWorksheet<T>(string filePath, ExcelWorksheetReadOptions? worksheet = null) =>
            EnumerateExcelWorksheet<T>(filePath, worksheet).ToArray();

        /// <param name="worksheet">Overrides <see cref="ExcelReaderOptions.Worksheet"/> for this read.</param>
        public IEnumerable<T> EnumerateExcelWorksheet<T>(string filePath, ExcelWorksheetReadOptions? worksheet = null)
        {
            worksheet ??= _options.Worksheet;
            using ExcelDataReader reader = ExcelDataReader.Create(filePath, BuildOptions(worksheet.HeaderMode));

            foreach (T item in EnumerateRows<T>(reader, worksheet))
            {
                yield return item;
            }
        }

        /// <param name="worksheet">Overrides <see cref="ExcelReaderOptions.Worksheet"/> for this read.</param>
        public ValueTask<T[]> GetExcelWorksheetAsync<T>(Stream fileStream, ExcelWorksheetReadOptions? worksheet = null, CancellationToken ct = default) =>
            EnumerateExcelWorksheetAsync<T>(fileStream, worksheet, ct).ToArrayAsync(ct);

        /// <param name="worksheet">Overrides <see cref="ExcelReaderOptions.Worksheet"/> for this read.</param>
        public async IAsyncEnumerable<T> EnumerateExcelWorksheetAsync<T>(Stream fileStream, ExcelWorksheetReadOptions? worksheet = null, [EnumeratorCancellation] CancellationToken ct = default)
        {
            worksheet ??= _options.Worksheet;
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
            using ExcelDataReader reader = ExcelDataReader.Create(filePath, new ExcelDataReaderOptions { ReadHiddenWorksheets = true });
            return [.. reader.WorksheetNames];
        }

        public static string[] GetSheetNames(Stream fileStream)
        {
            (Stream seekableStream, bool ownsStream) = EnsureSeekable(fileStream);

            try
            {
                ExcelWorkbookType workbookType = SniffWorkbookType(seekableStream);
                using ExcelDataReader reader = ExcelDataReader.Create(seekableStream, workbookType, new ExcelDataReaderOptions { ReadHiddenWorksheets = true });
                return [.. reader.WorksheetNames];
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

            Dictionary<int, PropertyInfo> propertyByOrdinal = BuildPropertyByOrdinalMap<T>(reader, worksheet.HeaderMode);
            TypeAccessor typeAccessor = TypeAccessor.Create(typeof(T));
            Func<object[], object> typeConstructorDelegate = ObjectActivator.CreateConstructorDelegate(typeof(T));
            object[] emptyConstructorArgs = [];

            while (reader.Read())
            {
                if (reader.RowFieldCount == 0)
                {
                    break;
                }

                T item = (T)typeConstructorDelegate(emptyConstructorArgs);

                foreach (KeyValuePair<int, PropertyInfo> entry in propertyByOrdinal)
                {
                    object? value = ReadValue(reader, entry.Key, entry.Value);
                    typeAccessor[item!, entry.Value.Name] = value;
                }

                yield return item;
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

        private static Dictionary<int, PropertyInfo> BuildPropertyByOrdinalMap<T>(ExcelDataReader reader, HeaderMode headerMode)
        {
            PropertyInfo[] properties = typeof(T).GetHierarchicalOrderedPropertyList();
            bool hasAttributes = typeof(T).HasPropertyAttribute<ExcelFieldAttribute>();
            int fieldCount = reader.FieldCount;

            Dictionary<int, PropertyInfo> map = [];

            if (hasAttributes)
            {
                (PropertyInfo Prop, ExcelFieldAttribute Attrib)[] attributesData =
                    properties
                        .Select(x => (Prop: x, Attrib: x.GetCustomAttribute<ExcelFieldAttribute>()))
                        .Where(x => x.Attrib is not null)
                        .Select(x => (x.Prop, Attrib: x.Attrib!))
                        .OrderBy(x => x.Attrib.Order)
                        .ToArray();

                Dictionary<string, int> ordinalByHeaderName = new(StringComparer.OrdinalIgnoreCase);
                HashSet<string> duplicateHeaderNames = new(StringComparer.OrdinalIgnoreCase);
                if (headerMode == HeaderMode.HasHeader && attributesData.Any(x => x.Attrib.Order < 0))
                {
                    for (int i = 0; i < fieldCount; ++i)
                    {
                        string headerName = reader.GetName(i);
                        if (!ordinalByHeaderName.ContainsKey(headerName))
                        {
                            ordinalByHeaderName.Add(headerName, i);
                        }
                        else
                        {
                            duplicateHeaderNames.Add(headerName);
                        }
                    }
                }

                // Order is a sort key, not a column number: ordered properties are read positionally by rank
                int rank = 0;
                PropertyInfo? previousOrdered = null;

                foreach ((PropertyInfo propertyInfo, ExcelFieldAttribute attribute) in attributesData)
                {
                    string columnName = attribute.ColumnName.ToNullIfBlank() ?? propertyInfo.Name;
                    int ordinal;

                    if (attribute.Order >= 0)
                    {
                        if (previousOrdered is not null && previousOrdered.GetCustomAttribute<ExcelFieldAttribute>()!.Order == attribute.Order)
                        {
                            throw new NotSupportedException($"Properties '{previousOrdered.Name}' and '{propertyInfo.Name}' both declare Order = {attribute.Order}");
                        }

                        ordinal = rank++;
                        previousOrdered = propertyInfo;

                        if (ordinal >= fieldCount)
                        {
                            throw new NotSupportedException($"Property '{propertyInfo.Name}' (Order = {attribute.Order}) has no worksheet column left to read: the worksheet has only {fieldCount} column(s)");
                        }
                    }
                    else if (headerMode != HeaderMode.HasHeader)
                    {
                        throw new NotSupportedException("Unable to map the excel file, no order is given to the properties and no header is specified in the excel file");
                    }
                    else if (!ordinalByHeaderName.TryGetValue(columnName, out ordinal))
                    {
                        throw new NotSupportedException($"Column '{columnName}' declared by property '{propertyInfo.Name}' was not found in the worksheet");
                    }
                    else if (duplicateHeaderNames.Contains(columnName))
                    {
                        throw new NotSupportedException($"Column '{columnName}' declared by property '{propertyInfo.Name}' appears more than once in the worksheet header");
                    }

                    if (map.TryGetValue(ordinal, out PropertyInfo? existing))
                    {
                        throw new NotSupportedException($"Properties '{existing.Name}' and '{propertyInfo.Name}' both map to worksheet column {ordinal + 1}");
                    }

                    map.Add(ordinal, propertyInfo);
                }

                return map;
            }

            if (headerMode == HeaderMode.HasHeader)
            {
                Dictionary<string, PropertyInfo> propertiesByName = properties.ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < fieldCount; ++i)
                {
                    string columnName = reader.GetName(i);

                    // A blank header (e.g. a spacer column) has no property to map to: skip it and its data
                    if (columnName.IsNullOrBlankString())
                    {
                        continue;
                    }

                    PropertyInfo property =
                        propertiesByName.GetValueOrDefault(columnName)
                        ?? throw new NotSupportedException($"No properties found by name {columnName}");

                    map[i] = property;
                }

                return map;
            }

            for (int i = 0; i < properties.Length; ++i)
            {
                map[i] = properties[i];
            }

            return map;
        }

        private object? ReadValue(ExcelDataReader reader, int ordinal, PropertyInfo property)
        {
            Type propertyType = property.PropertyType;

            try
            {
                if (reader.IsDBNull(ordinal))
                {
                    return propertyType.GetDefaultValue();
                }

                bool isDateTimeProperty = _options.DateTimeTypes.Contains(propertyType);

                if (isDateTimeProperty && reader.GetExcelDataType(ordinal) == ExcelDataType.Numeric)
                {
                    return DateTime.FromOADate(reader.GetDouble(ordinal));
                }

                object cellValue = reader.GetValue(ordinal);

                // A date serial stored as text (e.g. "46096") converts like a numeric cell. Limited to the
                // OLE Automation date range, since DateTime.FromOADate throws outside it.
                if (isDateTimeProperty
                    && cellValue is string text
                    && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double oaDate)
                    && oaDate > OADateExclusiveMin && oaDate < OADateExclusiveMax)
                {
                    return DateTime.FromOADate(oaDate);
                }

                // Guid/TimeSpan/DateTimeOffset/enum are written as invariant text (ExcelValueMapper.ToCell)
                // but none of them are IConvertible.ToType targets, so Convert.ChangeType (inside ConvertTo)
                // throws InvalidCastException for all four - parse them explicitly instead of losing the value.
                Type underlyingType = Nullable.GetUnderlyingType(propertyType) ?? propertyType;

                if (underlyingType == typeof(Guid))
                {
                    return Guid.Parse(Convert.ToString(cellValue, CultureInfo.InvariantCulture) ?? string.Empty);
                }

                if (underlyingType == typeof(TimeSpan))
                {
                    return TimeSpan.Parse(Convert.ToString(cellValue, CultureInfo.InvariantCulture) ?? string.Empty, CultureInfo.InvariantCulture);
                }

                if (underlyingType == typeof(DateTimeOffset))
                {
                    return DateTimeOffset.Parse(Convert.ToString(cellValue, CultureInfo.InvariantCulture) ?? string.Empty, CultureInfo.InvariantCulture);
                }

                if (underlyingType.IsEnum)
                {
                    return Enum.Parse(underlyingType, Convert.ToString(cellValue, CultureInfo.InvariantCulture) ?? string.Empty);
                }

                return cellValue.ConvertTo(propertyType);
            }
            catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException or ArgumentException)
            {
                object? cellValue = reader.GetValue(ordinal);
                return _options.ConversionErrorHandler(new ExcelConversionError(property, reader.RowNumber, ordinal + 1, cellValue), ex);
            }
        }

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
            FileStream tempFileStream = new(tempFilePath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, bufferSize: 4096, FileOptions.Asynchronous | FileOptions.DeleteOnClose);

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
