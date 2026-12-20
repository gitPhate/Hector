using System;
using System.IO;
using System.Text;
using FluentAssertions;
using Hector.PDF;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Hector.PDF.Tests
{
    public class PDFTextHelperShould
    {
        static byte[] CreatePdf(params string[] pageTexts)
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

        public static TheoryData<string> Sources => new() { "stream", "path", "bytes" };

        // Runs the overload matching the given source over the PDF, so each scenario covers all three.
        static T Extract<T>(string source, byte[] pdf, Func<Stream, T> fromStream, Func<string, T> fromPath, Func<byte[], T> fromBytes)
        {
            switch (source)
            {
                case "stream":
                    using (MemoryStream stream = new(pdf))
                    {
                        return fromStream(stream);
                    }
                case "path":
                    string path = Path.GetTempFileName();
                    try
                    {
                        File.WriteAllBytes(path, pdf);
                        return fromPath(path);
                    }
                    finally
                    {
                        File.Delete(path);
                    }
                default:
                    return fromBytes(pdf);
            }
        }

        static string[] ExtractPageTexts(string source, byte[] pdf) =>
            Extract(source, pdf, PDFTextHelper.ExtractPageTexts, PDFTextHelper.ExtractPageTexts, PDFTextHelper.ExtractPageTexts);

        static string ExtractText(string source, byte[] pdf) =>
            Extract(source, pdf, PDFTextHelper.ExtractText, PDFTextHelper.ExtractText, PDFTextHelper.ExtractText);

        [Theory]
        [MemberData(nameof(Sources))]
        public void ExtractPageTexts_ThreePages_ReturnsTextOfEachPageInOrder(string source)
        {
            // Arrange
            byte[] pdf = CreatePdf("First page", "Second page", "Third page");

            // Act
            string[] result = ExtractPageTexts(source, pdf);

            // Assert
            result.Should().Equal("First page", "Second page", "Third page");
        }

        [Theory]
        [MemberData(nameof(Sources))]
        public void ExtractText_TwoPages_JoinsPageTextsWithNewLines(string source)
        {
            // Arrange
            byte[] pdf = CreatePdf("First page", "Second page");

            // Act
            string result = ExtractText(source, pdf);

            // Assert
            result.Should().Be("First page" + Environment.NewLine + "Second page");
        }

        [Theory]
        [MemberData(nameof(Sources))]
        public void ExtractPageTexts_PageWithoutText_ReturnsEmptyText(string source)
        {
            // Arrange
            byte[] pdf = CreatePdf("");

            // Act
            string[] result = ExtractPageTexts(source, pdf);

            // Assert
            result.Should().Equal("");
        }

        [Theory]
        [MemberData(nameof(Sources))]
        public void ExtractPageTexts_InvalidPdf_ThrowsPdfDocumentFormatException(string source)
        {
            // Arrange
            byte[] invalid = Encoding.UTF8.GetBytes("not a pdf");

            // Act
            Action extracting = () => ExtractPageTexts(source, invalid);

            // Assert
            extracting.Should().Throw<PdfDocumentFormatException>();
        }

        [Theory]
        [MemberData(nameof(Sources))]
        public void ExtractText_InvalidPdf_ThrowsPdfDocumentFormatException(string source)
        {
            // Arrange
            byte[] invalid = Encoding.UTF8.GetBytes("not a pdf");

            // Act
            Action extracting = () => ExtractText(source, invalid);

            // Assert
            extracting.Should().Throw<PdfDocumentFormatException>();
        }

        [Fact]
        public void ExtractPageTexts_StreamInput_LeavesStreamOpen()
        {
            // Arrange
            using MemoryStream input = new(CreatePdf("Text"));

            // Act
            PDFTextHelper.ExtractPageTexts(input);

            // Assert
            input.CanRead.Should().BeTrue();
        }

        [Fact]
        public void ExtractText_StreamInput_LeavesStreamOpen()
        {
            // Arrange
            using MemoryStream input = new(CreatePdf("Text"));

            // Act
            PDFTextHelper.ExtractText(input);

            // Assert
            input.CanRead.Should().BeTrue();
        }

        [Fact]
        public void ExtractPageTexts_PathInput_ReleasesFile()
        {
            // Arrange
            string path = Path.GetTempFileName();
            File.WriteAllBytes(path, CreatePdf("Text"));

            // Act
            PDFTextHelper.ExtractPageTexts(path);

            // Assert
            Action deleting = () => File.Delete(path);
            deleting.Should().NotThrow();
        }

        [Fact]
        public void ExtractText_PathInput_ReleasesFile()
        {
            // Arrange
            string path = Path.GetTempFileName();
            File.WriteAllBytes(path, CreatePdf("Text"));

            // Act
            PDFTextHelper.ExtractText(path);

            // Assert
            Action deleting = () => File.Delete(path);
            deleting.Should().NotThrow();
        }
    }
}
