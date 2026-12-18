using System.Threading.Channels;
using Microsoft.Extensions.Options;
using Xibalbalabs.Peek.Events;

namespace Xibalbalabs.Peek.Pipeline;

/// <summary>
/// <see cref="IPeekSink"/> backed by a bounded <see cref="Channel{T}"/>. Writers never wait:
/// when the queue is full the event is dropped and <see cref="DroppedCount"/> grows.
/// </summary>
public sealed class PeekEventChannel : IPeekSink
{
    private readonly Channel<PeekEvent> _channel;
    private long _dropped;

    /// <summary>Creates a channel with an explicit capacity.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is less than 1.</exception>
    public PeekEventChannel(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _channel = Channel.CreateBounded<PeekEvent>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
        });
    }

    /// <summary>Creates a channel using <see cref="PeekOptions.EventQueueCapacity"/>.</summary>
    public PeekEventChannel(IOptions<PeekOptions> options)
        : this(Validate(options).Value.EventQueueCapacity)
    {
    }

    /// <inheritdoc />
    public long DroppedCount => Interlocked.Read(ref _dropped);

    /// <summary>The reading side, consumed by <see cref="PeekEventProcessor"/>.</summary>
    public ChannelReader<PeekEvent> Reader => _channel.Reader;

    /// <inheritdoc />
    public bool TryWrite(PeekEvent peekEvent)
    {
        ArgumentNullException.ThrowIfNull(peekEvent);
        if (_channel.Writer.TryWrite(peekEvent))
        {
            return true;
        }

        Interlocked.Increment(ref _dropped);
        return false;
    }

    private static IOptions<PeekOptions> Validate(IOptions<PeekOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options;
    }
}
