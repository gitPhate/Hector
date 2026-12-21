using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Hector.Cryptography;

namespace Hector.Tests.Cryptography
{
    public class HashHelperTests
    {
        private const string _input = "hector";
        private readonly byte[] _inputBytes = Encoding.UTF8.GetBytes(_input);

        [Fact]
        public void ComputeMD5_KnownInput_ReturnsExpectedHash()
        {
            const string expected = "3ab9071536d62f29aa8b3fd39141f6ad";

            HashHelper.ComputeMD5(_input).Should().Be(expected);
            HashHelper.ComputeMD5(_inputBytes).Should().Be(expected);
        }

        [Fact]
        public void ComputeSHA1_KnownInput_ReturnsExpectedHash()
        {
            const string expected = "9c6eb1131b4202ad199765465391a99f6498009c";

            HashHelper.ComputeSHA1(_input).Should().Be(expected);
            HashHelper.ComputeSHA1(_inputBytes).Should().Be(expected);
        }

        [Fact]
        public void ComputeSHA256_KnownInput_ReturnsExpectedHash()
        {
            const string expected = "51d3ba50d3e136bc03ca019303427831f4f49d88b775b4a529685533c8ce0e65";

            HashHelper.ComputeSHA256(_input).Should().Be(expected);
            HashHelper.ComputeSHA256(_inputBytes).Should().Be(expected);
        }

        [Fact]
        public void ComputeSHA512_KnownInput_ReturnsExpectedHash()
        {
            const string expected = "150fabdef322b295706ecfa27acbfd36496ed754bd27342323d42711da174075575d2a53ef538e37945c19edb3968bb399ce4a6d9cdd80e841d650ed81551c08";

            HashHelper.ComputeSHA512(_input).Should().Be(expected);
            HashHelper.ComputeSHA512(_inputBytes).Should().Be(expected);
        }

        [Fact]
        public void ComputeMD5_EmptyInput_ReturnsHashOfEmptyContent()
        {
            HashHelper.ComputeMD5(string.Empty).Should().Be("d41d8cd98f00b204e9800998ecf8427e");
            HashHelper.ComputeMD5([]).Should().Be("d41d8cd98f00b204e9800998ecf8427e");
        }

        [Fact]
        public void ComputeGenericHash_CustomProvider_UsesProvidedAlgorithm()
        {
            HashHelper.ComputeGenericHash(SHA256.Create, _input).Should().Be(HashHelper.ComputeSHA256(_input));
            HashHelper.ComputeGenericHash(SHA256.Create, _inputBytes).Should().Be(HashHelper.ComputeSHA256(_inputBytes));
        }

        [Fact]
        public void ComputeGenericHash_DifferentEncodings_ReturnsDifferentHashes()
        {
            string utf8 = HashHelper.ComputeGenericHash(SHA256.Create, _input, Encoding.UTF8);
            string utf16 = HashHelper.ComputeGenericHash(SHA256.Create, _input, Encoding.Unicode);

            utf16.Should().NotBe(utf8);
            utf16.Should().Be(HashHelper.ComputeSHA256(Encoding.Unicode.GetBytes(_input)));
        }
    }
}
