using FluentAssertions;

namespace Hector.Tests
{
    public class SingletonTests
    {
        public class CountedService
        {
            public static int Instances;

            public CountedService() => Instances++;
        }

        public class OtherService
        {
        }

        [Fact]
        public void Instance_AccessedRepeatedly_ReturnsSameInstanceCreatedOnce()
        {
            CountedService first = Singleton<CountedService>.Instance;
            CountedService second = Singleton<CountedService>.Instance;

            second.Should().BeSameAs(first);
            CountedService.Instances.Should().Be(1);
        }

        [Fact]
        public void Instance_DifferentTypes_ReturnsDistinctInstancesPerType()
        {
            object service = Singleton<OtherService>.Instance;

            service.Should().BeOfType<OtherService>();
            service.Should().NotBeSameAs(Singleton<CountedService>.Instance);
        }
    }
}
