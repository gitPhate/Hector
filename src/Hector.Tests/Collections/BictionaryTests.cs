using System.Collections.Generic;
using FluentAssertions;
using Hector.Collections;

namespace Hector.Tests.Collections
{
    public class BictionaryTests
    {
        [Fact]
        public void Bictionary_ForwardAndReverseLookup_ReturnsMappedValues()
        {
            Dictionary<int, string> dict = new()
            {
                { 1, "one" },
                { 2, "two" },
                { 3, "three" }
            };

            Bictionary<int, string> bictionary = new(dict);

            bictionary.GetForwardValueOrDefault(1).Should().Be("one");
            bictionary.GetReverseValueOrDefault("one").Should().Be(1);
        }
    }
}
