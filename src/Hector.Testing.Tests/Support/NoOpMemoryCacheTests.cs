using FluentAssertions;
using Hector.Testing.Support;
using Microsoft.Extensions.Caching.Memory;
using System;

namespace Hector.Testing.Tests.Support
{
    public class NoOpMemoryCacheTests
    {
        [Fact]
        public void TryGetValue_AfterSet_ReturnsFalse()
        {
            using NoOpMemoryCache cache = new();
            cache.Set("key", "value");

            bool found = cache.TryGetValue("key", out object? value);

            found.Should().BeFalse();
            value.Should().BeNull();
        }

        [Fact]
        public void Remove_MissingKey_DoesNotThrow()
        {
            using NoOpMemoryCache cache = new();

            Action act = () => cache.Remove("missing");

            act.Should().NotThrow();
        }
    }
}
