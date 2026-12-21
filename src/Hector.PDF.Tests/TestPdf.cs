using System.Linq;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Hector.PDF.Tests
{
    // Fixtures shared by the three test classes: documents built with PdfPig and read back with PdfPig,
    // so the assertions do not depend on the Hector helpers under test.
    internal static class TestPdf
    {
        // Each page gets a distinct width so the output can be told apart by page order.
        public static byte[] WithPageWidths(params double[] pageWidths)
        {
            using PdfDocumentBuilder builder = new();
            foreach (double width in pageWidths)
            {
                builder.AddPage(width, 400);
            }
            return builder.Build();
        }

        public static byte[] WithPageTexts(params string[] pageTexts)
        {
            using PdfDocumentBuilder builder = new();
            PdfDocumentBuilder.AddedFont font = builder.AddStandard14Font(Standard14Font.Helvetica);
            foreach (string text in pageTexts)
            {
                PdfPageBuilder page = builder.AddPage(400, 400);
                page.AddText(text, 12, new PdfPoint(25, 350), font);
            }
            return builder.Build();
        }

        // One page, one line of text per entry, from the top of the page downwards.
        public static byte[] WithLinesOnOnePage(params string[] lines)
        {
            using PdfDocumentBuilder builder = new();
            PdfDocumentBuilder.AddedFont font = builder.AddStandard14Font(Standard14Font.Helvetica);
            PdfPageBuilder page = builder.AddPage(400, 400);
            for (int index = 0; index < lines.Length; index++)
            {
                page.AddText(lines[index], 12, new PdfPoint(25, 350 - 30 * index), font);
            }
            return builder.Build();
        }

        public static double[] PageWidths(byte[] pdf)
        {
            using PdfDocument document = PdfDocument.Open(pdf);
            return document.GetPages().Select(p => p.Width).ToArray();
        }

        public static string[] PageTexts(byte[] pdf)
        {
            using PdfDocument document = PdfDocument.Open(pdf);
            return document.GetPages().Select(p => p.Text).ToArray();
        }
    }
}
