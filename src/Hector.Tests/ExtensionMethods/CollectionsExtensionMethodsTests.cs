using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    public class CollectionsExtensionMethodsTests
    {
        private sealed class Item(int value)
        {
            public int Value { get; set; } = value;
        }

        [Fact]
        public void IsNullOrEmpty_NullEmptyAndFilled_ReturnsTrueOnlyForNullAndEmpty()
        {
            ((int[]?)null).IsNullOrEmpty().Should().BeTrue();
            Array.Empty<int>().IsNullOrEmpty().Should().BeTrue();
            new[] { 1 }.IsNullOrEmpty().Should().BeFalse();
        }

        [Fact]
        public void IsNotNullAndNotEmptyList_NullEmptyAndFilled_ReturnsTrueOnlyForFilled()
        {
            ((int[]?)null).IsNotNullAndNotEmptyList().Should().BeFalse();
            Array.Empty<int>().IsNotNullAndNotEmptyList().Should().BeFalse();
            new[] { 1 }.IsNotNullAndNotEmptyList().Should().BeTrue();
        }

        [Fact]
        public void ToEmptyIfNull_NullAndFilled_ReturnsEmptyOrSameItems()
        {
            ((IEnumerable<int>?)null).ToEmptyIfNull().Should().BeEmpty();
            new[] { 1, 2 }.ToEmptyIfNull().Should().Equal(1, 2);
        }

        [Fact]
        public void ToEmptyListIfNull_NullAndFilled_ReturnsEmptyOrCopy()
        {
            ((IEnumerable<int>?)null).ToEmptyListIfNull().Should().BeEmpty();
            new[] { 1, 2 }.ToEmptyListIfNull().Should().Equal(1, 2);
        }

        [Fact]
        public void ToEmptyArrayIfNull_NullAndFilled_ReturnsEmptyOrCopy()
        {
            ((IEnumerable<int>?)null).ToEmptyArrayIfNull().Should().BeEmpty();
            new List<int> { 1, 2 }.ToEmptyArrayIfNull().Should().Equal(1, 2);
        }

        [Fact]
        public void ToNullIfEmpty_NullEmptyAndFilled_ReturnsNullOrSameItems()
        {
            ((IEnumerable<int>?)null).ToNullIfEmpty().Should().BeNull();
            Array.Empty<int>().ToNullIfEmpty().Should().BeNull();
            new[] { 1, 2 }.ToNullIfEmpty().Should().Equal(1, 2);
        }

        [Fact]
        public void ToNullIfEmptyArray_NullEmptyAndFilled_ReturnsNullOrItems()
        {
            ((IEnumerable<int>?)null).ToNullIfEmptyArray().Should().BeNull();
            Array.Empty<int>().ToNullIfEmptyArray().Should().BeNull();
            new List<int> { 1, 2 }.ToNullIfEmptyArray().Should().Equal(1, 2);
        }

        [Fact]
        public void ToNullIfEmptyList_NullEmptyAndFilled_ReturnsNullOrItems()
        {
            ((IEnumerable<int>?)null).ToNullIfEmptyList().Should().BeNull();
            Array.Empty<int>().ToNullIfEmptyList().Should().BeNull();
            new[] { 1, 2 }.ToNullIfEmptyList().Should().Equal(1, 2);
        }

        [Fact]
        public void ForEach_Items_AppliesActionToEach()
        {
            Item[] items = [new(1), new(2), new(3)];

            items.ForEach(x => x.Value *= 10);

            items.Select(x => x.Value).Should().Equal(10, 20, 30);
        }

        [Fact]
        public void ForEach_ItemsWithIndex_PassesZeroBasedIndex()
        {
            List<(string Item, int Index)> visited = [];

            new[] { "a", "b", "c" }.ForEach((x, i) => visited.Add((x, i)));

            visited.Should().Equal(("a", 0), ("b", 1), ("c", 2));
        }

        [Fact]
        public void ForEach_NullSequence_DoesNothing()
        {
            int calls = 0;

            ((IEnumerable<int>?)null)!.ForEach(_ => calls++);
            ((IEnumerable<int>?)null)!.ForEach((_, _) => calls++);

            calls.Should().Be(0);
        }

        [Fact]
        public void IsIn_Params_ReturnsTrueOnlyWhenPresent()
        {
            1.IsIn(1, 2, 3).Should().BeTrue();
            4.IsIn(1, 2, 3).Should().BeFalse();
        }

        [Fact]
        public void IsIn_ParamsWithComparer_UsesComparer()
        {
            2.IsIn((x, y) => x == y, 1, 2, 3).Should().BeTrue();
            "A".IsIn((x, y) => string.Equals(x, y, StringComparison.OrdinalIgnoreCase), "a", "b").Should().BeTrue();
            "C".IsIn((x, y) => string.Equals(x, y, StringComparison.OrdinalIgnoreCase), "a", "b").Should().BeFalse();
        }

        [Fact]
        public void IsIn_Enumerable_ReturnsTrueOnlyWhenPresent()
        {
            int[] items = [1, 2, 3];

            1.IsIn(items).Should().BeTrue();
            4.IsIn(items).Should().BeFalse();
        }

        [Fact]
        public void IsIn_NullEnumerable_ReturnsFalse()
        {
            1.IsIn((IEnumerable<int>)null!).Should().BeFalse();
        }

        [Fact]
        public void IsIn_EnumerableWithComparer_UsesComparer()
        {
            int[] items = [1, 2, 3];

            1.IsIn(items, (x, y) => x == y).Should().BeTrue();
            10.IsIn(items, (x, y) => x == y * 10).Should().BeTrue();
            4.IsIn(items, (x, y) => x == y).Should().BeFalse();
        }

        [Fact]
        public void AsList_Value_ReturnsSingleItemList()
        {
            1.AsList().Should().BeOfType<List<int>>().Which.Should().Equal(1);
        }

        [Fact]
        public void AsArray_Value_ReturnsSingleItemArray()
        {
            1.AsArray().Should().Equal(1);
        }

        [Fact]
        public void AsArray_SizeAndSetValueInAll_RepeatsValue()
        {
            7.AsArray(3, setValueInAll: true).Should().Equal(7, 7, 7);
        }

        [Fact]
        public void AsArray_SizeWithoutSetValueInAll_FillsOnlyFirstSlot()
        {
            7.AsArray(3).Should().Equal(7, 0, 0);
        }

        [Fact]
        public void AsArray_SizeZero_ReturnsEmptyArray()
        {
            7.AsArray(0).Should().BeEmpty();
        }

        [Fact]
        public void AsArrayOrNull_NullAndValue_ReturnsNullOrSingleItemArray()
        {
            ((int?)null).AsArrayOrNull().Should().BeNull();
            ((int?)5).AsArrayOrNull().Should().Equal(5);
        }

        [Fact]
        public void AsListOrNull_NullAndValue_ReturnsNullOrSingleItemList()
        {
            ((int?)null).AsListOrNull().Should().BeNull();
            ((int?)5).AsListOrNull().Should().Equal(5);
        }

        [Fact]
        public void Shuffle_Array_KeepsSameElements()
        {
            int[] items = Enumerable.Range(1, 20).ToArray();

            items.Shuffle();

            items.Should().BeEquivalentTo(Enumerable.Range(1, 20));
        }

        [Fact]
        public void Shuffle_SameSeed_ProducesSameOrder()
        {
            int[] first = Enumerable.Range(1, 20).ToArray();
            int[] second = Enumerable.Range(1, 20).ToArray();

            first.Shuffle(new Random(42));
            second.Shuffle(new Random(42));

            first.Should().Equal(second);
            first.Should().NotEqual(Enumerable.Range(1, 20));
        }

        [Fact]
        public void Shuffle_EmptyAndSingleItem_DoNotThrow()
        {
            int[] empty = [];
            int[] single = [1];

            empty.Shuffle();
            single.Shuffle();

            single.Should().Equal(1);
        }

        [Fact]
        public void Split_ExactMultiple_ReturnsFullChunks()
        {
            int[][] chunks = new[] { 1, 2, 3, 4 }.Split(2).ToArray();

            chunks.Should().BeEquivalentTo([new[] { 1, 2 }, [3, 4]], o => o.WithStrictOrdering());
        }

        [Fact]
        public void Split_WithRemainder_LastChunkIsShorter()
        {
            int[][] chunks = new[] { 1, 2, 3, 4, 5 }.Split(2).ToArray();

            chunks.Should().BeEquivalentTo([new[] { 1, 2 }, [3, 4], [5]], o => o.WithStrictOrdering());
        }

        [Fact]
        public void Split_ChunkLargerThanSequence_ReturnsSingleChunk()
        {
            int[][] chunks = new[] { 1, 2 }.Split(10).ToArray();

            chunks.Should().ContainSingle().Which.Should().Equal(1, 2);
        }

        [Fact]
        public void Split_EmptySequence_ReturnsNoChunks()
        {
            Array.Empty<int>().Split(2).Should().BeEmpty();
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void Split_NonPositiveChunkSize_ThrowsFormatException(int chunkSize)
        {
            Action act = () => new[] { 1, 2 }.Split(chunkSize).ToArray();

            act.Should().Throw<FormatException>();
        }

        [Fact]
        public void GetRange_IndexAndLength_ReturnsCopyOfSlice()
        {
            int[] data = [1, 2, 3, 4, 5];

            int[] range = data.GetRange(1, 3);

            range.Should().Equal(2, 3, 4);
            range.Should().NotBeSameAs(data);
        }

        [Fact]
        public void GetRange_OutOfBounds_Throws()
        {
            Action act = () => new[] { 1, 2 }.GetRange(1, 5);

            act.Should().Throw<ArgumentException>();
        }

        [Fact]
        public void AddRange_Items_AddsAllToSet()
        {
            HashSet<int> set = [1];

            set.AddRange([2, 3, 3]);

            set.Should().BeEquivalentTo([1, 2, 3]);
        }
    }
}
