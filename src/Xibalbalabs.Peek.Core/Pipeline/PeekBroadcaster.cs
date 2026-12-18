using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Xibalbalabs.Peek.Pipeline;

/// <summary>Default <see cref="IPeekBroadcaster"/> with one bounded buffer per subscriber.</summary>
public sealed class PeekBroadcaster : IPeekBroadcaster
{
    private const int SubscriberBuffer = 256;

    private readonly ConcurrentDictionary<PeekSubscription, byte> _subscribers = new();

    /// <inheritdoc />
    public int SubscriberCount => _subscribers.Count;

    /// <inheritdoc />
    public PeekSubscription Subscribe()
    {
        var channel = Channel.CreateBounded<PeekUpdate>(new BoundedChannelOptions(SubscriberBuffer)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
        });

        var subscription = new PeekSubscription(channel, s => _subscribers.TryRemove(s, out _));
        _subscribers.TryAdd(subscription, 0);
        return subscription;
    }

    /// <inheritdoc />
    public void Publish(PeekUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);
        foreach (var subscriber in _subscribers.Keys)
        {
            subscriber.Writer.TryWrite(update);
        }
    }
}
