using System;
using System.Collections.Generic;
using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    public class DictionaryExtensionMethodsTests
    {
        private static readonly Dictionary<int, string> _sample = new() { { 1, "one" }, { 2, "two" }, { 3, "three" } };

        [Fact]
        public void GetValues_Keys_ReturnsValuesInKeyOrder()
        {
            _sample.GetValues([3, 1]).Should().Equal("three", "one");
        }

        [Fact]
        public void GetValues_MissingKeys_AreSkipped()
        {
            _sample.GetValues([1, 99, 2]).Should().Equal("one", "two");
        }

        [Fact]
        public void GetValues_NullKeys_ReturnsEmpty()
        {
            _sample.GetValues(null!).Should().BeEmpty();
        }

        [Fact]
        public void MergeLeft_OverlappingKeys_KeepsExistingValues()
        {
            Dictionary<int, int> source = new() { { 1, 1 }, { 2, 2 } };
            Dictionary<int, int> other = new() { { 1, 4 }, { 2, 5 }, { 3, 6 } };

            source.MergeLeft(other).Should().BeEquivalentTo(new Dictionary<int, int> { { 1, 1 }, { 2, 2 }, { 3, 6 } });
        }

        [Fact]
        public void MergeRight_OverlappingKeys_OverridesWithOtherValues()
        {
            Dictionary<int, int> source = new() { { 1, 1 }, { 2, 2 } };
            Dictionary<int, int> other = new() { { 1, 4 }, { 2, 5 }, { 3, 6 } };

            source.MergeRight(other).Should().BeEquivalentTo(new Dictionary<int, int> { { 1, 4 }, { 2, 5 }, { 3, 6 } });
        }

        [Fact]
        public void Merge_OneSideEmpty_ReturnsTheOtherSide()
        {
            Dictionary<int, int> filled = new() { { 1, 1 }, { 2, 2 } };

            filled.MergeLeft([]).Should().BeEquivalentTo(filled);
            filled.MergeRight([]).Should().BeEquivalentTo(filled);
            new Dictionary<int, int>().MergeLeft(filled).Should().BeEquivalentTo(filled);
            new Dictionary<int, int>().MergeRight(filled).Should().BeEquivalentTo(filled);
        }

        [Fact]
        public void MergeLeft_SeveralDictionaries_FirstOccurrenceWins()
        {
            Dictionary<int, string> source = new() { { 1, "source" } };
            Dictionary<int, string> second = new() { { 1, "second" }, { 2, "second" } };
            Dictionary<int, string> third = new() { { 2, "third" }, { 3, "third" } };

            source.MergeLeft(second, third).Should().BeEquivalentTo(
                new Dictionary<int, string> { { 1, "source" }, { 2, "second" }, { 3, "third" } });
        }

        [Fact]
        public void MergeRight_SeveralDictionaries_LastOccurrenceWins()
        {
            Dictionary<int, string> source = new() { { 1, "source" } };
            Dictionary<int, string> second = new() { { 1, "second" }, { 2, "second" } };
            Dictionary<int, string> third = new() { { 2, "third" }, { 3, "third" } };

            source.MergeRight(second, third).Should().BeEquivalentTo(
                new Dictionary<int, string> { { 1, "second" }, { 2, "third" }, { 3, "third" } });
        }

        [Fact]
        public void Merge_Dictionaries_DoesNotMutateInputs()
        {
            Dictionary<int, int> source = new() { { 1, 1 } };
            Dictionary<int, int> other = new() { { 1, 2 }, { 2, 2 } };

            source.MergeRight(other);

            source.Should().BeEquivalentTo(new Dictionary<int, int> { { 1, 1 } });
            other.Should().BeEquivalentTo(new Dictionary<int, int> { { 1, 2 }, { 2, 2 } });
        }

        [Fact]
        public void Merge_SourceWithCustomComparer_KeepsComparer()
        {
            Dictionary<string, int> source = new(StringComparer.OrdinalIgnoreCase) { { "a", 1 } };

            Dictionary<string, int> merged = source.MergeRight(new Dictionary<string, int> { { "b", 2 } });

            merged.Should().ContainKey("A").And.ContainKey("B");
        }
    }
}
