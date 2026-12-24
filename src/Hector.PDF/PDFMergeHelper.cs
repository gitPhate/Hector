using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace Hector.PDF
{
    public static class PDFMergeHelper
    {
        public static byte[] MergePDFFiles(Stream[] streamList)
        {
            ArgumentNullException.ThrowIfNull(streamList);
            List<PdfDocument> documents = new(streamList.Length);
            try
            {
                foreach (Stream stream in streamList)
                {
                    documents.Add(PdfDocument.Open(stream));
                }

                documents.ForEach(PDFLayerGuard.EnsureNoHiddenLayers);

                using MemoryStream outputStream = new();
                using (PdfDocumentBuilder outputDocument = new(outputStream, false, PdfWriterType.Default, documents.Max(x => x.Version)))
                {
                    foreach (PdfDocument document in documents)
                    {
                        PDFPageCopier.AddAllPages(outputDocument, document);
                    }
                }

                return outputStream.ToArray();
            }
            finally
            {
                documents.ForEach(x => x.Dispose());
            }
        }

        public static byte[] MergePDFFiles(string[] filePathList)
        {
            ArgumentNullException.ThrowIfNull(filePathList);
            PDFPathGuard.EnsureFilesExist(filePathList);
            List<Stream> streams = new(filePathList.Length);
            try
            {
                foreach (string filePath in filePathList)
                {
                    streams.Add(new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                }

                return MergePDFFiles(streams.ToArray());
            }
            finally
            {
                streams.ForEach(x => x.Dispose());
            }
        }

        public static byte[] MergePDFFiles(byte[][] fileContentList)
        {
            ArgumentNullException.ThrowIfNull(fileContentList);
            return MergePDFFiles(Array.ConvertAll(fileContentList, x => (Stream)new MemoryStream(x, writable: false)));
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
