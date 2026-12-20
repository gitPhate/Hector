using System.IO;
using System.Threading.Tasks;

namespace Hector.PDF
{
    // PdfPig builds documents in memory only; these write the finished bytes asynchronously.
    internal static class PDFBytesWriter
    {
        public static async Task WriteAsync(byte[] content, Stream destStream)
        {
            await destStream.WriteAsync(content, 0, content.Length).ConfigureAwait(false);
        }

        public static async Task WriteAsync(byte[] content, string destFilePath)
        {
            using FileStream destStream = new(destFilePath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true);
            await WriteAsync(content, destStream).ConfigureAwait(false);
        }
    }
}
