using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;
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

        // PdfDocumentBuilder cannot author link annotations, so this is a hand-written PDF; PdfPig rebuilds the
        // xref table when offsets are off. pageLinks has one entry per page, listing the /A or /Dest of each link
        // on it; "{n}" stands for a reference to page n.
        public static byte[] WithLinks(string[][] pageLinks, string catalogEntries = "")
        {
            const int firstPageObject = 3;
            string Resolve(string text) => Regex.Replace(text, @"\{(\d+)\}", m => $"{firstPageObject + int.Parse(m.Groups[1].Value) - 1} 0 R");

            StringBuilder pages = new();
            StringBuilder annotations = new();
            int annotationObject = firstPageObject + pageLinks.Length;
            for (int index = 0; index < pageLinks.Length; index++)
            {
                int pageObject = firstPageObject + index;
                List<string> references = [];
                foreach (string link in pageLinks[index])
                {
                    references.Add($"{annotationObject} 0 R");
                    annotations.Append($"{annotationObject} 0 obj\n<< /Type /Annot /Subtype /Link /P {pageObject} 0 R /Rect [10 10 100 100] /Border [0 0 0] {Resolve(link)} >>\nendobj\n");
                    annotationObject++;
                }
                pages.Append($"{pageObject} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 400] /Annots [{string.Join(" ", references)}] >>\nendobj\n");
            }

            string kids = string.Join(" ", Enumerable.Range(firstPageObject, pageLinks.Length).Select(x => $"{x} 0 R"));
            string pdf =
                "%PDF-1.4\n" +
                $"1 0 obj\n<< /Type /Catalog /Pages 2 0 R {Resolve(catalogEntries)} >>\nendobj\n" +
                $"2 0 obj\n<< /Type /Pages /Kids [{kids}] /Count {pageLinks.Length} >>\nendobj\n" +
                pages +
                annotations +
                $"trailer\n<< /Root 1 0 R /Size {annotationObject} >>\n%%EOF\n";
            return Encoding.ASCII.GetBytes(pdf);
        }

        // Every page but the last links to the next one, like the "next" buttons of a slide deck.
        public static byte[] WithNextPageLinks(int pageCount)
        {
            return WithLinks(Enumerable.Range(1, pageCount)
                .Select(n => n < pageCount ? new[] { $"/A << /S /GoTo /D [{{{n + 1}}} /Fit] >>" } : [])
                .ToArray());
        }

        // One entry per link annotation, as "<page it is on>: <where it goes>".
        public static string[] Links(byte[] pdf)
        {
            using PdfDocument document = PdfDocument.Open(pdf);
            return document
                .GetPages()
                .SelectMany(page => page.GetAnnotations().Select(a => $"{page.Number}: {Describe(a.Action)}"))
                .ToArray();
        }

        private static string Describe(PdfAction? action)
        {
            return action switch
            {
                GoToAction goTo => $"GoTo {goTo.Destination.PageNumber} {goTo.Destination.Type}",
                GoToRAction goToR => $"GoToR {goToR.Filename} {goToR.Destination.PageNumber} {goToR.Destination.Type}",
                UriAction uri => $"URI {uri.Uri}",
                LaunchAction launch => $"Launch {launch.FileName}",
                _ => "unresolved",
            };
        }

        // Page objects written to the file, including any the page tree does not reach.
        public static int PageObjectCount(byte[] pdf)
        {
            return Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page(?![a-zA-Z])").Count;
        }

        // A one-page PDF whose text "Layered" belongs to an optional content group, object 5. The text is marked with
        // that layer, or with the membership dictionary when one is given. "{layer}" stands for a reference to the layer.
        public static byte[] WithLayer(string defaultConfiguration, string layerEntries = "", string? membership = null)
        {
            string Resolve(string text) => text.Replace("{layer}", "5 0 R");
            const string content = "/OC /marked BDC BT /F1 12 Tf 25 350 Td (Layered) Tj ET EMC";

            string pdf =
                "%PDF-1.5\n" +
                $"1 0 obj\n<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [5 0 R] /D << {Resolve(defaultConfiguration)} >> >> >>\nendobj\n" +
                "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 400] /Contents 4 0 R " +
                $"/Resources << /Properties << /marked {(membership is null ? 5 : 6)} 0 R >> /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> >>\nendobj\n" +
                $"4 0 obj\n<< /Length {content.Length} >>\nstream\n{content}\nendstream\nendobj\n" +
                $"5 0 obj\n<< /Type /OCG /Name (Secret) {layerEntries} >>\nendobj\n" +
                (membership is null ? "" : $"6 0 obj\n<< /Type /OCMD {Resolve(membership)} >>\nendobj\n") +
                "trailer\n<< /Root 1 0 R /Size 7 >>\n%%EOF\n";
            return Encoding.ASCII.GetBytes(pdf);
        }

        // Each entry hides the layered text when the document is opened: configuration, layer entries, membership.
        public static TheoryData<string, string, string?> HiddenLayers => new()
        {
            { "/OFF [{layer}]", "", null },
            { "/BaseState /OFF", "", null },
            { "/AS [<< /Event /View /Category [/View] /OCGs [{layer}] >>]", "/Usage << /View << /ViewState /OFF >> >>", null },
            { "", "", "/OCGs [{layer}] /P /AllOff" },
            { "", "", "/OCGs {layer} /P /AnyOff" },
            { "", "", "/VE [/Not {layer}]" },
        };

        // Layers that leave the text visible.
        public static TheoryData<string, string, string?> VisibleLayers => new()
        {
            { "", "", null },
            { "/OFF []", "", null },
            { "/BaseState /OFF /ON [{layer}]", "", null },
            { "/AS [<< /Event /Print /Category [/Print] /OCGs [{layer}] >>]", "/Usage << /Print << /PrintState /OFF >> >>", null },
            { "", "", "/OCGs [{layer}] /P /AllOn" },
            { "", "", "/VE [/Or {layer}]" },
        };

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
