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
    public class PDFMergeHelperShould : IDisposable
    {
        public enum SourceKind { Streams, Paths, Bytes }

        public static TheoryData<SourceKind> SourceKinds => new(SourceKind.Streams, SourceKind.Paths, SourceKind.Bytes);

        readonly string tempDirectory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;

        public void Dispose()
        {
            Directory.Delete(tempDirectory, recursive: true);
        }

        // Each page gets a distinct width so merged output can be told apart by page order,
        // without needing real page content or a text-extraction library.
        static byte[] CreatePdf(params double[] pageWidths)
        {
            using PdfDocumentBuilder builder = new();
            foreach (double width in pageWidths)
            {
                builder.AddPage(width, 400);
            }
            return builder.Build();
        }

        static double[] PageWidths(byte[] pdf)
        {
            using PdfDocument document = PdfDocument.Open(pdf);
            return document.GetPages().Select(p => p.Width).ToArray();
        }

        string[] WriteTempFiles(byte[][] sources)
        {
            return sources
                .Select((content, index) =>
                {
                    string path = Path.Combine(tempDirectory, $"source{index}.pdf");
                    File.WriteAllBytes(path, content);
                    return path;
                })
                .ToArray();
        }

        // The dispatchers below are deliberately not async, so a test sees exactly what the overload under test does.
        // MemoryStreams hold no unmanaged resources, so the source streams are left to the GC.
        static Stream[] ToStreams(byte[][] sources) => sources.Select(x => (Stream)new MemoryStream(x)).ToArray();

        byte[] Merge(SourceKind kind, byte[][] sources)
        {
            return kind switch
            {
                SourceKind.Streams => PDFMergeHelper.MergePDFFiles(ToStreams(sources)),
                SourceKind.Paths => PDFMergeHelper.MergePDFFiles(WriteTempFiles(sources)),
                _ => PDFMergeHelper.MergePDFFiles(sources),
            };
        }

        Task MergeAsync(SourceKind kind, byte[][] sources, Stream destStream)
        {
            return kind switch
            {
                SourceKind.Streams => PDFMergeHelper.MergePDFFilesAsync(ToStreams(sources), destStream),
                SourceKind.Paths => PDFMergeHelper.MergePDFFilesAsync(WriteTempFiles(sources), destStream),
                _ => PDFMergeHelper.MergePDFFilesAsync(sources, destStream),
            };
        }

        Task MergeAsync(SourceKind kind, byte[][] sources, string destFilePath)
        {
            return kind switch
            {
                SourceKind.Streams => PDFMergeHelper.MergePDFFilesAsync(ToStreams(sources), destFilePath),
                SourceKind.Paths => PDFMergeHelper.MergePDFFilesAsync(WriteTempFiles(sources), destFilePath),
                _ => PDFMergeHelper.MergePDFFilesAsync(sources, destFilePath),
            };
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public void Merge_TwoSources_ReturnsPagesInSourceOrder(SourceKind kind)
        {
            // Arrange
            byte[][] sources = [CreatePdf(150, 250), CreatePdf(350)];

            // Act
            byte[] merged = Merge(kind, sources);

            // Assert
            PageWidths(merged).Should().Equal(150, 250, 350);
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public void Merge_NoSources_ThrowsInvalidOperationException(SourceKind kind)
        {
            // Act
            Action merging = () => Merge(kind, []);

            // Assert
            merging.Should().Throw<InvalidOperationException>();
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public void Merge_InvalidSource_ThrowsPdfDocumentFormatException(SourceKind kind)
        {
            // Arrange
            byte[][] sources = [CreatePdf(100), Encoding.UTF8.GetBytes("not a pdf")];

            // Act
            Action merging = () => Merge(kind, sources);

            // Assert
            merging.Should().Throw<PdfDocumentFormatException>();
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergeAsync_StreamDestination_WritesMergedDocument(SourceKind kind)
        {
            // Arrange
            byte[][] sources = [CreatePdf(100), CreatePdf(200, 300)];
            using MemoryStream output = new();

            // Act
            await MergeAsync(kind, sources, output);

            // Assert
            PageWidths(output.ToArray()).Should().Equal(100, 200, 300);
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergeAsync_FileDestination_WritesMergedDocument(SourceKind kind)
        {
            // Arrange
            byte[][] sources = [CreatePdf(100), CreatePdf(200, 300)];
            string destFilePath = Path.Combine(tempDirectory, "merged.pdf");

            // Act
            await MergeAsync(kind, sources, destFilePath);

            // Assert
            PageWidths(File.ReadAllBytes(destFilePath)).Should().Equal(100, 200, 300);
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergeAsync_ExistingDestinationFile_OverwritesIt(SourceKind kind)
        {
            // Arrange
            byte[][] sources = [CreatePdf(100)];
            string destFilePath = Path.Combine(tempDirectory, "merged.pdf");
            File.WriteAllBytes(destFilePath, CreatePdf(500, 600, 700));

            // Act
            await MergeAsync(kind, sources, destFilePath);

            // Assert
            PageWidths(File.ReadAllBytes(destFilePath)).Should().Equal(100);
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergeAsync_StreamDestinationNoSources_ReturnsFaultedTask(SourceKind kind)
        {
            // Arrange
            using MemoryStream output = new();
            Task merging = Task.CompletedTask;

            // Act
            Action starting = () => merging = MergeAsync(kind, [], output);

            // Assert
            starting.Should().NotThrow();
            Func<Task> awaiting = () => merging;
            await awaiting.Should().ThrowAsync<InvalidOperationException>();
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergeAsync_FileDestinationNoSources_ReturnsFaultedTaskAndNoFile(SourceKind kind)
        {
            // Arrange
            string destFilePath = Path.Combine(tempDirectory, "merged.pdf");
            Task merging = Task.CompletedTask;

            // Act
            Action starting = () => merging = MergeAsync(kind, [], destFilePath);

            // Assert
            starting.Should().NotThrow();
            Func<Task> awaiting = () => merging;
            await awaiting.Should().ThrowAsync<InvalidOperationException>();
            File.Exists(destFilePath).Should().BeFalse();
        }

        [Fact]
        public void MergePDFFiles_StreamSources_LeavesStreamsOpen()
        {
            // Arrange
            using MemoryStream first = new(CreatePdf(100));
            using MemoryStream second = new(CreatePdf(200));

            // Act
            PDFMergeHelper.MergePDFFiles([first, second]);

            // Assert
            first.CanRead.Should().BeTrue();
            second.CanRead.Should().BeTrue();
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergeAsync_StreamDestination_LeavesStreamOpen(SourceKind kind)
        {
            // Arrange
            using MemoryStream output = new();

            // Act
            await MergeAsync(kind, [CreatePdf(100)], output);

            // Assert
            output.CanWrite.Should().BeTrue();
        }
    }
}
