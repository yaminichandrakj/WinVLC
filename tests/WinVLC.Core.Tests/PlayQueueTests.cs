using WinVLC.Core;
public class PlayQueueTests
{
    static PlayQueue Q(params string[] items) { var q = new PlayQueue(new Random(1)); q.Load(items, 0); return q; }

    [Fact] public void Next_walks_in_order_then_ends()
    {
        var q = Q("a", "b");
        Assert.Equal("a", q.Current); Assert.Equal("b", q.Next(auto: true)); Assert.Null(q.Next(auto: true));
        Assert.Equal("b", q.Current);
    }
    [Fact] public void Repeat_all_wraps_both_ways()
    {
        var q = Q("a", "b"); q.Repeat = RepeatMode.All;
        Assert.Equal("b", q.Previous()); Assert.Equal("a", q.Next(auto: true));
    }
    [Fact] public void Repeat_one_replays_automatically_but_button_moves_on()
    {
        var q = Q("a", "b"); q.Repeat = RepeatMode.One;
        Assert.Equal("a", q.Next(auto: true)); Assert.Equal("b", q.Next(auto: false));
    }
    [Fact] public void Shuffle_plays_every_item_once_and_keeps_current()
    {
        var q = Q("a", "b", "c", "d"); q.Next(false); q.Shuffle = true;
        Assert.Equal("b", q.Current);
        var seen = new List<string> { q.Current! };
        while (q.Next(true) is { } n) seen.Add(n);
        Assert.Equal(["a", "b", "c", "d"], seen.Order());
        q.Shuffle = false; Assert.Equal(["a", "b", "c", "d"], q.Items);
    }
    [Fact] public void Removing_items_keeps_current_correct()
    {
        var q = Q("a", "b", "c"); q.Next(false);
        q.RemoveAt(0); Assert.Equal("b", q.Current);
        q.RemoveAt(0); Assert.Equal("c", q.Current);
        q.RemoveAt(0); Assert.Null(q.Current); Assert.Null(q.Next(false));
    }
}
