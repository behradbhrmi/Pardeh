namespace Pardeh.UI.Rendering;

/// <summary>
/// A FIFO work queue that can promote one selected path without changing the order of other work.
/// All operations are intended to run on the UI thread alongside SkinPreview's render queue.
/// </summary>
internal sealed class SkinPreviewQueue<T>(Func<T, string> pathOf)
{
    private readonly Queue<T> _items = [];
    private string? _priorityPath;

    public int Count => _items.Count;

    public void Prioritize(string path)
    {
        _priorityPath = path;
        if (_items.Count < 2 || !_items.Any(item => SamePath(pathOf(item), path)))
            return;

        var queued = _items.ToArray();
        _items.Clear();
        foreach (var item in queued.OrderByDescending(item => SamePath(pathOf(item), path)))
            _items.Enqueue(item);
    }

    public void Enqueue(T item)
    {
        if (_priorityPath is not null && SamePath(pathOf(item), _priorityPath))
        {
            var queued = _items.ToArray();
            _items.Clear();
            foreach (var pending in queued.Where(pending => SamePath(pathOf(pending), _priorityPath)))
                _items.Enqueue(pending);
            _items.Enqueue(item);
            foreach (var pending in queued.Where(pending => !SamePath(pathOf(pending), _priorityPath)))
                _items.Enqueue(pending);
        }
        else
            _items.Enqueue(item);
    }

    public T Dequeue() => _items.Dequeue();

    private static bool SamePath(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
