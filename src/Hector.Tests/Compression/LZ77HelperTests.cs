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

        [Theory]
        [InlineData(6143)]
        [InlineData(6240)]
        [InlineData(9214)]
        public void CompressBytes_EncodableDistance_WritesAReference(int distance)
        {
            byte[] data = DataWithMatchAtDistance(distance);

            byte[] compressed = LZ77Helper.CompressBytes(data);

            // A reference takes 4 bytes in place of the 5 of the second "HELLO"
            compressed.Length.Should().Be(data.Length - 1);
            LZ77Helper.DecompressBytes(compressed).Should().Equal(data);
        }

        [Theory]
        [InlineData(6144)]
        [InlineData(6239)]
        [InlineData(9215)]
        public void CompressBytes_NonEncodableDistance_WritesLiterals(int distance)
        {
            byte[] data = DataWithMatchAtDistance(distance);

            byte[] compressed = LZ77Helper.CompressBytes(data);

            compressed.Length.Should().Be(data.Length);
            LZ77Helper.DecompressBytes(compressed).Should().Equal(data);
        }

        [Fact]
        public void CompressString_MatchSplittingMultiByteCharacter_RoundTripsWithDefaultEncoding()
        {
            const string input = "xàààààààààèèèèèèèèèèàààààààààà fine";

            string compressed = LZ77Helper.CompressString(input);

            LZ77Helper.DecompressStrings(compressed).Should().Be(input);
        }

        [Fact]
        public void CompressString_CustomEncoding_RoundTripsWithSameEncoding()
        {
            const string input = "àèìòù àèìòù àèìòù àèìòù";

            string compressed = LZ77Helper.CompressString(input, Encoding.Latin1);

            LZ77Helper.DecompressStrings(compressed, Encoding.Latin1).Should().Be(input);
        }

        [Fact]
        public void DecompressStrings_CharacterAboveLatin1_ThrowsArgumentException()
        {
            Action act = () => LZ77Helper.DecompressStrings("hector\u0100");

            act.Should().Throw<ArgumentException>().WithParameterName("data");
        }

        private static byte[] DataWithMatchAtDistance(int distance)
        {
            // Bytes above 127 never collide with "HELLO" or the reference prefix, and practically never repeat
            Random random = new(42);
            byte[] filler = new byte[distance];

            for (int i = 0; i < filler.Length; i++)
            {
                filler[i] = (byte)random.Next(128, 256);
            }

            return [.. "HELLO"u8, .. filler, .. "HELLO"u8, .. "0123456789"u8];
        }
    }
}
