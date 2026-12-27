using System.Collections.ObjectModel;
using DunnaePlayer.Models;

namespace DunnaePlayer.Services;

/// <summary>Ordered playlist with shuffle and repeat navigation.</summary>
public sealed class Playlist
{
    private readonly Random _random;
    private List<PlaylistItem> _shuffleOrder = new();

    public Playlist(Random? random = null) => _random = random ?? new Random();

    public ObservableCollection<PlaylistItem> Items { get; } = new();

    public PlaylistItem? Current { get; private set; }

    public RepeatMode Repeat { get; set; } = RepeatMode.Off;

    public bool Shuffle
    {
        get => _shuffle;
        set
        {
            _shuffle = value;
            RebuildShuffle();
        }
    }

    private bool _shuffle;

    public PlaylistItem? Find(string path) =>
        Items.FirstOrDefault(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase));

    /// <summary>Append paths that are not already present and return the new items.</summary>
    public List<PlaylistItem> Add(IEnumerable<string> paths)
    {
        var existing = new HashSet<string>(Items.Select(i => i.Path), StringComparer.OrdinalIgnoreCase);
        var added = new List<PlaylistItem>();
        foreach (var path in paths)
        {
            if (!existing.Add(path)) continue;
            var item = new PlaylistItem(path);
            Items.Add(item);
            added.Add(item);
        }

        if (added.Count > 0 && Shuffle)
        {
            // Insert new items at random positions after the current one.
            var start = Current is null ? 0 : _shuffleOrder.IndexOf(Current) + 1;
            foreach (var item in added)
                _shuffleOrder.Insert(_random.Next(start, _shuffleOrder.Count + 1), item);
        }
        return added;
    }

    public void SetCurrent(PlaylistItem? item)
    {
        if (Current is not null) Current.IsCurrent = false;
        Current = item is not null && Items.Contains(item) ? item : null;
        if (Current is not null) Current.IsCurrent = true;
    }

    /// <summary>Remove an item. Returns the item that should follow when the current one was removed.</summary>
    public PlaylistItem? Remove(PlaylistItem item)
    {
        var index = Items.IndexOf(item);
        if (index < 0) return null;

        PlaylistItem? successor = null;
        if (ReferenceEquals(item, Current))
        {
            var order = Order();
            var pos = order.IndexOf(item);
            successor = pos + 1 < order.Count ? order[pos + 1] : pos > 0 ? order[pos - 1] : null;
            SetCurrent(null);
        }

        Items.RemoveAt(index);
        _shuffleOrder.Remove(item);
        return successor;
    }

    public void Clear()
    {
        SetCurrent(null);
        Items.Clear();
        _shuffleOrder.Clear();
    }

    /// <param name="automatic">True when the current file finished on its own.</param>
    public PlaylistItem? Next(bool automatic)
    {
        if (Items.Count == 0) return null;
        if (Current is null) return Order()[0];
        if (automatic && Repeat == RepeatMode.One) return Current;

        var order = Order();
        var pos = order.IndexOf(Current);
        if (pos + 1 < order.Count) return order[pos + 1];

        if (Repeat == RepeatMode.Off) return null;

        if (Shuffle && Items.Count > 1)
        {
            var last = Current;
            RebuildShuffle(keepCurrentFirst: false);
            if (ReferenceEquals(_shuffleOrder[0], last))
                (_shuffleOrder[0], _shuffleOrder[^1]) = (_shuffleOrder[^1], _shuffleOrder[0]);
            return _shuffleOrder[0];
        }
        return order[0];
    }

    public PlaylistItem? Previous()
    {
        if (Items.Count == 0) return null;
        if (Current is null) return Order()[0];
        var order = Order();
        var pos = order.IndexOf(Current);
        if (pos > 0) return order[pos - 1];
        return Repeat == RepeatMode.All ? order[^1] : Current;
    }

    private IList<PlaylistItem> Order() => Shuffle ? _shuffleOrder : Items;

    private void RebuildShuffle(bool keepCurrentFirst = true)
    {
        _shuffleOrder = Items.ToList();
        for (var i = _shuffleOrder.Count - 1; i > 0; i--)
        {
            var j = _random.Next(i + 1);
            (_shuffleOrder[i], _shuffleOrder[j]) = (_shuffleOrder[j], _shuffleOrder[i]);
        }
        if (keepCurrentFirst && Current is not null)
        {
            _shuffleOrder.Remove(Current);
            _shuffleOrder.Insert(0, Current);
        }
    }
}
