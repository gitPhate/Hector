using System;
using System.Linq;
using FluentAssertions;
using Hector.Compression;

namespace Hector.Tests.Compression
{
    public class LZWHelperTests
    {
        [Theory]
        [InlineData("hector")]
        [InlineData("c# programming language")]
        [InlineData("a")]
        [InlineData("àèìòù")]
        public void Compress_ThenDecompress_ReturnsOriginalString(string input)
        {
            byte[] compressed = LZWHelper.Compress(input);

            LZWHelper.Decompress(compressed).Should().Be(input);
        }

        [Fact]
        public void Compress_RepeatedContent_RoundTripsAndIsSmaller()
        {
            string input = string.Concat(Enumerable.Repeat("hector is cool. ", 100));

            byte[] compressed = LZWHelper.Compress(input);

            compressed.Length.Should().BeLessThan(input.Length);
            LZWHelper.Decompress(compressed).Should().Be(input);
        }

        [Fact]
        public void Compress_EmptyString_RoundTrips()
        {
            byte[] compressed = LZWHelper.Compress(string.Empty);

            LZWHelper.Decompress(compressed).Should().BeEmpty();
        }

        [Theory]
        [InlineData("\u20ac")]
        [InlineData("abc\u65e5\u672c\u8a9e")]
        [InlineData("\u0100")]
        public void Compress_CharacterAbove255_ThrowsArgumentException(string input)
        {
            Action act = () => LZWHelper.Compress(input);

            act.Should().Throw<ArgumentException>().WithParameterName("input");
        }

        [Fact]
        public void Compress_Character255_RoundTrips()
        {
            LZWHelper.Decompress(LZWHelper.Compress("\u00ff\u00e0")).Should().Be("\u00ff\u00e0");
        }
    }
}
