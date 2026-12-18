using Microsoft.Extensions.Options;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.Core.Tests;

public class SessionStoreTests
{
    [Fact]
    public void Constructor_rejects_non_positive_capacity()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SessionStore(0));
    }

    [Fact]
    public void Capacity_comes_from_options()
    {
        var store = new SessionStore(Options.Create(new PeekOptions { MaxSessions = 7 }));

        Assert.Equal(7, store.Capacity);
    }

    [Fact]
    public void Add_and_TryGet_round_trip()
    {
        var store = new SessionStore(10);
        var session = new PeekSession("a");

        store.Add(session);

        Assert.True(store.TryGet(session.Id, out var found));
        Assert.Same(session, found);
        Assert.False(store.TryGet(Guid.NewGuid(), out _));
    }

    [Fact]
    public void Add_same_session_twice_keeps_one_entry()
    {
        var store = new SessionStore(10);
        var session = new PeekSession();

        store.Add(session);
        store.Add(session);

        Assert.Equal(1, store.Count);
    }

    [Fact]
    public void GetAll_returns_newest_first()
    {
        var store = new SessionStore(10);
        var first = new PeekSession("1");
        var second = new PeekSession("2");
        var third = new PeekSession("3");

        store.Add(first);
        store.Add(second);
        store.Add(third);

        Assert.Equal(new[] { third, second, first }, store.GetAll());
    }

    [Fact]
    public void Oldest_sessions_are_evicted_when_full()
    {
        var store = new SessionStore(2);
        var first = new PeekSession();
        var second = new PeekSession();
        var third = new PeekSession();

        store.Add(first);
        store.Add(second);
        store.Add(third);

        Assert.Equal(2, store.Count);
        Assert.False(store.TryGet(first.Id, out _));
        Assert.True(store.TryGet(second.Id, out _));
        Assert.True(store.TryGet(third.Id, out _));
    }

    [Fact]
    public void Clear_removes_everything()
    {
        var store = new SessionStore(5);
        var session = new PeekSession();
        store.Add(session);

        store.Clear();

        Assert.Equal(0, store.Count);
        Assert.Empty(store.GetAll());
        Assert.False(store.TryGet(session.Id, out _));
    }

    [Fact]
    public async Task Concurrent_adds_never_exceed_capacity()
    {
        var store = new SessionStore(50);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(writer => Task.Run(() =>
        {
            for (var i = 0; i < 500; i++)
            {
                store.Add(new PeekSession());
                _ = store.GetAll();
            }
        })));

        Assert.Equal(50, store.Count);
        Assert.Equal(50, store.GetAll().Count);
    }
}
