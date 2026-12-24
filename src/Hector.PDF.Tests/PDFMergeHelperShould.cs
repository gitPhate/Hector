using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FluentAssertions;
using Hector.PDF;
using UglyToad.PdfPig.Core;

namespace Hector.PDF.Tests
{
    public class PDFMergeHelperShould : IDisposable
    {
        public enum SourceKind { Streams, Paths, Bytes }

        public enum Destination { Bytes, Stream, File }

        public static TheoryData<SourceKind> SourceKinds => new(SourceKind.Streams, SourceKind.Paths, SourceKind.Bytes);

        public static TheoryData<Destination> Destinations => new(Destination.Bytes, Destination.Stream, Destination.File);

        readonly string tempDirectory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;

        public void Dispose()
        {
            Directory.Delete(tempDirectory, recursive: true);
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

        // A null array has to be typed to pick the overload, so these bypass the dispatchers above.
        static byte[] MergeNull(SourceKind kind)
        {
            return kind switch
            {
                SourceKind.Streams => PDFMergeHelper.MergePDFFiles((Stream[])null!),
                SourceKind.Paths => PDFMergeHelper.MergePDFFiles((string[])null!),
                _ => PDFMergeHelper.MergePDFFiles((byte[][])null!),
            };
        }

        static Task MergeNullAsync(SourceKind kind, Stream destStream)
        {
            return kind switch
            {
                SourceKind.Streams => PDFMergeHelper.MergePDFFilesAsync((Stream[])null!, destStream),
                SourceKind.Paths => PDFMergeHelper.MergePDFFilesAsync((string[])null!, destStream),
                _ => PDFMergeHelper.MergePDFFilesAsync((byte[][])null!, destStream),
            };
        }

        static Task MergeNullAsync(SourceKind kind, string destFilePath)
        {
            return kind switch
            {
                SourceKind.Streams => PDFMergeHelper.MergePDFFilesAsync((Stream[])null!, destFilePath),
                SourceKind.Paths => PDFMergeHelper.MergePDFFilesAsync((string[])null!, destFilePath),
                _ => PDFMergeHelper.MergePDFFilesAsync((byte[][])null!, destFilePath),
            };
        }

        // The overloads of one source kind, one per destination. Async so the synchronous overload
        // reports its exceptions the same way as the async ones: through the task.
        async Task MergeStreamsTo(Destination destination, Stream[] sources)
        {
            switch (destination)
            {
                case Destination.Bytes:
                    PDFMergeHelper.MergePDFFiles(sources);
                    break;
                case Destination.Stream:
                    await PDFMergeHelper.MergePDFFilesAsync(sources, new MemoryStream());
                    break;
                default:
                    await PDFMergeHelper.MergePDFFilesAsync(sources, Path.Combine(tempDirectory, "merged.pdf"));
                    break;
            }
        }

        async Task MergePathsTo(Destination destination, string[] sources)
        {
            switch (destination)
            {
                case Destination.Bytes:
                    PDFMergeHelper.MergePDFFiles(sources);
                    break;
                case Destination.Stream:
                    await PDFMergeHelper.MergePDFFilesAsync(sources, new MemoryStream());
                    break;
                default:
                    await PDFMergeHelper.MergePDFFilesAsync(sources, Path.Combine(tempDirectory, "merged.pdf"));
                    break;
            }
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public void MergePDFFiles_TwoSources_ReturnsPagesInSourceOrder(SourceKind kind)
        {
            // Arrange
            byte[][] sources = [TestPdf.WithPageWidths(150, 250), TestPdf.WithPageWidths(350)];

            // Act
            byte[] merged = Merge(kind, sources);

            // Assert
            TestPdf.PageWidths(merged).Should().Equal(150, 250, 350);
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public void MergePDFFiles_TwoSources_KeepsTextOfEachPageInSourceOrder(SourceKind kind)
        {
            // Arrange
            byte[][] sources = [TestPdf.WithPageTexts("First", "Second"), TestPdf.WithPageTexts("Third")];

            // Act
            byte[] merged = Merge(kind, sources);

            // Assert
            TestPdf.PageTexts(merged).Should().Equal("First", "Second", "Third");
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public void MergePDFFiles_NoSources_ThrowsInvalidOperationException(SourceKind kind)
        {
            // Act
            Action merging = () => Merge(kind, []);

            // Assert
            merging.Should().Throw<InvalidOperationException>();
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public void MergePDFFiles_NullSources_ThrowsArgumentNullException(SourceKind kind)
        {
            // Act
            Action merging = () => MergeNull(kind);

            // Assert
            merging.Should().Throw<ArgumentNullException>();
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergePDFFilesAsync_StreamDestinationNullSources_ReturnsFaultedTask(SourceKind kind)
        {
            // Arrange
            using MemoryStream output = new();
            Task merging = Task.CompletedTask;

            // Act
            Action starting = () => merging = MergeNullAsync(kind, output);

            // Assert
            starting.Should().NotThrow();
            Func<Task> awaiting = () => merging;
            await awaiting.Should().ThrowAsync<ArgumentNullException>();
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergePDFFilesAsync_FileDestinationNullSources_ReturnsFaultedTaskAndNoFile(SourceKind kind)
        {
            // Arrange
            string destFilePath = Path.Combine(tempDirectory, "merged.pdf");
            Task merging = Task.CompletedTask;

            // Act
            Action starting = () => merging = MergeNullAsync(kind, destFilePath);

            // Assert
            starting.Should().NotThrow();
            Func<Task> awaiting = () => merging;
            await awaiting.Should().ThrowAsync<ArgumentNullException>();
            File.Exists(destFilePath).Should().BeFalse();
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public void MergePDFFiles_InvalidSource_ThrowsPdfDocumentFormatException(SourceKind kind)
        {
            // Arrange
            byte[][] sources = [TestPdf.WithPageWidths(100), Encoding.UTF8.GetBytes("not a pdf")];

            // Act
            Action merging = () => Merge(kind, sources);

            // Assert
            merging.Should().Throw<PdfDocumentFormatException>();
        }

        [Theory]
        [MemberData(nameof(Destinations))]
        public async Task MergePDFFiles_MissingSourceFile_ThrowsFileNotFoundExceptionWithPath(Destination destination)
        {
            // Arrange
            string existing = WriteTempFiles([TestPdf.WithPageWidths(100)])[0];
            string missing = Path.Combine(tempDirectory, "missing.pdf");

            // Act
            Func<Task> merging = () => MergePathsTo(destination, [existing, missing]);

            // Assert
            FileNotFoundException exception = (await merging.Should().ThrowAsync<FileNotFoundException>()).Which;
            exception.FileName.Should().Be(missing);
            exception.Message.Should().Contain(missing);
        }

        [Theory]
        [MemberData(nameof(Destinations))]
        public async Task MergePDFFiles_MissingSourceFolder_ThrowsFileNotFoundExceptionWithPath(Destination destination)
        {
            // Arrange
            string missing = Path.Combine(tempDirectory, "missing-folder", "source.pdf");

            // Act
            Func<Task> merging = () => MergePathsTo(destination, [missing]);

            // Assert
            FileNotFoundException exception = (await merging.Should().ThrowAsync<FileNotFoundException>()).Which;
            exception.FileName.Should().Be(missing);
            exception.Message.Should().Contain(missing);
        }

        [Theory]
        [MemberData(nameof(Destinations))]
        public async Task MergePDFFiles_SeveralMissingSources_ReportsTheFirstOne(Destination destination)
        {
            // Arrange
            string existing = WriteTempFiles([TestPdf.WithPageWidths(100)])[0];
            string firstMissing = Path.Combine(tempDirectory, "first-missing.pdf");
            string secondMissing = Path.Combine(tempDirectory, "second-missing.pdf");

            // Act
            Func<Task> merging = () => MergePathsTo(destination, [existing, firstMissing, secondMissing]);

            // Assert
            (await merging.Should().ThrowAsync<FileNotFoundException>()).Which.FileName.Should().Be(firstMissing);
        }

        [Theory]
        [MemberData(nameof(Destinations))]
        public async Task MergePDFFiles_PathSources_ReleasesEverySourceFile(Destination destination)
        {
            // Arrange
            string[] paths = WriteTempFiles([TestPdf.WithPageWidths(100), TestPdf.WithPageWidths(200)]);

            // Act
            await MergePathsTo(destination, paths);

            // Assert
            Action deleting = () => paths.ToList().ForEach(File.Delete);
            deleting.Should().NotThrow();
        }

        [Theory]
        [MemberData(nameof(Destinations))]
        public async Task MergePDFFiles_StreamSources_LeavesStreamsOpen(Destination destination)
        {
            // Arrange
            using MemoryStream first = new(TestPdf.WithPageWidths(100));
            using MemoryStream second = new(TestPdf.WithPageWidths(200));

            // Act
            await MergeStreamsTo(destination, [first, second]);

            // Assert
            first.CanRead.Should().BeTrue();
            second.CanRead.Should().BeTrue();
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergePDFFilesAsync_StreamDestination_WritesMergedDocument(SourceKind kind)
        {
            // Arrange
            byte[][] sources = [TestPdf.WithPageWidths(100), TestPdf.WithPageWidths(200, 300)];
            using MemoryStream output = new();

            // Act
            await MergeAsync(kind, sources, output);

            // Assert
            TestPdf.PageWidths(output.ToArray()).Should().Equal(100, 200, 300);
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergePDFFilesAsync_FileDestination_WritesMergedDocument(SourceKind kind)
        {
            // Arrange
            byte[][] sources = [TestPdf.WithPageWidths(100), TestPdf.WithPageWidths(200, 300)];
            string destFilePath = Path.Combine(tempDirectory, "merged.pdf");

            // Act
            await MergeAsync(kind, sources, destFilePath);

            // Assert
            TestPdf.PageWidths(File.ReadAllBytes(destFilePath)).Should().Equal(100, 200, 300);
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergePDFFilesAsync_ExistingDestinationFile_OverwritesIt(SourceKind kind)
        {
            // Arrange
            byte[][] sources = [TestPdf.WithPageWidths(100)];
            string destFilePath = Path.Combine(tempDirectory, "merged.pdf");
            File.WriteAllBytes(destFilePath, TestPdf.WithPageWidths(500, 600, 700));

            // Act
            await MergeAsync(kind, sources, destFilePath);

            // Assert
            TestPdf.PageWidths(File.ReadAllBytes(destFilePath)).Should().Equal(100);
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergePDFFilesAsync_StreamDestinationNoSources_ReturnsFaultedTask(SourceKind kind)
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
        public async Task MergePDFFilesAsync_FileDestinationNoSources_ReturnsFaultedTaskAndNoFile(SourceKind kind)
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

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergePDFFilesAsync_FileDestinationInvalidSource_ReturnsFaultedTaskAndNoFile(SourceKind kind)
        {
            // Arrange
            byte[][] sources = [TestPdf.WithPageWidths(100), Encoding.UTF8.GetBytes("not a pdf")];
            string destFilePath = Path.Combine(tempDirectory, "merged.pdf");
            Task merging = Task.CompletedTask;

            // Act
            Action starting = () => merging = MergeAsync(kind, sources, destFilePath);

            // Assert
            starting.Should().NotThrow();
            Func<Task> awaiting = () => merging;
            await awaiting.Should().ThrowAsync<PdfDocumentFormatException>();
            File.Exists(destFilePath).Should().BeFalse();
        }

        [Theory]
        [MemberData(nameof(SourceKinds))]
        public async Task MergePDFFilesAsync_StreamDestination_LeavesStreamOpen(SourceKind kind)
        {
            // Arrange
            using MemoryStream output = new();

            // Act
            await MergeAsync(kind, [TestPdf.WithPageWidths(100)], output);

            // Assert
            output.CanWrite.Should().BeTrue();
        }
    }
}
