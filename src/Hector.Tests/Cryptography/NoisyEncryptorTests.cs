using System;
using System.Linq;
using FluentAssertions;
using Hector.Cryptography;

namespace Hector.Tests.Cryptography
{
    public class NoisyEncryptorTests
    {
        private const string CharsForZero = "/[]{~)@#_,;:";
        private const string CharsForOne = "+-%?}<>(!";
        private const string CharsForNoise = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789&|*^=";

        [Theory]
        [InlineData("", 10)]
        [InlineData("hector", 0)]
        [InlineData("hector", 1)]
        [InlineData("c# programming language", 50)]
        [InlineData("P@ss wörd!àè€", 100)]
        [InlineData("日本語 😀", 20)]
        public void Encode_ThenDecode_ReturnsOriginal(string value, int noisePercentage)
        {
            string encoded = NoisyEncryptor.Encode(value, noisePercentage);

            NoisyEncryptor.Decode(encoded).Should().Be(value);
        }

        // Encoded by the implementation that went through strings of 0 and 1: the format must stay readable.
        [Theory]
        [InlineData("hector", "-_->;,_-])/,?;:!-</%,{,%)#?(>/]%[+,>%#](>}}:(]#(")]
        [InlineData("hector", "}[O%+/~;!W:O~4:C;>;](y%!:(]Q)]-L:,%A(?8,[<~}#!1-~R)>M>f%%/%]2_!L")]
        [InlineData("P@ss wörd!àè€", "<>]_+~?;-~%+}(-~>,}%![;@--!{?/},{)>!}?)#+%+>>@!_[~-+!>{/_!+}<,%-!+#+%):}}/-(;[#>-{@?:{?:[,}!>?~),/_?~:)-%+!!<~}-~~-}[{@+@~}(;:)%+!!>+-_-!}+})%@<")]
        [InlineData("P@ss wörd!àè€", "!-1;t,T+,}A;%:G<A?+?8}@(~?<H+,[,y?<}]%~!{[9[u+v<}+i)m;?>(f%+C[S+f{;A)%e+q?a+,l{)n>v+q?-#+Z?X?J({}L-,:>})T>e!,]c]0?4%]#!_O~!~]@!><<,~[/)W-;)[v>!}>!<)}?[T{L<&-~I;@(~@>^<#]#!+<(!!(#<%<o>+_a!]+")]
        [InlineData("日本語 😀", "}<(!-!}~+!-[:>?[],{/;<-]>?-}@{~@(?<++;+??:)[;?}{(@!_+)(/%>(,<:{~%</;<@(:>(@],}(,([_-}{~::}_>!)</@~{%@?-;}~]--_/:")]
        [InlineData("日本語 😀", ">!>f+5-<w}i~?<e%])!(j)#_@]E{P(!L:}G?(!*{v~@#+&??<Y>[%-b>]/N,[T((m{()u({q?/>1@%(<p;>V#^]g{-r-__({S%l#!(;F])?*%/?#;>+q[~*;h]r%0;%-_<)#]^{u-{%x<0{};#>2(]Q;)*")]
        public void Decode_ValueEncodedByPreviousVersion_ReturnsOriginal(string expected, string encoded)
        {
            NoisyEncryptor.Decode(encoded).Should().Be(expected);
        }

        // 'a' = 01100001 -> inverted 10011110 -> reversed 01111001
        // "ab" = 01100001 01100010 -> inverted 10011110 10011101 -> reversed 10111001 01111001
        [Theory]
        [InlineData("a", "01111001")]
        [InlineData("ab", "1011100101111001")]
        public void Encode_Text_InvertsAndReversesTheWholeBitString(string value, string expectedBits)
        {
            string encoded = NoisyEncryptor.Encode(value);

            ToBits(encoded).Should().Be(expectedBits);
        }

        [Fact]
        public void Encode_NoNoise_ProducesOneSymbolPerBit()
        {
            string encoded = NoisyEncryptor.Encode("hector");

            encoded.Should().HaveLength(6 * 8);
            encoded.ToCharArray().Should().OnlyContain(c => CharsForZero.Contains(c) || CharsForOne.Contains(c));
        }

        [Fact]
        public void Encode_FullNoise_AddsOneNoiseCharAfterEveryBit()
        {
            string encoded = NoisyEncryptor.Encode(new string('a', 20000), 100);

            encoded.Should().HaveLength(20000 * 8 * 2);
            encoded.Where((_, i) => i % 2 == 1).Should().OnlyContain(c => CharsForNoise.Contains(c));
        }

        [Fact]
        public void Encode_OnePercentNoise_AddsNoiseAfterAboutOnePercentOfTheBits()
        {
            string encoded = NoisyEncryptor.Encode(new string('a', 20000), 1);

            // 1,600 expected out of 160,000 bits; the tolerance is about ten standard deviations
            (encoded.Length - (20000 * 8)).Should().BeCloseTo(1600, 400);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(101)]
        public void Encode_NoisePercentageOutOfRange_ThrowsArgumentOutOfRangeException(int noisePercentage)
        {
            Action act = () => NoisyEncryptor.Encode("a", noisePercentage);

            act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("noisePercentage");
        }

        [Fact]
        public void Encode_Null_ThrowsArgumentNullException()
        {
            Action act = () => NoisyEncryptor.Encode(null!);

            act.Should().Throw<ArgumentNullException>().WithParameterName("value");
        }

        [Fact]
        public void Encode_LoneSurrogate_ThrowsArgumentException()
        {
            // Built here because a lone surrogate does not survive as InlineData
            string value = "a" + '\uD800';

            Action act = () => NoisyEncryptor.Encode(value);

            act.Should().Throw<ArgumentException>().WithParameterName("value");
        }

        [Fact]
        public void Decode_Null_ThrowsArgumentNullException()
        {
            Action act = () => NoisyEncryptor.Decode(null!);

            act.Should().Throw<ArgumentNullException>().WithParameterName("value");
        }

        [Fact]
        public void Decode_UnknownCharacter_ThrowsWithItsPosition()
        {
            Action act = () => NoisyEncryptor.Decode("/+ /+");

            act.Should().Throw<ArgumentException>().WithMessage("*' ' at position 2*");
        }

        [Fact]
        public void Decode_UnknownCharacter_DoesNotLeakTheValueInTheMessage()
        {
            Action act = () => NoisyEncryptor.Decode("/////////secret.value");

            act.Should().Throw<ArgumentException>().Which.Message.Should().NotContain("secret");
        }

        [Fact]
        public void Decode_TruncatedValue_ThrowsArgumentException()
        {
            string truncated = NoisyEncryptor.Encode("a")[..^1];

            Action act = () => NoisyEncryptor.Decode(truncated);

            act.Should().Throw<ArgumentException>().WithParameterName("value");
        }

        [Fact]
        public void Decode_InvalidUtf8_ThrowsArgumentException()
        {
            // Eight "zero" symbols decode to 0xFF, which is never valid UTF-8
            Action act = () => NoisyEncryptor.Decode("////////");

            act.Should().Throw<ArgumentException>().WithParameterName("value");
        }

        private static string ToBits(string encoded) =>
            string.Concat(encoded.Where(c => !CharsForNoise.Contains(c)).Select(c => CharsForZero.Contains(c) ? '0' : '1'));
    }
}
