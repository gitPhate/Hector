using System.Collections.Generic;
using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    public class DictionaryExtensionMethodsTests
    {
        [Fact]
        public void GetValues_Keys_ReturnsValuesInKeyOrder()
        {
            Dictionary<int, int> dict = new()
            {
                {1, 1},
                {2, 2}
            };

            dict
                .GetValues([1, 2])
                .Should().Equal(1, 2);
        }
    }
}
