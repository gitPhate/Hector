using System;
using System.IO;
using System.Threading.Tasks;
using UglyToad.PdfPig.Writer;

namespace Hector.PDF
{
    public static class PDFMergeHelper
    {
        public static byte[] MergePDFFiles(Stream[] streamList)
        {
            using MemoryStream outputStream = new();
            PdfMerger.Merge(streamList, outputStream);
            return outputStream.ToArray();
        }

        public static byte[] MergePDFFiles(string[] filePathList)
        {
            ArgumentNullException.ThrowIfNull(filePathList);
            PDFPathGuard.EnsureFilesExist(filePathList);
            return PdfMerger.Merge(filePathList);
        }

        public static byte[] MergePDFFiles(byte[][] fileContentList)
        {
            return PdfMerger.Merge(fileContentList);
        }

        public static async Task MergePDFFilesAsync(Stream[] streamList, string destFilePath)
        {
            await PDFBytesWriter.WriteAsync(MergePDFFiles(streamList), destFilePath).ConfigureAwait(false);
        }

        public static async Task MergePDFFilesAsync(string[] filePathList, string destFilePath)
        {
            await PDFBytesWriter.WriteAsync(MergePDFFiles(filePathList), destFilePath).ConfigureAwait(false);
        }

        public static async Task MergePDFFilesAsync(byte[][] fileContentList, string destFilePath)
        {
            await PDFBytesWriter.WriteAsync(MergePDFFiles(fileContentList), destFilePath).ConfigureAwait(false);
        }

        public static async Task MergePDFFilesAsync(Stream[] streamList, Stream destStream)
        {
            await PDFBytesWriter.WriteAsync(MergePDFFiles(streamList), destStream).ConfigureAwait(false);
        }

        public static async Task MergePDFFilesAsync(string[] filePathList, Stream destStream)
        {
            await PDFBytesWriter.WriteAsync(MergePDFFiles(filePathList), destStream).ConfigureAwait(false);
        }

        public static async Task MergePDFFilesAsync(byte[][] fileContentList, Stream destStream)
        {
            await PDFBytesWriter.WriteAsync(MergePDFFiles(fileContentList), destStream).ConfigureAwait(false);
        }
    }
}
