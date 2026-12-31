using Pardeh.UI.Rendering;

namespace Pardeh.Skinning.Tests;

public sealed class SkinPreviewQueueTests
{
    private sealed record Work(string Path, int Dimension);

    [Fact]
    public void Selected_path_moves_a_queued_preview_to_the_front_and_keeps_other_work_fifo()
    {
        var queue = new SkinPreviewQueue<Work>(work => work.Path);
        queue.Enqueue(new Work("a.wsz", 180));
        queue.Enqueue(new Work("b.wsz", 180));
        queue.Enqueue(new Work("c.wsz", 180));

        queue.Prioritize("b.wsz");

        Assert.Equal("b.wsz", queue.Dequeue().Path);
        Assert.Equal("a.wsz", queue.Dequeue().Path);
        Assert.Equal("c.wsz", queue.Dequeue().Path);
    }

    [Fact]
    public void Selected_path_is_prioritized_when_its_load_finishes_after_other_work()
    {
        var queue = new SkinPreviewQueue<Work>(work => work.Path);
        queue.Enqueue(new Work("a.wsz", 180));
        queue.Prioritize("b.wsz");
        queue.Enqueue(new Work("c.wsz", 180));
        queue.Enqueue(new Work("b.wsz", 180));

        Assert.Equal("b.wsz", queue.Dequeue().Path);
        Assert.Equal("a.wsz", queue.Dequeue().Path);
        Assert.Equal("c.wsz", queue.Dequeue().Path);
    }

    [Fact]
    public void Changing_selection_does_not_keep_the_previous_path_urgent()
    {
        var queue = new SkinPreviewQueue<Work>(work => work.Path);
        queue.Enqueue(new Work("a.wsz", 180));
        queue.Enqueue(new Work("b.wsz", 180));
        queue.Prioritize("a.wsz");
        queue.Prioritize("b.wsz");

        Assert.Equal("b.wsz", queue.Dequeue().Path);
        Assert.Equal("a.wsz", queue.Dequeue().Path);
    }

    [Fact]
    public void All_thumbnail_sizes_for_the_selected_skin_share_priority()
    {
        var queue = new SkinPreviewQueue<Work>(work => work.Path);
        queue.Enqueue(new Work("a.wsz", 180));
        queue.Prioritize("b.wsz");
        queue.Enqueue(new Work("b.wsz", 180));
        queue.Enqueue(new Work("b.wsz", 360));

        Assert.Equal(new Work("b.wsz", 180), queue.Dequeue());
        Assert.Equal(new Work("b.wsz", 360), queue.Dequeue());
        Assert.Equal(new Work("a.wsz", 180), queue.Dequeue());
    }
}
