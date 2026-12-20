using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FluentAssertions;
using Hector.PDF;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Writer;

namespace Hector.PDF.Tests
{
    public class PDFRegenHelperShould
    {
        // Each page gets a distinct width so the regenerated output can be told apart by page order,
        // without needing real page content or a text-extraction library.
        static MemoryStream CreatePdf(params double[] pageWidths)
        {
            using PdfDocumentBuilder builder = new();
            foreach (double width in pageWidths)
            {
                builder.AddPage(width, 400);
            }
            return new MemoryStream(builder.Build());
        }

        static double[] PageWidths(byte[] pdf)
        {
            using PdfDocument document = PdfDocument.Open(pdf);
            return document.GetPages().Select(p => p.Width).ToArray();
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

        [Fact]
        public async Task RegeneratePDFAsync_AnnotatedPdfStreamDestination_KeepsAnnotations()
        {
            // Arrange
            using MemoryStream input = CreatePdfWithLinkAnnotation("https://example.com/");
            using MemoryStream output = new();

            // Act
            await PDFRegenHelper.RegeneratePDFAsync(input, output);

            // Assert
            LinkUris(output.ToArray()).Should().Equal("https://example.com/");
        }

        [Fact]
        public async Task RegeneratePDFAsync_AnnotatedPdfBytesResult_KeepsAnnotations()
        {
            // Arrange
            using MemoryStream input = CreatePdfWithLinkAnnotation("https://example.com/");

            // Act
            byte[] result = await PDFRegenHelper.RegeneratePDFAsync(input);

            // Assert
            LinkUris(result).Should().Equal("https://example.com/");
        }

        [Fact]
        public async Task RegeneratePDFAsync_DuplicatedPages_StoresIdenticalObjectsOnce()
        {
            // Arrange
            using PdfDocumentBuilder builder = new();
            PdfDocumentBuilder.AddedFont font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
            PdfPageBuilder page = builder.AddPage(400, 400);
            page.AddText(new string('x', 2000), 12, new UglyToad.PdfPig.Core.PdfPoint(25, 350), font);
            byte[] singlePage = builder.Build();
            byte[] duplicated = PDFMergeHelper.MergePDFFiles(Enumerable.Repeat(singlePage, 10).ToArray());
            using MemoryStream input = new(duplicated);

            // Act
            byte[] result = await PDFRegenHelper.RegeneratePDFAsync(input);

            // Assert
            PageWidths(result).Should().HaveCount(10);
            result.Length.Should().BeLessThan(duplicated.Length);
        }

        [Fact]
        public async Task RegeneratePDFAsync_ThreePagesStreamDestination_PreservesPageCountAndOrder()
        {
            // Arrange
            using MemoryStream input = CreatePdf(150, 250, 350);
            using MemoryStream output = new();

            // Act
            await PDFRegenHelper.RegeneratePDFAsync(input, output);

            // Assert
            PageWidths(output.ToArray()).Should().Equal(150, 250, 350);
        }

        [Fact]
        public async Task RegeneratePDFAsync_ThreePagesBytesResult_PreservesPageCountAndOrder()
        {
            // Arrange
            using MemoryStream input = CreatePdf(150, 250, 350);

            // Act
            byte[] result = await PDFRegenHelper.RegeneratePDFAsync(input);

            // Assert
            PageWidths(result).Should().Equal(150, 250, 350);
        }

        [Fact]
        public async Task RegeneratePDFAsync_InvalidPdfStreamDestination_ThrowsPdfDocumentFormatException()
        {
            // Arrange
            using MemoryStream invalid = new(Encoding.UTF8.GetBytes("not a pdf"));
            using MemoryStream output = new();

            // Act
            Func<Task> regenerating = () => PDFRegenHelper.RegeneratePDFAsync(invalid, output);

            // Assert
            await regenerating.Should().ThrowAsync<PdfDocumentFormatException>();
            output.Length.Should().Be(0);
        }

        [Fact]
        public async Task RegeneratePDFAsync_InvalidPdfBytesResult_ThrowsPdfDocumentFormatException()
        {
            // Arrange
            using MemoryStream invalid = new(Encoding.UTF8.GetBytes("not a pdf"));

            // Act
            Func<Task> regenerating = () => PDFRegenHelper.RegeneratePDFAsync(invalid);

            // Assert
            await regenerating.Should().ThrowAsync<PdfDocumentFormatException>();
        }

        [Fact]
        public async Task RegeneratePDFAsync_InvalidPdfStreamDestination_ReturnsFaultedTask()
        {
            // Arrange
            using MemoryStream invalid = new(Encoding.UTF8.GetBytes("not a pdf"));
            using MemoryStream output = new();
            Task regenerating = Task.CompletedTask;

            // Act
            Action starting = () => regenerating = PDFRegenHelper.RegeneratePDFAsync(invalid, output);

            // Assert
            starting.Should().NotThrow();
            Func<Task> awaiting = () => regenerating;
            await awaiting.Should().ThrowAsync<PdfDocumentFormatException>();
        }

        [Fact]
        public async Task RegeneratePDFAsync_InvalidPdfBytesResult_ReturnsFaultedTask()
        {
            // Arrange
            using MemoryStream invalid = new(Encoding.UTF8.GetBytes("not a pdf"));
            Task<byte[]> regenerating = Task.FromResult(Array.Empty<byte>());

            // Act
            Action starting = () => regenerating = PDFRegenHelper.RegeneratePDFAsync(invalid);

            // Assert
            starting.Should().NotThrow();
            Func<Task> awaiting = () => regenerating;
            await awaiting.Should().ThrowAsync<PdfDocumentFormatException>();
        }

        [Fact]
        public async Task RegeneratePDFAsync_StreamDestination_LeavesStreamsOpen()
        {
            // Arrange
            using MemoryStream input = CreatePdf(100);
            using MemoryStream output = new();

            // Act
            await PDFRegenHelper.RegeneratePDFAsync(input, output);

            // Assert
            input.CanRead.Should().BeTrue();
            output.CanWrite.Should().BeTrue();
        }

        [Fact]
        public async Task RegeneratePDFAsync_BytesResult_LeavesInputStreamOpen()
        {
            // Arrange
            using MemoryStream input = CreatePdf(100);

            // Act
            await PDFRegenHelper.RegeneratePDFAsync(input);

            // Assert
            input.CanRead.Should().BeTrue();
        }
    }
}
