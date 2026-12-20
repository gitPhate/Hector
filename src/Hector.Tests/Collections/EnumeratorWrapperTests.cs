using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Hector.Collections;
using NSubstitute;

namespace Hector.Tests.Collections
{
    public class EnumeratorWrapperTests
    {
        [Fact]
        public void NextValue_Repeated_ReturnsItemsInOrder()
        {
            using EnumeratorWrapper<int> wrapper = new(new[] { 1, 2, 3 });

            wrapper.NextValue.Should().Be(1);
            wrapper.NextValue.Should().Be(2);
            wrapper.Current.Should().Be(2);
        }

        [Fact]
        public void NextValue_Exhausted_ThrowsInvalidOperationException()
        {
            using EnumeratorWrapper<int> wrapper = new(new[] { 1 });
            _ = wrapper.NextValue;

            Func<int> act = () => wrapper.NextValue;

            act.Should().Throw<InvalidOperationException>();
        }

        [Fact]
        public void SafeNextValue_Exhausted_ReturnsDefault()
        {
            using EnumeratorWrapper<int> wrapper = new(new[] { 1 });
            _ = wrapper.SafeNextValue;

            wrapper.SafeNextValue.Should().Be(0);
        }

        [Fact]
        public void SafeNextValue_ReferenceTypeExhausted_ReturnsNull()
        {
            using EnumeratorWrapper<string> wrapper = new(Array.Empty<string>());

            wrapper.SafeNextValue.Should().BeNull();
        }

        [Fact]
        public void GetRangeValues_Consecutive_ContinuesWhereThePreviousStopped()
        {
            using EnumeratorWrapper<int> wrapper = new(Enumerable.Range(1, 9));

            wrapper.GetRangeValues(3).ToArray().Should().Equal(1, 2, 3);
            wrapper.GetRangeValues(4).ToArray().Should().Equal(4, 5, 6, 7);
        }

        [Fact]
        public void GetRangeValues_MoreThanAvailable_ReturnsRemainingItems()
        {
            using EnumeratorWrapper<int> wrapper = new(new[] { 1, 2, 3 });

            wrapper.GetRangeValues(12).ToArray().Should().Equal(1, 2, 3);
        }

        [Fact]
        public void GetRangeValues_ZeroSize_ReturnsEmptyWithoutConsuming()
        {
            using EnumeratorWrapper<int> wrapper = new(new[] { 1, 2 });

            wrapper.GetRangeValues(0).ToArray().Should().BeEmpty();
            wrapper.NextValue.Should().Be(1);
        }

        [Fact]
        public void Constructor_Enumerator_ReadsFromIt()
        {
            using EnumeratorWrapper<int> wrapper = new(new List<int> { 5, 6 }.GetEnumerator());

            wrapper.NextValue.Should().Be(5);
        }

        [Fact]
        public void Dispose_Wrapper_DisposesUnderlyingEnumerator()
        {
            IEnumerator<int> enumerator = Substitute.For<IEnumerator<int>>();
            EnumeratorWrapper<int> wrapper = new(enumerator);

            wrapper.Dispose();

            enumerator.Received(1).Dispose();
        }
    }
}
