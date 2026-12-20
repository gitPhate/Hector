using System.Collections.Generic;
using System.Linq;
using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    record Item
    {
        public int Value { get; set; }

        public Item(int value)
        {
            Value = value;
        }
    }

    public class CollectionsExtensionMethodsTests
    {
        [Theory]
        [InlineData(new int[] { 1, 2, 3 })]
        [InlineData(null)]

        public void IsNullOrEmpty_NullOrNonEmptyArray_ReturnsTrueOnlyForNull(int[]? arr)
        {
            bool outcome = arr.IsNullOrEmpty();
            outcome.Should().Be(arr is null);
        }

        [Theory]
        [InlineData(new int[] { 1, 2, 3 })]
        [InlineData(null)]
        public void IsNotNullAndNotEmptyList_NullOrNonEmptyArray_ReturnsTrueOnlyForNonNull(int[]? arr)
        {
            bool outcome = arr.IsNotNullAndNotEmptyList();
            outcome.Should().Be(arr is not null);
        }

        [Fact]
        public void ToEmptyIfNull_Null_ReturnsEmpty()
        {
            int[]? arr = null;
            var outcome = arr.ToEmptyIfNull();
            outcome.Should().BeEmpty();
        }

        [Fact]
        public void ToNullIfEmpty_EmptyArray_ReturnsNull()
        {
            int[] arr = [];
            var outcome = arr.ToNullIfEmpty();
            outcome.Should().BeNull();
        }

        [Fact]
        public void ToEmptyListIfNull_Null_ReturnsEmptyList()
        {
            int[]? arr = null;
            List<int> outcome = arr.ToEmptyListIfNull();
            outcome.Should().BeEmpty();
        }

        [Fact]
        public void ToEmptyArrayIfNull_Null_ReturnsEmptyArray()
        {
            int[]? arr = null;
            int[] outcome = arr.ToEmptyArrayIfNull();
            outcome.Should().BeEmpty();
        }

        [Fact]
        public void ToNullIfEmptyArray_EmptyArray_ReturnsNull()
        {
            int[] arr = [];
            int[]? outcome = arr.ToNullIfEmptyArray();
            outcome.Should().BeNull();
        }

        [Fact]
        public void ToNullIfEmptyList_EmptyArray_ReturnsNull()
        {
            int[] arr = [];
            List<int>? outcome = arr.ToNullIfEmptyList();
            outcome.Should().BeNull();
        }

        [Fact]
        public void ForEach_Items_AppliesAction()
        {
            Item[] arr = [new(1), new(2), new(3)];
            arr.ForEach(x => x.Value = 0);
            arr.Should().OnlyContain(x => x.Value == 0);
        }

        [Fact]
        public void ForEach_ItemsWithIndex_AppliesAction()
        {
            Item[] arr = [new(1), new(2), new(3)];
            arr.ForEach((x, i) => x.Value = 0);
            arr.Should().OnlyContain(x => x.Value == 0);
        }

        [Fact]
        public void IsIn_ParamsContainsValue_ReturnsTrue()
        {
            bool outcome = 1.IsIn(1, 2, 3);
            outcome.Should().BeTrue();
        }

        [Fact]
        public void IsIn_ParamsWithComparer_ReturnsTrue()
        {
            bool outcome = 2.IsIn((x, y) => x == y, 1, 2, 3);
            outcome.Should().BeTrue();
        }

        [Fact]
        public void IsIn_EnumerableContainsValue_ReturnsTrue()
        {
            int[] arr = [1, 2, 3];
            bool outcome = 1.IsIn(arr);
            outcome.Should().BeTrue();
        }

        [Fact]
        public void IsIn_EnumerableWithComparer_ReturnsTrue()
        {
            int[] arr = [1, 2, 3];
            bool outcome = 1.IsIn(arr, (x, y) => x == y);
            outcome.Should().BeTrue();
        }

        [Fact]
        public void AsList_Value_ReturnsSingleItemList()
        {
            List<int> outcome = 1.AsList();
            outcome.Should()
                .BeOfType<List<int>>()
                .And.ContainSingle();
        }

        [Fact]
        public void AsArray_Value_ReturnsSingleItemArray()
        {
            int[] outcome = 1.AsArray();
            outcome.Should()
                .BeOfType<int[]>()
                .And.ContainSingle();
        }

        [Fact]
        public void AsArray_SizeAndValue_RepeatsValue()
        {
            int i = 1, l = 2;
            int[] outcome = i.AsArray(l, true);
            outcome.Should()
                .BeOfType<int[]>()
                .And.HaveCount(l)
                .And.OnlyContain(x => x == i);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(null)]
        public void AsArrayOrNull_NullableValue_ReturnsNullForNull(int? item)
        {
            bool itemIsNull = item is null;
            int?[]? outcome = item.AsArrayOrNull();

            if (itemIsNull)
            {
                outcome.Should().BeNull();
            }
            else
            {
                outcome.Should().NotBeNull()
                    .And.ContainSingle()
                    .Which.Should().Be(item);
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(null)]
        public void AsListOrNull_NullableValue_ReturnsNullForNull(int? item)
        {
            bool itemIsNull = item is null;
            List<int?>? outcome = item.AsListOrNull();

            if (itemIsNull)
            {
                outcome.Should().BeNull();
            }
            else
            {
                outcome.Should().NotBeNull()
                    .And.ContainSingle()
                    .Which.Should().Be(item);
            }
        }

        [Fact]
        public void Shuffle_Sequence_ChangesOrder()
        {
            int[] arr = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
            arr.Shuffle();
            arr.Should().NotBeInAscendingOrder();
        }

        [Fact]
        public void Split_ChunkSize_ProducesChunksOfSize()
        {
            int[] arr = [1, 2, 3, 4];
            var matrix = arr.Split(2);
            matrix.Should().AllSatisfy(x => x.Should().HaveCount(2));
        }

        [Fact]
        public void MergeLeftAndRight_OverlappingKeys_PrecedenceFollowsSide()
        {
            Dictionary<int, int> dictSource = new()
            {
                {1, 1},
                {2, 2}
            };

            Dictionary<int, int> dictDest = new()
            {
                {1, 4},
                {2, 5},
                {3, 6}
            };

            Dictionary<int, int> res = dictSource.MergeLeft(dictDest);
            res[1].Should().Be(1);
            res[2].Should().Be(2);
            res[3].Should().Be(6);

            res = dictSource.MergeRight(dictDest);
            res[1].Should().Be(4);
            res[2].Should().Be(5);
            res[3].Should().Be(6);
        }

        [Fact]
        public void MergeLeftAndRight_EmptyDictionary_ReturnsOther()
        {
            Dictionary<int, int> dictSource = new()
            {
                {1, 1},
                {2, 2}
            };

            Dictionary<int, int> dictDest = [];

            Dictionary<int, int> res = dictSource.MergeLeft(dictDest);
            res[1].Should().Be(1);
            res[2].Should().Be(2);

            res = dictSource.MergeRight(dictDest);
            res[1].Should().Be(1);
            res[2].Should().Be(2);

            dictSource = [];
            dictDest = new()
            {
                {1, 1},
                {2, 2}
            };

            res = dictSource.MergeLeft(dictDest);
            res[1].Should().Be(1);
            res[2].Should().Be(2);

            res = dictSource.MergeRight(dictDest);
            res[1].Should().Be(1);
            res[2].Should().Be(2);
        }

        [Fact]
        public void AddRange_Items_AddsAllInOrder()
        {
            HashSet<int> set = [];
            int[] items = [1, 2, 3];
            set.AddRange(items);

            set.Should()
                .NotBeEmpty()
                .And.ContainInOrder(items);
        }
    }
}
