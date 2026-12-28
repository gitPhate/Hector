using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FluentAssertions;
using Hector.PDF;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Hector.PDF.Tests
{
    public class PDFRegenHelperShould
    {
        public enum RegenOutput { Stream, Bytes }

        public static TheoryData<RegenOutput> Outputs => new(RegenOutput.Stream, RegenOutput.Bytes);

        // The dispatcher is deliberately not async: the overload under test is called in the caller's frame,
        // so a synchronous throw would reach the test instead of ending up in the returned task.
        // `output` is the destination of the Stream overload and is left untouched by the Bytes one.
        static Task<byte[]> Regenerate(RegenOutput kind, Stream input, MemoryStream output)
        {
            return kind == RegenOutput.Stream
                ? ReadOutput(PDFRegenHelper.RegeneratePDFAsync(input, output), output)
                : PDFRegenHelper.RegeneratePDFAsync(input);
        }

        static async Task<byte[]> ReadOutput(Task regenerating, MemoryStream output)
        {
            await regenerating;
            return output.ToArray();
        }

        // PdfDocumentBuilder cannot author annotations, so the fixture is a hand-written one-page PDF
        // whose page carries a URI link annotation. PdfPig rebuilds the xref table when offsets are off.
        static MemoryStream CreatePdfWithLinkAnnotation(string uri)
        {
            string pdf =
                "%PDF-1.4\n" +
                "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n" +
                "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
                "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 400] /Annots [4 0 R] >>\nendobj\n" +
                $"4 0 obj\n<< /Type /Annot /Subtype /Link /Rect [10 10 100 100] /Border [0 0 0] /A << /S /URI /URI ({uri}) >> >>\nendobj\n" +
                "trailer\n<< /Root 1 0 R /Size 5 >>\n%%EOF\n";
            return new MemoryStream(Encoding.ASCII.GetBytes(pdf));
        }

        static string[] LinkUris(byte[] pdf)
        {
            using PdfDocument document = PdfDocument.Open(pdf);
            return document
                .GetPages()
                .SelectMany(p => p.GetHyperlinks())
                .Select(l => l.Uri!)
                .ToArray();
        }

        [Theory]
        [MemberData(nameof(Outputs))]
        public async Task RegeneratePDFAsync_AnnotatedPdf_KeepsAnnotations(RegenOutput kind)
        {
            // Arrange
            using MemoryStream input = CreatePdfWithLinkAnnotation("https://example.com/");
            using MemoryStream output = new();

            // Act
            byte[] result = await Regenerate(kind, input, output);

            // Assert
            LinkUris(result).Should().Equal("https://example.com/");
        }

        public static TheoryData<RegenOutput, string, string> InternalLinks
        {
            get
            {
                (string Catalog, string Link)[] kinds =
                [
                    ("", "/A << /S /GoTo /D [{2} /Fit] >>"),
                    ("", "/Dest [{2} /Fit]"),
                    ("/Dests << /chapter [{2} /Fit] >>", "/Dest /chapter"),
                    ("/Names << /Dests << /Names [(chapter) [{2} /Fit]] >> >>", "/Dest (chapter)"),
                    ("/Names << /Dests << /Names [(chapter) << /D [{2} /Fit] >>] >> >>", "/A << /S /GoTo /D (chapter) >>"),
                ];

                TheoryData<RegenOutput, string, string> data = new();
                foreach (RegenOutput output in Enum.GetValues<RegenOutput>())
                {
                    foreach ((string catalog, string link) in kinds)
                    {
                        data.Add(output, catalog, link);
                    }
                }
                return data;
            }
        }

        [Theory]
        [MemberData(nameof(InternalLinks))]
        public async Task RegeneratePDFAsync_LinkToAnotherPage_KeepsItOnTheSamePage(RegenOutput kind, string catalog, string link)
        {
            // Arrange
            using MemoryStream input = new(TestPdf.WithLinks([[link], []], catalog));
            using MemoryStream output = new();

            // Act
            byte[] result = await Regenerate(kind, input, output);

            // Assert
            TestPdf.Links(result).Should().Equal("1: GoTo 2 FitPage");
        }

        [Theory]
        [MemberData(nameof(Outputs))]
        public async Task RegeneratePDFAsync_LinksToOtherDocuments_KeepsThem(RegenOutput kind)
        {
            // Arrange
            byte[] source = TestPdf.WithLinks(
            [[
                "/A << /S /URI /URI (https://example.com/) >>",
                "/A << /S /GoToR /F (other.pdf) /D [4 /Fit] >>",
                "/A << /S /Launch /F (notes.txt) >>",
            ]]);
            using MemoryStream input = new(source);
            using MemoryStream output = new();

            // Act
            byte[] result = await Regenerate(kind, input, output);

            // Assert
            TestPdf.Links(result).Should().Equal("1: URI https://example.com/", "1: GoToR other.pdf 5 FitPage", "1: Launch notes.txt");
        }

        [Theory]
        [MemberData(nameof(Outputs))]
        public async Task RegeneratePDFAsync_PagesLinkingEachOther_WritesEachPageOnce(RegenOutput kind)
        {
            // Arrange
            using MemoryStream input = new(TestPdf.WithLinks([["/A << /S /GoTo /D [{2} /Fit] >>"], ["/Dest [{1} /Fit]"]]));
            using MemoryStream output = new();

            // Act
            byte[] result = await Regenerate(kind, input, output);

            // Assert
            TestPdf.Links(result).Should().Equal("1: GoTo 2 FitPage", "2: GoTo 1 FitPage");
            TestPdf.PageObjectCount(result).Should().Be(2);
        }

        // Long enough to overflow the stack if copying a link followed it to its page.
        [Fact]
        public async Task RegeneratePDFAsync_LongChainOfLinks_KeepsEveryLink()
        {
            // Arrange
            using MemoryStream input = new(TestPdf.WithNextPageLinks(3000));

            // Act
            byte[] result = await PDFRegenHelper.RegeneratePDFAsync(input);

            // Assert
            TestPdf.Links(result).Should().HaveCount(2999).And.EndWith("2999: GoTo 3000 FitPage");
        }

        [Theory]
        [InlineData("[null /Fit]")]
        [InlineData("[7 /Fit]")]
        public async Task RegeneratePDFAsync_LinkToNoPageOfTheDocument_DropsIt(string destination)
        {
            // Arrange
            using MemoryStream input = new(TestPdf.WithLinks([[$"/A << /S /GoTo /D {destination} >>"]]));

            // Act
            byte[] result = await PDFRegenHelper.RegeneratePDFAsync(input);

            // Assert
            TestPdf.Links(result).Should().BeEmpty();
        }

        [Theory]
        [MemberData(nameof(TestPdf.HiddenLayers), MemberType = typeof(TestPdf))]
        public async Task RegeneratePDFAsync_HiddenLayer_ThrowsNotSupportedExceptionAndWritesNothing(string configuration, string layerEntries, string? membership)
        {
            // Arrange
            byte[] source = TestPdf.WithLayer(configuration, layerEntries, membership);
            using MemoryStream output = new();

            foreach (RegenOutput kind in Enum.GetValues<RegenOutput>())
            {
                using MemoryStream input = new(source);

                // Act
                Func<Task> regenerating = () => Regenerate(kind, input, output);

                // Assert
                await regenerating.Should().ThrowAsync<NotSupportedException>().WithMessage("*layers hidden by default*");
            }
            output.Length.Should().Be(0);
        }

        [Theory]
        [MemberData(nameof(TestPdf.VisibleLayers), MemberType = typeof(TestPdf))]
        public async Task RegeneratePDFAsync_VisibleLayer_KeepsItsText(string configuration, string layerEntries, string? membership)
        {
            // Arrange
            using MemoryStream input = new(TestPdf.WithLayer(configuration, layerEntries, membership));

            // Act
            byte[] result = await PDFRegenHelper.RegeneratePDFAsync(input);

            // Assert
            TestPdf.PageTexts(result).Should().Equal("Layered");
        }

        [Theory]
        [MemberData(nameof(Outputs))]
        public async Task RegeneratePDFAsync_ThreePages_PreservesPageCountAndOrder(RegenOutput kind)
        {
            // Arrange
            using MemoryStream input = new(TestPdf.WithPageWidths(150, 250, 350));
            using MemoryStream output = new();

            // Act
            byte[] result = await Regenerate(kind, input, output);

            // Assert
            TestPdf.PageWidths(result).Should().Equal(150, 250, 350);
        }

        [Theory]
        [MemberData(nameof(Outputs))]
        public async Task RegeneratePDFAsync_ThreePages_KeepsTextOfEachPage(RegenOutput kind)
        {
            // Arrange
            using MemoryStream input = new(TestPdf.WithPageTexts("First", "Second", "Third"));
            using MemoryStream output = new();

            // Act
            byte[] result = await Regenerate(kind, input, output);

            // Assert
            TestPdf.PageTexts(result).Should().Equal("First", "Second", "Third");
        }

        [Fact]
        public async Task RegeneratePDFAsync_DuplicatedPages_ReturnsSmallerDocument()
        {
            // Arrange
            using PdfDocumentBuilder builder = new();
            PdfDocumentBuilder.AddedFont font = builder.AddStandard14Font(Standard14Font.Helvetica);
            PdfPageBuilder page = builder.AddPage(400, 400);
            page.AddText(new string('x', 2000), 12, new PdfPoint(25, 350), font);
            byte[] singlePage = builder.Build();
            byte[] duplicated = PDFMergeHelper.MergePDFFiles(Enumerable.Repeat(singlePage, 10).ToArray());
            using MemoryStream input = new(duplicated);

            // Act
            byte[] result = await PDFRegenHelper.RegeneratePDFAsync(input);

            // Assert
            TestPdf.PageWidths(result).Should().HaveCount(10);
            result.Length.Should().BeLessThan(duplicated.Length);
        }

        [Theory]
        [MemberData(nameof(Outputs))]
        public async Task RegeneratePDFAsync_InvalidPdf_ReturnsFaultedTaskAndWritesNothing(RegenOutput kind)
        {
            // Arrange
            using MemoryStream invalid = new(Encoding.UTF8.GetBytes("not a pdf"));
            using MemoryStream output = new();
            Task<byte[]> regenerating = Task.FromResult(Array.Empty<byte>());

            // Act
            Action starting = () => regenerating = Regenerate(kind, invalid, output);

            // Assert
            starting.Should().NotThrow();
            Func<Task> awaiting = () => regenerating;
            await awaiting.Should().ThrowAsync<PdfDocumentFormatException>();
            output.Length.Should().Be(0);
        }

        [Theory]
        [MemberData(nameof(Outputs))]
        public async Task RegeneratePDFAsync_ValidPdf_LeavesStreamsOpen(RegenOutput kind)
        {
            // Arrange
            using MemoryStream input = new(TestPdf.WithPageWidths(100));
            using MemoryStream output = new();

            // Act
            await Regenerate(kind, input, output);

            // Assert
            input.CanRead.Should().BeTrue();
            output.CanWrite.Should().BeTrue();
        }
    }
}
