using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;
using System;
using System.Collections.Generic;

namespace Hector.Testing.Support
{
    /// <summary>An <see cref="IMemoryCache"/> that stores nothing, for tests that must not share cache state.</summary>
    public sealed class NoOpMemoryCache : IMemoryCache
    {
        public ICacheEntry CreateEntry(object key) => new NoOpCacheEntry(key);

        public bool TryGetValue(object key, out object? value)
        {
            value = null;
            return false;
        }

        public void Remove(object key)
        {
        }

        public void Dispose()
        {
        }

        private sealed class NoOpCacheEntry(object key) : ICacheEntry
        {
            public object Key { get; } = key;
            public object? Value { get; set; }
            public DateTimeOffset? AbsoluteExpiration { get; set; }
            public TimeSpan? AbsoluteExpirationRelativeToNow { get; set; }
            public TimeSpan? SlidingExpiration { get; set; }
            public IList<IChangeToken> ExpirationTokens { get; } = [];
            public IList<PostEvictionCallbackRegistration> PostEvictionCallbacks { get; } = [];
            public CacheItemPriority Priority { get; set; }
            public long? Size { get; set; }

            public void Dispose()
            {
            }
        }
    }
}
