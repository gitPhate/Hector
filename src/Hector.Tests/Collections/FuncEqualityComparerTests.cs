using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Hector.Collections;

namespace Hector.Tests.Collections
{
    public class FuncEqualityComparerTests
    {
        private sealed class Entity
        {
            public int Dosage { get; init; }
            public string? Drug { get; init; }
            public string? Diagnosis { get; init; }
            public DateTime? Date { get; init; }
        }

        private static readonly Entity[] _data =
        [
            new() { Dosage = 1, Drug = "a", Diagnosis = "c" },
            new() { Dosage = 1, Drug = "b", Diagnosis = null }
        ];

        [Fact]
        public void Create_CustomFunctions_UsesThemForEqualsAndHashCode()
        {
            FuncEqualityComparer<string> comparer = FuncEqualityComparer<string>.Create(
                s => s.ToLowerInvariant().GetHashCode(),
                (x, y) => string.Equals(x, y, StringComparison.OrdinalIgnoreCase));

            comparer.Equals("HECTOR", "hector").Should().BeTrue();
            comparer.Equals("hector", "other").Should().BeFalse();
            comparer.GetHashCode("HECTOR").Should().Be(comparer.GetHashCode("hector"));
        }

        [Fact]
        public void ByProperty_DistinctPropertyValues_KeepsAllItems()
        {
            _data.Distinct(FuncEqualityComparer<Entity>.ByProperty(x => x.Drug)).Should().HaveCount(2);
        }

        [Fact]
        public void ByProperty_SamePropertyValues_CollapsesItems()
        {
            _data.Distinct(FuncEqualityComparer<Entity>.ByProperty(x => x.Dosage)).Should().ContainSingle();
        }

        [Fact]
        public void ByProperty_OneNullAndOneValue_AreNotEqual()
        {
            _data.Distinct(FuncEqualityComparer<Entity>.ByProperty(x => x.Diagnosis)).Should().HaveCount(2);
        }

        [Fact]
        public void ByProperty_BothNullAndNullValuesEqual_AreEqual()
        {
            _data.Distinct(FuncEqualityComparer<Entity>.ByProperty(x => x.Date)).Should().ContainSingle();
        }

        [Fact]
        public void ByProperty_BothNullAndNullValuesNotEqual_AreNotEqual()
        {
            FuncEqualityComparer<Entity> comparer = FuncEqualityComparer<Entity>.ByProperty(x => x.Date, nullValuesEqual: false);

            _data.Distinct(comparer).Should().HaveCount(2);
        }

        [Fact]
        public void ByProperty_NullItems_AreEqualWhenNullValuesEqual()
        {
            FuncEqualityComparer<Entity> comparer = FuncEqualityComparer<Entity>.ByProperty(x => x.Drug);

            comparer.Equals(null, null).Should().BeTrue();
            comparer.Equals(null, _data[0]).Should().BeFalse();
        }

        [Fact]
        public void ByProperty_EqualItems_HaveSameHashCode()
        {
            FuncEqualityComparer<Entity> comparer = FuncEqualityComparer<Entity>.ByProperty(x => x.Dosage);

            comparer.GetHashCode(_data[0]).Should().Be(comparer.GetHashCode(_data[1]));
        }

        [Fact]
        public void ByProperty_UsedInHashSet_DeduplicatesByProperty()
        {
            HashSet<Entity> set = new(_data, FuncEqualityComparer<Entity>.ByProperty(x => x.Dosage));

            set.Should().ContainSingle();
        }
    }
}
