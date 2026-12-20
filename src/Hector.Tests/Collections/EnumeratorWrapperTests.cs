using System;
using System.Linq;
using FluentAssertions;
using Hector.Collections;

namespace Hector.Tests.Collections
{
    public class EnumeratorWrapperTests
    {
        [Fact]
        public void EnumeratorWrapper_ReadThroughData_ReturnsValuesAndThrowsWhenExhausted()
        {
            int[] data = [1, 2, 3, 4, 5, 6, 7, 8, 9];
            using EnumeratorWrapper<int> enumeratorWrapper = new(data);

            enumeratorWrapper.NextValue.Should().Be(data[0]);

            enumeratorWrapper.Current.Should().Be(data[0]);

            enumeratorWrapper.GetRangeValues(3)
                .ToArray() //calculating the enumerable to prevent FluentAssertion's methods to move forward
                .Should().NotBeNullOrEmpty()
                .And.HaveCount(3)
                .And.BeInAscendingOrder();

            enumeratorWrapper.GetRangeValues(4)
                .ToArray() //calculating the enumerable to prevent FluentAssertion's methods to move forward
                .Should().NotBeNullOrEmpty()
                .And.HaveCount(4)
                .And.BeInAscendingOrder();

            enumeratorWrapper.SafeNextValue.Should().Be(data[8]);

            enumeratorWrapper.SafeNextValue.Should().Be(0);
            enumeratorWrapper.Invoking(x => x.NextValue).Should().Throw<InvalidOperationException>();

            using EnumeratorWrapper<int> enumeratorWrapper2 = new(data);
            enumeratorWrapper2
                .GetRangeValues(12)
                .ToArray() //calculating the enumerable to prevent FluentAssertion's methods to move forward
                .Should().NotBeNullOrEmpty()
                .And.HaveCount(9)
                .And.BeInAscendingOrder();
        }
    }
}
