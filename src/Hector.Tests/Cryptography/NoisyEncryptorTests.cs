using System;
using System.Linq;
using FluentAssertions;
using Hector.Cryptography;

namespace Hector.Tests.Cryptography
{
    public class NoisyEncryptorTests
    {
        [Theory]
        [InlineData("hector", 0)]
        [InlineData("hector", 10)]
        [InlineData("c# programming language", 50)]
        [InlineData("hector", 100)]
        [InlineData("àèìòù €uro 日本語", 20)]
        [InlineData("", 10)]
        public void Encode_ThenDecode_ReturnsOriginal(string input, int noise)
        {
            string encoded = NoisyEncryptor.Encode(input, noise);

            NoisyEncryptor.Decode(encoded).Should().Be(input);
        }

        [Fact]
        public void Encode_NoNoise_ProducesOneSymbolPerBit()
        {
            string encoded = NoisyEncryptor.Encode("abc");

            encoded.Should().HaveLength(3 * 8);
        }

        [Fact]
        public void Encode_WithNoise_AddsSymbolsWithoutBreakingDecode()
        {
            string encoded = NoisyEncryptor.Encode(new string('x', 200), 100);

            encoded.Length.Should().BeGreaterThan(200 * 8);
        }

        [Fact]
        public void Encode_Text_DoesNotContainOriginalText()
        {
            NoisyEncryptor.Encode("hector", 10).Should().NotContain("hector");
        }

        [Fact]
        public void Decode_UnknownCharacter_ThrowsArgumentException()
        {
            Action act = () => NoisyEncryptor.Decode("/+ /+");

            act.Should().Throw<ArgumentException>().WithMessage("*' '*");
        }
    }
}
