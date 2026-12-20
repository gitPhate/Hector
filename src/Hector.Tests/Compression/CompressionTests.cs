using System.Threading.Tasks;
using FluentAssertions;
using Hector.Compression;

namespace Hector.Tests.Compression
{
    public class CompressionTests
    {
        [Theory]
        [InlineData("hector")]
        [InlineData("c# programming language")]
        public async Task GZipHelper_RoundTrip_ReturnsOriginalString(string input)
        {
            byte[] compressed = await GZipHelper.CompressStringAsync(input);
            string decompressed = await GZipHelper.DecompressStringAsync(compressed);

            decompressed.Should().Be(input);
        }

        [Theory]
        [InlineData("hector")]
        [InlineData("c# programming language")]
        public void LZ77Helper_RoundTrip_ReturnsOriginalString(string input)
        {
            string compressed = LZ77Helper.CompressString(input);
            string decompressed = LZ77Helper.DecompressStrings(compressed);

            decompressed.Should().Be(input);
        }

        [Theory]
        [InlineData("hector")]
        [InlineData("c# programming language")]
        public void LZWHelper_RoundTrip_ReturnsOriginalString(string input)
        {
            byte[] compressed = LZWHelper.Compress(input);
            string decompressed = LZWHelper.Decompress(compressed);

            decompressed.Should().Be(input);
        }
    }
}
