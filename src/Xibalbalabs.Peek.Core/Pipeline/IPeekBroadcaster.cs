namespace Xibalbalabs.Peek.Pipeline;

/// <summary>Fans out change notifications to any number of live subscribers.</summary>
public interface IPeekBroadcaster
{
    /// <summary>Number of active subscriptions.</summary>
    int SubscriberCount { get; }

    /// <summary>Starts receiving updates published from now on.</summary>
    PeekSubscription Subscribe();

    /// <summary>Delivers an update to every subscriber. Never blocks; slow subscribers lose their oldest updates.</summary>
    void Publish(PeekUpdate update);
}
