using System;
using System.IO;
using System.Linq;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Hector.PDF
{
    public static class PDFTextHelper
    {
        private static string[] ExtractPageTextsImpl(PdfDocument document)
        {
            using (document)
            {
                return document.GetPages().Select(page => ContentOrderTextExtractor.GetText(page)).ToArray();
            }
        }

        public static string[] ExtractPageTexts(Stream pdfStream)
        {
            return ExtractPageTextsImpl(PdfDocument.Open(pdfStream));
        }

        public static string[] ExtractPageTexts(string filePath)
        {
            PDFPathGuard.EnsureFileExists(filePath);
            return ExtractPageTextsImpl(PdfDocument.Open(filePath));
        }

        public static string[] ExtractPageTexts(byte[] fileContent)
        {
            return ExtractPageTextsImpl(PdfDocument.Open(fileContent));
        }

        public static string ExtractText(Stream pdfStream)
        {
            return string.Join(Environment.NewLine, ExtractPageTexts(pdfStream));
        }

        public static string ExtractText(string filePath)
        {
            return string.Join(Environment.NewLine, ExtractPageTexts(filePath));
        }

        public static string ExtractText(byte[] fileContent)
        {
            return string.Join(Environment.NewLine, ExtractPageTexts(fileContent));
        }
    }
}
