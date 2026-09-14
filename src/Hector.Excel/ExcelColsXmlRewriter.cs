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
        private const string SheetDataMarker = "<sheetData>";

        public static async Task RezipWithColumnWidthsAsync(Stream source, Stream destination, double[] widths, CancellationToken ct)
        {
            using ZipArchive sourceArchive = new(source, ZipArchiveMode.Read, leaveOpen: true);
            using ZipArchive destinationArchive = new(destination, ZipArchiveMode.Create, leaveOpen: true);

            string worksheetEntryName = FindWorksheetEntryName(sourceArchive.Entries);
            string colsXml = BuildColsXml(widths);

            foreach (ZipArchiveEntry sourceEntry in sourceArchive.Entries)
            {
                ZipArchiveEntry destinationEntry = destinationArchive.CreateEntry(sourceEntry.FullName, CompressionLevel.Fastest);

                if (sourceEntry.FullName == worksheetEntryName)
                {
                    await CopyWithColsInjectedAsync(sourceEntry, destinationEntry, colsXml, ct).ConfigureAwait(false);
                }
                else
                {
                    using Stream sourceStream = sourceEntry.Open();
                    using Stream destinationStream = destinationEntry.Open();
                    await sourceStream.CopyToAsync(destinationStream, 81920, ct).ConfigureAwait(false);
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

        private static async Task CopyWithColsInjectedAsync(ZipArchiveEntry sourceEntry, ZipArchiveEntry destinationEntry, string colsXml, CancellationToken ct)
        {
            string xml;

            using (Stream sourceStream = sourceEntry.Open())
            using (StreamReader reader = new(sourceStream, Encoding.UTF8))
            {
                xml = await reader.ReadToEndAsync().ConfigureAwait(false);
            }

            int index = xml.IndexOf(SheetDataMarker, StringComparison.Ordinal);
            if (index < 0)
            {
                throw new InvalidOperationException("Could not find '<sheetData>' in the worksheet XML to inject column widths before.");
            }

            string patched = xml.Substring(0, index) + colsXml + xml.Substring(index);
            byte[] bytes = Encoding.UTF8.GetBytes(patched);

            using Stream destinationStream = destinationEntry.Open();
            await destinationStream.WriteAsync(bytes, 0, bytes.Length, ct).ConfigureAwait(false);
        }

        private static string BuildColsXml(double[] widths)
        {
            if (widths.Length == 0)
            {
                return "";
            }

            StringBuilder builder = new StringBuilder("<cols>");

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
