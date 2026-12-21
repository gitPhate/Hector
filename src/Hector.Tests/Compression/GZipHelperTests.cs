using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using FluentAssertions;
using Hector.Compression;

namespace Hector.Tests.Compression
{
    public class GZipHelperTests
    {
        [Theory]
        [InlineData("hector")]
        [InlineData("c# programming language")]
        [InlineData("")]
        [InlineData("àèìòù €uro 日本語")]
        public async Task CompressStringAsync_ThenDecompress_ReturnsOriginalString(string input)
        {
            byte[] compressed = await GZipHelper.CompressStringAsync(input);

            string decompressed = await GZipHelper.DecompressStringAsync(compressed);

            decompressed.Should().Be(input);
        }

        [Fact]
        public async Task CompressStringAsync_CustomEncoding_RoundTripsWithSameEncoding()
        {
            const string input = "àèìòù";

            byte[] compressed = await GZipHelper.CompressStringAsync(input, Encoding.Unicode);

            (await GZipHelper.DecompressStringAsync(compressed, Encoding.Unicode)).Should().Be(input);
            (await GZipHelper.DecompressStringAsync(compressed)).Should().NotBe(input);
        }

        [Fact]
        public async Task CompressBytesAsync_Bytes_ProducesGZipFormat()
        {
            byte[] compressed = await GZipHelper.CompressBytesAsync([1, 2, 3]);

            compressed.Should().StartWith(new byte[] { 0x1F, 0x8B });
        }

        [Fact]
        public async Task CompressBytesAsync_RepetitiveData_IsSmallerThanOriginal()
        {
            byte[] data = Encoding.UTF8.GetBytes(new string('a', 10_000));

            byte[] compressed = await GZipHelper.CompressBytesAsync(data);

            compressed.Length.Should().BeLessThan(data.Length);
            (await GZipHelper.DecompressBytesAsync(compressed)).Should().Equal(data);
        }

        [Fact]
        public async Task CompressAsyncAndDecompressAsync_Streams_RoundTripContent()
        {
            byte[] data = Encoding.UTF8.GetBytes("hector is cool");
            using MemoryStream input = new(data);
            using MemoryStream compressed = new();

            await GZipHelper.CompressAsync(input, compressed);

            using MemoryStream compressedInput = new(compressed.ToArray());
            using MemoryStream output = new();
            await GZipHelper.DecompressAsync(compressedInput, output);

            output.ToArray().Should().Equal(data);
        }

        [Fact]
        public async Task CompressAsync_Streams_LeavesBothStreamsOpenAndOutputComplete()
        {
            byte[] data = Encoding.UTF8.GetBytes("hector is cool");
            using MemoryStream input = new(data);
            using MemoryStream output = new();

            await GZipHelper.CompressAsync(input, output);

            input.CanRead.Should().BeTrue();
            output.CanWrite.Should().BeTrue();
            (await GZipHelper.DecompressBytesAsync(output.ToArray())).Should().Equal(data);
        }

        [Fact]
        public async Task DecompressAsync_Streams_LeavesBothStreamsOpen()
        {
            byte[] data = Encoding.UTF8.GetBytes("hector is cool");
            using MemoryStream input = new(await GZipHelper.CompressBytesAsync(data));
            using MemoryStream output = new();

            await GZipHelper.DecompressAsync(input, output);

            input.CanRead.Should().BeTrue();
            output.CanWrite.Should().BeTrue();
            output.ToArray().Should().Equal(data);
        }

        [Fact]
        public async Task DecompressBytesAsync_InvalidData_ThrowsInvalidDataException()
        {
            await FluentActions
                .Awaiting(() => GZipHelper.DecompressBytesAsync([1, 2, 3, 4, 5]))
                .Should().ThrowAsync<InvalidDataException>();
        }
    }
}
