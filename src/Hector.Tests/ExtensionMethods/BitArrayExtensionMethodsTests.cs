using System.Collections;
using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    public class BitArrayExtensionMethodsTests
    {
        private static BitArray Bits(int length, params int[] setIndexes)
        {
            BitArray bits = new(length);
            foreach (int index in setIndexes)
            {
                bits[index] = true;
            }

            return bits;
        }

        [Theory]
        [InlineData(0)]
        [InlineData(5)]
        [InlineData(32)]
        [InlineData(33)]
        [InlineData(64)]
        public void GetCardinality_AllBitsSet_ReturnsLength(int length)
        {
            BitArray bits = new(length, true);

            bits.GetCardinality().Should().Be(length);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(32)]
        public void GetCardinality_NoBitsSet_ReturnsZero(int length)
        {
            new BitArray(length).GetCardinality().Should().Be(0);
        }

        [Fact]
        public void GetCardinality_SparseBitsAcrossWords_ReturnsNumberOfSetBits()
        {
            Bits(70, 0, 31, 32, 69).GetCardinality().Should().Be(4);
        }

        [Fact]
        public void IndexOfMaxSignificantBit_NoBitsSet_ReturnsMinusOne()
        {
            new BitArray(16).IndexOfMaxSignificantBit().Should().Be(-1);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(5)]
        [InlineData(31)]
        [InlineData(32)]
        [InlineData(40)]
        [InlineData(63)]
        [InlineData(95)]
        public void IndexOfMaxSignificantBit_HighestSetBit_ReturnsItsIndexInTheWholeArray(int highest)
        {
            BitArray bits = Bits(96, 0, highest);

            bits.IndexOfMaxSignificantBit().Should().Be(highest);
        }

        [Fact]
        public void IndexOfMaxSignificantBit_LengthNotMultipleOf32_ReturnsHighestIndex()
        {
            Bits(40, 3, 39).IndexOfMaxSignificantBit().Should().Be(39);
        }

        [Fact]
        public void IndexOfMaxSignificantBit_EmptyArray_ReturnsMinusOne()
        {
            new BitArray(0).IndexOfMaxSignificantBit().Should().Be(-1);
        }

        [Fact]
        public void ToMaxSignificantBits_TrailingZeros_TrimsThem()
        {
            BitArray bits = Bits(16, 0, 2);

            BitArray result = bits.ToMaxSignificantBits(out int maxSignificantBit);

            maxSignificantBit.Should().Be(2);
            result.ToArray().Should().Equal(true, false, true);
        }

        [Fact]
        public void ToMaxSignificantBits_SeveralWords_TrimsEveryWordToTheHighestPositionInWordTerms()
        {
            BitArray bits = Bits(64, 0, 1, 32);

            BitArray result = bits.ToMaxSignificantBits(out int maxSignificantBit);

            maxSignificantBit.Should().Be(1);
            result.ToArray().Should().Equal(true, true, true, false);
        }

        [Fact]
        public void ToMaxSignificantBits_NoBitsSet_ReturnsEmpty()
        {
            new BitArray(8).ToMaxSignificantBits().Count.Should().Be(0);
        }

        [Fact]
        public void ToMaxSignificantBits_LengthNotMultipleOf32_DoesNotThrow()
        {
            BitArray bits = Bits(40, 10);

            BitArray result = bits.ToMaxSignificantBits();

            result.GetCardinality().Should().Be(1);
        }

        [Fact]
        public void ToArray_Bits_ReturnsSameValues()
        {
            Bits(4, 1, 3).ToArray().Should().Equal(false, true, false, true);
        }

        [Fact]
        public void ToArray_Empty_ReturnsEmpty()
        {
            new BitArray(0).ToArray().Should().BeEmpty();
        }

        [Fact]
        public void ToByteArray_Bits_ReturnsLeastSignificantBitFirst()
        {
            Bits(9, 0, 8).ToByteArray().Should().Equal(0x01, 0x01);
        }

        [Fact]
        public void ToByteArray_Empty_ReturnsSingleZeroByte()
        {
            new BitArray(0).ToByteArray().Should().Equal(0x00);
        }

        [Fact]
        public void ToIntArray_Bits_ReturnsLeastSignificantBitFirst()
        {
            Bits(33, 0, 32).ToIntArray().Should().Equal(1, 1);
        }

        [Fact]
        public void ToIntArray_Empty_ReturnsSingleZero()
        {
            new BitArray(0).ToIntArray().Should().Equal(0);
        }
    }
}
