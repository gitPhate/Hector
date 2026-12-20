using System;
using System.Linq;
using System.Text;
using FluentAssertions;
using Hector.Compression;

namespace Hector.Tests.Compression
{
    public class LZ77HelperTests
    {
        [Theory]
        [InlineData("hector")]
        [InlineData("c# programming language")]
        [InlineData("")]
        [InlineData("a")]
        public void CompressString_ThenDecompress_ReturnsOriginalString(string input)
        {
            string compressed = LZ77Helper.CompressString(input);

            LZ77Helper.DecompressStrings(compressed).Should().Be(input);
        }

        [Fact]
        public void CompressBytes_RepeatedContent_IsSmallerAndRoundTrips()
        {
            byte[] data = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("hector is cool. ", 50)));

            byte[] compressed = LZ77Helper.CompressBytes(data);

            compressed.Length.Should().BeLessThan(data.Length);
            LZ77Helper.DecompressBytes(compressed).Should().Equal(data);
        }

        [Fact]
        public void CompressBytes_ContentWithReferencePrefix_RoundTrips()
        {
            byte[] data = Encoding.UTF8.GetBytes("`tick` ``double`` and `tick` again, ` end `");

            LZ77Helper.DecompressBytes(LZ77Helper.CompressBytes(data)).Should().Equal(data);
        }

        [Fact]
        public void CompressBytes_ArbitraryBytes_RoundTrips()
        {
            byte[] data = Enumerable.Range(0, 300).Select(i => (byte)(i % 7 * 3)).ToArray();

            LZ77Helper.DecompressBytes(LZ77Helper.CompressBytes(data)).Should().Equal(data);
        }

        [Fact]
        public void CompressBytes_SmallWindow_StillRoundTrips()
        {
            byte[] data = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("abcdefghij", 20)));

            byte[] compressed = LZ77Helper.CompressBytes(data, windowLength: 30);

            LZ77Helper.DecompressBytes(compressed).Should().Equal(data);
        }

        [Fact]
        public void CompressBytes_WindowTooLarge_ThrowsNotSupportedException()
        {
            Action act = () => LZ77Helper.CompressBytes([1, 2, 3], windowLength: 100_000);

            act.Should().Throw<NotSupportedException>();
        }

        [Fact]
        public void CompressString_CustomEncoding_RoundTripsWithSameEncoding()
        {
            const string input = "àèìòù àèìòù àèìòù àèìòù";

            string compressed = LZ77Helper.CompressString(input, Encoding.Latin1);

            LZ77Helper.DecompressStrings(compressed, Encoding.Latin1).Should().Be(input);
        }
    }
}
