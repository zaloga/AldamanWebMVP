using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;

namespace Aldaman.Web.Infrastructure;

/// <summary>
/// No-op <see cref="IMemoryCache"/> implementation used when caching is disabled (e.g., in development).
/// </summary>
internal sealed class NoMemmoryCache : IMemoryCache
{
    public ICacheEntry CreateEntry(object key) => new NoCacheEntry(key);

    public void Remove(object key)
    {
    }

    public bool TryGetValue(object key, out object? value)
    {
        value = null;
        return false;
    }

    public void Dispose()
    {
    }

    private sealed class NoCacheEntry : ICacheEntry
    {
        public NoCacheEntry(object key)
        {
            Key = key;
        }

        public object Key { get; }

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
