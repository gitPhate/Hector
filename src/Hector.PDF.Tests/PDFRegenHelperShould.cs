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
