using System;
using System.Linq;
using FluentAssertions;
using Hector.Collections;

namespace Hector.Tests.Collections
{
    public class FuncEqualityComparerTests
    {
        [Fact]
        public void FuncEqualityComparer_ByProperty_ComparesByExtractedValue()
        {
            Entity[] data =
            [
                new Entity
                {
                    Dosage = 1,
                    Drug = "a",
                    Diagnosis = "c"
                },
                new Entity
                {
                    Dosage = 1,
                    Drug = "b",
                    Diagnosis = null
                }
            ];

            data.Distinct(FuncEqualityComparer<Entity>.ByProperty(x => x.Drug!)).Should().HaveCount(2);
            data.Distinct(FuncEqualityComparer<Entity>.ByProperty(x => x.Dosage)).Should().ContainSingle();
            data.Distinct(FuncEqualityComparer<Entity>.ByProperty(x => x.Diagnosis)).Should().HaveCount(2);
            data.Distinct(FuncEqualityComparer<Entity>.ByProperty(x => x.Date)).Should().ContainSingle();
        }

        private class Entity
        {
            public int Dosage { get; set; }
            public string? Drug { get; set; }
            public string? Diagnosis { get; set; }
            public DateTime? Date { get; set; }
        }
    }
}
