using System.Threading.Channels;

namespace Xibalbalabs.Peek.Pipeline;

/// <summary>A live subscription to <see cref="PeekUpdate"/> notifications. Dispose it to unsubscribe.</summary>
public sealed class PeekSubscription : IDisposable
{
    private readonly Channel<PeekUpdate> _channel;
    private readonly Action<PeekSubscription> _onDispose;
    private int _disposed;

    internal PeekSubscription(Channel<PeekUpdate> channel, Action<PeekSubscription> onDispose)
    {
        _channel = channel;
        _onDispose = onDispose;
    }

    /// <summary>Reads updates. Completes when the subscription is disposed.</summary>
    public ChannelReader<PeekUpdate> Reader => _channel.Reader;

    internal ChannelWriter<PeekUpdate> Writer => _channel.Writer;

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _onDispose(this);
            _channel.Writer.TryComplete();
        }
    }
}
