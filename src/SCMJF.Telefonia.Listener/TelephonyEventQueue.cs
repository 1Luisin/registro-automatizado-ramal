using System.Threading.Channels;

namespace SCMJF.Telefonia.Listener;

internal sealed class TelephonyEventQueue : IIncomingEventChannel
{
    private readonly Channel<IncomingTelephonyEvent> _channel =
        Channel.CreateBounded<IncomingTelephonyEvent>(new BoundedChannelOptions(2048)
        {
            AllowSynchronousContinuations = false,
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait
        });

    public ValueTask EnqueueAsync(
        IncomingTelephonyEvent incomingEvent,
        CancellationToken cancellationToken) =>
        _channel.Writer.WriteAsync(incomingEvent, cancellationToken);

    public IAsyncEnumerable<IncomingTelephonyEvent> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}
