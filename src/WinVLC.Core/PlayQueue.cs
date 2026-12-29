namespace WinVLC.Core;

public enum RepeatMode { Off, All, One }

/// <summary>What plays next. Holds display order and, when shuffled, a separate play order.</summary>
public sealed class PlayQueue(Random? random = null)
{
    private readonly Random _random = random ?? Random.Shared;
    private readonly List<string> _items = [];
    private List<int> _order = [];
    private int _position = -1;
    private bool _shuffle;

    public IReadOnlyList<string> Items => _items;
    public int CurrentIndex => _position >= 0 && _position < _order.Count ? _order[_position] : -1;
    public string? Current => CurrentIndex is >= 0 and var i ? _items[i] : null;
    public RepeatMode Repeat { get; set; }
    public event Action? Changed;

    public bool Shuffle
    {
        get => _shuffle;
        set { if (_shuffle != value) { _shuffle = value; Reorder(CurrentIndex); } }
    }

    public void Load(IEnumerable<string> items, int start)
    {
        _items.Clear();
        _items.AddRange(items);
        Reorder(_items.Count == 0 ? -1 : Math.Clamp(start, 0, _items.Count - 1));
    }

    public void Add(IEnumerable<string> items)
    {
        foreach (var item in items) { _items.Add(item); _order.Add(_items.Count - 1); }
        if (_position < 0 && _order.Count > 0) _position = 0;
        Changed?.Invoke();
    }

    public void JumpTo(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        _position = _order.IndexOf(index);
        Changed?.Invoke();
    }

    /// <param name="auto">True when a track ended by itself; only then does repeat-one replay it.</param>
    public string? Next(bool auto)
    {
        if (Current is null) return null;
        if (auto && Repeat == RepeatMode.One) return Current;
        return Move(1);
    }

    public string? Previous() => Current is null ? null : Move(-1);

    public void RemoveAt(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        var place = _order.IndexOf(index);
        _items.RemoveAt(index);
        _order.RemoveAt(place);
        for (var i = 0; i < _order.Count; i++) if (_order[i] > index) _order[i]--;
        if (place < _position) _position--;
        _position = Math.Min(_position, _order.Count - 1);
        Changed?.Invoke();
    }

    private string? Move(int step)
    {
        var target = _position + step;
        if (target < 0 || target >= _order.Count)
        {
            if (Repeat != RepeatMode.All) return null;
            target = (target + _order.Count) % _order.Count;
        }
        _position = target;
        Changed?.Invoke();
        return Current;
    }

    private void Reorder(int current)
    {
        _order = [.. Enumerable.Range(0, _items.Count)];
        _position = current;
        if (_shuffle && current >= 0)
        {
            _order.Remove(current);
            var rest = _order.ToArray();
            _random.Shuffle(rest);
            _order = [current, .. rest];
            _position = 0;
        }
        Changed?.Invoke();
    }
}
