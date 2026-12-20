using System;
using System.IO;
using System.Threading.Tasks;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace Hector.PDF
{
    public static class PDFRegenHelper
    {
        private static byte[] RegeneratePDFImpl(Stream pdfStream)
        {
            using PdfDocument inputDocument = PdfDocument.Open(pdfStream);
            using MemoryStream outputStream = new();
            PdfDocumentBuilder.AddPageOptions pageOptions = new() { KeepAnnotations = true };

            using (PdfDocumentBuilder outputDocument = new(outputStream, false, PdfWriterType.ObjectInMemoryDedup))
            {
                for (int pageNumber = 1; pageNumber <= inputDocument.NumberOfPages; pageNumber++)
                {
                    outputDocument.AddPage(inputDocument, pageNumber, pageOptions);
                }

                outputDocument.Build();
            }

            return outputStream.ToArray();
        }

        public static async Task RegeneratePDFAsync(Stream pdfStream, Stream outputDocumentStream)
        {
            await PDFBytesWriter.WriteAsync(RegeneratePDFImpl(pdfStream), outputDocumentStream).ConfigureAwait(false);
        }

        public static Task<byte[]> RegeneratePDFAsync(Stream pdfStream)
        {
            try
            {
                return Task.FromResult(RegeneratePDFImpl(pdfStream));
            }
            catch (Exception ex)
            {
                return Task.FromException<byte[]>(ex);
            }
        }
    }
}
