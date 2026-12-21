using System;
using System.IO;
using System.Linq;
using System.Text;
using FluentAssertions;
using Hector.PDF;
using UglyToad.PdfPig.Core;

namespace Hector.PDF.Tests
{
    public class PDFTextHelperShould : IDisposable
    {
        public enum SourceKind { Streams, Paths, Bytes }

        public enum TextMethod { ExtractPageTexts, ExtractText }

        public static TheoryData<SourceKind> Sources => new(SourceKind.Streams, SourceKind.Paths, SourceKind.Bytes);

        public static TheoryData<TextMethod> Methods => new(TextMethod.ExtractPageTexts, TextMethod.ExtractText);

        readonly string tempDirectory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;

        public void Dispose()
        {
            Directory.Delete(tempDirectory, recursive: true);
        }

        string WriteTempFile(byte[] pdf)
        {
            string path = Path.Combine(tempDirectory, "source.pdf");
            File.WriteAllBytes(path, pdf);
            return path;
        }

        // Runs the overload matching the given source over the PDF, so each scenario covers all three.
        T Extract<T>(SourceKind source, byte[] pdf, Func<Stream, T> fromStream, Func<string, T> fromPath, Func<byte[], T> fromBytes)
        {
            switch (source)
            {
                case SourceKind.Streams:
                    using (MemoryStream stream = new(pdf))
                    {
                        return fromStream(stream);
                    }
                case SourceKind.Paths:
                    return fromPath(WriteTempFile(pdf));
                default:
                    return fromBytes(pdf);
            }
        }

        string[] ExtractPageTexts(SourceKind source, byte[] pdf) =>
            Extract(source, pdf, PDFTextHelper.ExtractPageTexts, PDFTextHelper.ExtractPageTexts, PDFTextHelper.ExtractPageTexts);

        string ExtractText(SourceKind source, byte[] pdf) =>
            Extract(source, pdf, PDFTextHelper.ExtractText, PDFTextHelper.ExtractText, PDFTextHelper.ExtractText);

        static void Run(TextMethod method, Stream pdf)
        {
            if (method == TextMethod.ExtractPageTexts)
            {
                PDFTextHelper.ExtractPageTexts(pdf);
            }
            else
            {
                PDFTextHelper.ExtractText(pdf);
            }
        }

        static void Run(TextMethod method, string path)
        {
            if (method == TextMethod.ExtractPageTexts)
            {
                PDFTextHelper.ExtractPageTexts(path);
            }
            else
            {
                PDFTextHelper.ExtractText(path);
            }
        }

        [Theory]
        [MemberData(nameof(Sources))]
        public void ExtractPageTexts_ThreePages_ReturnsTextOfEachPageInOrder(SourceKind source)
        {
            // Arrange
            byte[] pdf = TestPdf.WithPageTexts("First page", "Second page", "Third page");

            // Act
            string[] result = ExtractPageTexts(source, pdf);

            // Assert
            result.Should().Equal("First page", "Second page", "Third page");
        }

        [Theory]
        [MemberData(nameof(Sources))]
        public void ExtractPageTexts_TwoLinesOnOnePage_ReturnsLinesInContentOrder(SourceKind source)
        {
            // Arrange
            byte[] pdf = TestPdf.WithLinesOnOnePage("First line", "Second line");

            // Act
            string[] result = ExtractPageTexts(source, pdf);

            // Assert
            result.Should().HaveCount(1);
            string[] lines = result[0].Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
            lines.Should().Equal("First line", "Second line");
        }

        [Theory]
        [MemberData(nameof(Sources))]
        public void ExtractText_TwoPages_JoinsPageTextsWithNewLines(SourceKind source)
        {
            // Arrange
            byte[] pdf = TestPdf.WithPageTexts("First page", "Second page");

            // Act
            string result = ExtractText(source, pdf);

            // Assert
            result.Should().Be("First page" + Environment.NewLine + "Second page");
        }

        [Theory]
        [MemberData(nameof(Sources))]
        public void ExtractText_EmptyPageBetweenTwoPages_KeepsTheEmptyPage(SourceKind source)
        {
            // Arrange
            byte[] pdf = TestPdf.WithPageTexts("A", "", "B");

            // Act
            string result = ExtractText(source, pdf);

            // Assert
            result.Should().Be("A" + Environment.NewLine + Environment.NewLine + "B");
        }

        [Theory]
        [MemberData(nameof(Sources))]
        public void ExtractPageTexts_PageWithoutText_ReturnsEmptyText(SourceKind source)
        {
            // Arrange
            byte[] pdf = TestPdf.WithPageTexts("");

            // Act
            string[] result = ExtractPageTexts(source, pdf);

            // Assert
            result.Should().Equal("");
        }

        [Theory]
        [MemberData(nameof(Sources))]
        public void ExtractPageTexts_InvalidPdf_ThrowsPdfDocumentFormatException(SourceKind source)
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
        public void ExtractText_InvalidPdf_ThrowsPdfDocumentFormatException(SourceKind source)
        {
            // Arrange
            byte[] invalid = Encoding.UTF8.GetBytes("not a pdf");

            // Act
            Action extracting = () => ExtractText(source, invalid);

            // Assert
            extracting.Should().Throw<PdfDocumentFormatException>();
        }

        [Theory]
        [MemberData(nameof(Methods))]
        public void ExtractText_StreamInput_LeavesStreamOpen(TextMethod method)
        {
            // Arrange
            using MemoryStream input = new(TestPdf.WithPageTexts("Text"));

            // Act
            Run(method, input);

            // Assert
            input.CanRead.Should().BeTrue();
        }

        [Theory]
        [MemberData(nameof(Methods))]
        public void ExtractText_PathInput_ReleasesFile(TextMethod method)
        {
            // Arrange
            string path = WriteTempFile(TestPdf.WithPageTexts("Text"));

            // Act
            Run(method, path);

            // Assert
            Action deleting = () => File.Delete(path);
            deleting.Should().NotThrow();
        }

        [Theory]
        [MemberData(nameof(Methods))]
        public void ExtractText_MissingFile_ThrowsFileNotFoundExceptionWithPath(TextMethod method)
        {
            // Arrange
            string missing = Path.Combine(tempDirectory, "missing.pdf");

            // Act
            Action extracting = () => Run(method, missing);

            // Assert
            FileNotFoundException exception = extracting.Should().Throw<FileNotFoundException>().Which;
            exception.FileName.Should().Be(missing);
            exception.Message.Should().Contain(missing);
        }

        [Theory]
        [MemberData(nameof(Methods))]
        public void ExtractText_MissingFolder_ThrowsFileNotFoundExceptionWithPath(TextMethod method)
        {
            // Arrange
            string missing = Path.Combine(tempDirectory, "missing-folder", "source.pdf");

            // Act
            Action extracting = () => Run(method, missing);

            // Assert
            FileNotFoundException exception = extracting.Should().Throw<FileNotFoundException>().Which;
            exception.FileName.Should().Be(missing);
            exception.Message.Should().Contain(missing);
        }
    }
}
