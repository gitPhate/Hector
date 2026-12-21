using System;
using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    public class TimeExtensionMethodsTests
    {
        [Fact]
        public void IntUnits_Value_ReturnsTimeSpanOfThatUnit()
        {
            2.Milliseconds().Should().Be(TimeSpan.FromMilliseconds(2));
            2.Seconds().Should().Be(TimeSpan.FromSeconds(2));
            2.Minutes().Should().Be(TimeSpan.FromMinutes(2));
            2.Hours().Should().Be(TimeSpan.FromHours(2));
            2.Days().Should().Be(TimeSpan.FromDays(2));
        }

        [Fact]
        public void DoubleUnits_Value_ReturnsTimeSpanOfThatUnit()
        {
            1.5.Milliseconds().Should().Be(TimeSpan.FromMilliseconds(1.5));
            1.5.Seconds().Should().Be(TimeSpan.FromSeconds(1.5));
            1.5.Minutes().Should().Be(TimeSpan.FromMinutes(1.5));
            1.5.Hours().Should().Be(TimeSpan.FromHours(1.5));
            1.5.Days().Should().Be(TimeSpan.FromDays(1.5));
        }

        [Fact]
        public void And_Offset_ReturnsSum()
        {
            1.Hours().And(30.Minutes()).Should().Be(TimeSpan.FromMinutes(90));
        }
    }
}
