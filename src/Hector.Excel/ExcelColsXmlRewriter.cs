using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Excel
{
    /// <summary>
    /// Patches exact column widths into an already-written XLSX by copying every zip entry across
    /// unchanged except the worksheet part, where a hand-written &lt;cols&gt; element is spliced in
    /// right before &lt;sheetData&gt;. SpreadCheetah's own column-XML writer is internal to that
    /// package, so this class writes the (deliberately minimal - width only) fragment itself.
    /// </summary>
    internal static class ExcelColsXmlRewriter
    {
        // No closing angle bracket on purpose: an empty worksheet is serialized as the self-closing
        // &lt;sheetData /&gt;, and the <cols> fragment goes before the element in both forms.
        private static readonly byte[] SheetDataMarker = Encoding.ASCII.GetBytes("<sheetData");

        internal const int DefaultBufferSize = 81920;

        public static Task RezipWithColumnWidthsAsync(Stream source, Stream destination, double[] widths, CancellationToken ct) =>
            RezipWithColumnWidthsAsync(source, destination, widths, DefaultBufferSize, ct);

        internal static async Task RezipWithColumnWidthsAsync(Stream source, Stream destination, double[] widths, int bufferSize, CancellationToken ct)
        {
            using ZipArchive sourceArchive = new(source, ZipArchiveMode.Read, leaveOpen: true);
            using ZipArchive destinationArchive = new(destination, ZipArchiveMode.Create, leaveOpen: true);

            string worksheetEntryName = FindWorksheetEntryName(sourceArchive.Entries);
            byte[] colsBytes = Encoding.ASCII.GetBytes(BuildColsXml(widths));

            foreach (ZipArchiveEntry sourceEntry in sourceArchive.Entries)
            {
                ZipArchiveEntry destinationEntry = destinationArchive.CreateEntry(sourceEntry.FullName, CompressionLevel.Optimal);

                if (sourceEntry.FullName == worksheetEntryName)
                {
                    await CopyWithColsInjectedAsync(sourceEntry, destinationEntry, colsBytes, bufferSize, ct).ConfigureAwait(false);
                }
                else
                {
                    using Stream sourceStream = sourceEntry.Open();
                    using Stream destinationStream = destinationEntry.Open();
                    await sourceStream.CopyToAsync(destinationStream, bufferSize, ct).ConfigureAwait(false);
                }
            }
        }

        private static string FindWorksheetEntryName(IEnumerable<ZipArchiveEntry> entries)
        {
            foreach (ZipArchiveEntry entry in entries)
            {
                if (entry.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal))
                {
                    return entry.FullName;
                }
            }

            throw new InvalidOperationException("Could not find the worksheet XML entry ('xl/worksheets/*.xml') to inject exact column widths into.");
        }

        /// <summary>
        /// Streams the worksheet part through a fixed-size window. The marker is ASCII and UTF-8 never
        /// produces ASCII bytes inside multibyte sequences, so the scan works on the raw bytes and the
        /// output is byte-identical to the input outside the splice point. The last
        /// <c>marker.Length - 1</c> bytes of each window are held back in case the marker straddles it.
        /// </summary>
        private static async Task CopyWithColsInjectedAsync(ZipArchiveEntry sourceEntry, ZipArchiveEntry destinationEntry, byte[] colsBytes, int bufferSize, CancellationToken ct)
        {
            int holdback = SheetDataMarker.Length - 1;
            byte[] buffer = new byte[bufferSize + holdback];
            int filled = 0;

            using Stream sourceStream = sourceEntry.Open();
            using Stream destinationStream = destinationEntry.Open();

            while (true)
            {
                int read = await sourceStream.ReadAsync(buffer, filled, bufferSize, ct).ConfigureAwait(false);
                filled += read;

                int index = GetIndexOfMarker(buffer, filled);
                if (index >= 0)
                {
                    await destinationStream.WriteAsync(buffer, 0, index, ct).ConfigureAwait(false);
                    await destinationStream.WriteAsync(colsBytes, 0, colsBytes.Length, ct).ConfigureAwait(false);
                    await destinationStream.WriteAsync(buffer, index, filled - index, ct).ConfigureAwait(false);
                    await sourceStream.CopyToAsync(destinationStream, bufferSize, ct).ConfigureAwait(false);
                    return;
                }

                if (read == 0)
                {
                    throw new InvalidOperationException("Could not find '<sheetData' in the worksheet XML to inject column widths before.");
                }

                // No marker starts before this point (one would have fitted inside the window), so these bytes are safe to emit.
                int safe = Math.Max(0, filled - holdback);
                await destinationStream.WriteAsync(buffer, 0, safe, ct).ConfigureAwait(false);
                Buffer.BlockCopy(buffer, safe, buffer, 0, filled - safe);
                filled -= safe;
            }
        }

        private static int GetIndexOfMarker(byte[] buffer, int length)
        {
            for (int i = 0; i <= length - SheetDataMarker.Length; ++i)
            {
                int j = 0;
                while (j < SheetDataMarker.Length && buffer[i + j] == SheetDataMarker[j])
                {
                    ++j;
                }

                if (j == SheetDataMarker.Length)
                {
                    return i;
                }
            }

            return -1;
        }

        private static string BuildColsXml(double[] widths)
        {
            if (widths.Length == 0)
            {
                return string.Empty;
            }

            StringBuilder builder = new("<cols>");

            for (int i = 0; i < widths.Length; ++i)
            {
                int column = i + 1;
                builder
                    .Append("<col min=\"").Append(column.ToString(CultureInfo.InvariantCulture))
                    .Append("\" max=\"").Append(column.ToString(CultureInfo.InvariantCulture))
                    .Append("\" width=\"").Append(widths[i].ToString(CultureInfo.InvariantCulture))
                    .Append("\" customWidth=\"1\"/>");
            }

            builder.Append("</cols>");
            return builder.ToString();
        }
    }
}
