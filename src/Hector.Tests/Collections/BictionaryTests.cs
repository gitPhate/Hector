using System;
using System.Collections.Generic;
using FluentAssertions;
using Hector.Collections;

namespace Hector.Tests.Collections
{
    public class BictionaryTests
    {
        private static Bictionary<int, string> CreateSample() =>
            new(new Dictionary<int, string> { { 1, "one" }, { 2, "two" }, { 3, "three" } });

        [Fact]
        public void Lookup_ExistingEntries_ReturnsMappedValuesInBothDirections()
        {
            Bictionary<int, string> bictionary = CreateSample();

            bictionary.GetForwardValueOrDefault(2).Should().Be("two");
            bictionary.GetReverseValueOrDefault("three").Should().Be(3);
        }

        [Fact]
        public void Lookup_MissingEntries_ReturnsTypeDefault()
        {
            Bictionary<int, string> bictionary = CreateSample();

            bictionary.GetForwardValueOrDefault(99).Should().BeNull();
            bictionary.GetReverseValueOrDefault("missing").Should().Be(0);
        }

        [Fact]
        public void Lookup_MissingEntriesWithExplicitDefault_ReturnsThatDefault()
        {
            Bictionary<int, string> bictionary = CreateSample();

            bictionary.GetForwardValueOrDefault(99, "none").Should().Be("none");
            bictionary.GetReverseValueOrDefault("missing", -1).Should().Be(-1);
        }

        [Fact]
        public void Constructor_Tuples_BuildsBothDirections()
        {
            Bictionary<int, string> bictionary = new(new (int, string)[] { (1, "one"), (2, "two") });

            bictionary.GetForwardValueOrDefault(1).Should().Be("one");
            bictionary.GetReverseValueOrDefault("two").Should().Be(2);
        }

        [Fact]
        public void Constructor_NullTuples_BuildsEmptyBictionary()
        {
            Bictionary<int, string> bictionary = new((IEnumerable<(int, string)>)null!);

            bictionary.GetForwardValueOrDefault(1).Should().BeNull();
        }

        [Fact]
        public void Constructor_DuplicateValues_ThrowsArgumentException()
        {
            Func<Bictionary<int, string>> act = () => new(new Dictionary<int, string> { { 1, "same" }, { 2, "same" } });

            act.Should().Throw<ArgumentException>();
        }

        [Fact]
        public void Constructor_DuplicateKeysInTuples_ThrowsArgumentException()
        {
            Func<Bictionary<int, string>> act = () => new(new (int, string)[] { (1, "a"), (1, "b") });

            act.Should().Throw<ArgumentException>();
        }

        [Fact]
        public void Lookup_SourceDictionaryChangedAfterwards_IsNotAffected()
        {
            Dictionary<int, string> source = new() { { 1, "one" } };
            Bictionary<int, string> bictionary = new(source);

            source[2] = "two";

            bictionary.GetForwardValueOrDefault(2).Should().BeNull();
        }
    }
}
