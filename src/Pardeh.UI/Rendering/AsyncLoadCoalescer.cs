// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: AsyncLoadCoalescer.cs
// 
// ====================================================

using System.Collections.Concurrent;

namespace Pardeh.UI.Rendering;

/// <summary>Shares one asynchronous load per key and removes the entry on success or failure.</summary>
internal sealed class AsyncLoadCoalescer<TKey, TValue> where TKey : notnull
{

    private readonly ConcurrentDictionary<TKey, Lazy<Task<TValue>>> _loads = new();

    public Task<TValue> GetOrLoad(TKey key, Func<Task<TValue>> loader)
    {
        ArgumentNullException.ThrowIfNull(loader);
        var entry = _loads.GetOrAdd(key,
            _ => new Lazy<Task<TValue>>(loader, LazyThreadSafetyMode.ExecutionAndPublication));

        return AwaitAndRemove(key, entry);
    }

    private async Task<TValue> AwaitAndRemove(TKey key, Lazy<Task<TValue>> entry)
    {
        try
        {
            return await entry.Value.ConfigureAwait(false);
        }
        finally
        {
            // Remove only this generation; an older waiter must never remove a newer retry.
            ((ICollection<KeyValuePair<TKey, Lazy<Task<TValue>>>>)_loads).Remove(
                new KeyValuePair<TKey, Lazy<Task<TValue>>>(key, entry));
        }
    }

}