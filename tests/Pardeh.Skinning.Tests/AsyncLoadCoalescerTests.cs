// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: AsyncLoadCoalescerTests.cs
// 
// ====================================================

using Pardeh.UI.Rendering;

namespace Pardeh.Skinning.Tests;

public sealed class AsyncLoadCoalescerTests
{
    [Fact]
    public async Task Concurrent_requests_for_one_key_share_a_single_load()
    {
        var coalescer = new AsyncLoadCoalescer<string, int>();
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;

        var requests = Enumerable.Range(0, 32)
            .Select(_ => coalescer.GetOrLoad("same-album", async () =>
            {
                Interlocked.Increment(ref calls);
                return await release.Task;
            }))
            .ToArray();

        Assert.Equal(1, Volatile.Read(ref calls));
        release.SetResult(42);
        var results = await Task.WhenAll(requests);

        Assert.All(results, result => Assert.Equal(42, result));
        Assert.Equal(1, Volatile.Read(ref calls));
    }

    [Fact]
    public async Task Different_keys_load_independently()
    {
        var coalescer = new AsyncLoadCoalescer<string, int>();
        var releaseA = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseB = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;

        var a = coalescer.GetOrLoad("album-a", async () =>
        {
            Interlocked.Increment(ref calls);
            return await releaseA.Task;
        });
        var b = coalescer.GetOrLoad("album-b", async () =>
        {
            Interlocked.Increment(ref calls);
            return await releaseB.Task;
        });

        Assert.Equal(2, Volatile.Read(ref calls));
        releaseA.SetResult(1);
        releaseB.SetResult(2);
        Assert.Equal(new[] { 1, 2 }, await Task.WhenAll(a, b));
    }

    [Fact]
    public async Task Failed_load_is_removed_so_a_later_request_can_retry()
    {
        var coalescer = new AsyncLoadCoalescer<string, int>();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            coalescer.GetOrLoad("retry", () => Task.FromException<int>(new InvalidOperationException("decode failed"))));

        var retry = await coalescer.GetOrLoad("retry", () => Task.FromResult(7));

        Assert.Equal(7, retry);
    }
}
