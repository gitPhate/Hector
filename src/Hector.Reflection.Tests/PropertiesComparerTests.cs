using System;
using FluentAssertions;
using Hector.Reflection;

namespace Hector.Reflection.Tests
{
    public class PropertiesComparerTests
    {
        [Fact]
        public void CompareProperties_SameValuesWithExclusion_ReturnsTrue()
        {
            DateTime date = new(2024, 5, 17);
            Entity obj = new() { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = date };
            Entity2 obj2 = new() { Dosage = 50, Drug = "Drug Z", Diagnosis = "Problem Z", Date = date };

            bool equals = PropertiesComparer.CompareProperties(obj, obj2);
            equals.Should().BeTrue();

            equals = PropertiesComparer.CompareProperties(obj, obj2, ["Dosage", "Drug"]);
            equals.Should().BeTrue();
        }
    }
}
