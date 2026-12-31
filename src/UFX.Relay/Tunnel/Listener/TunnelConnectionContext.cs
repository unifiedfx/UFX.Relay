using System.IO.Pipelines;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Nerdbank.Streams;

namespace UFX.Relay.Tunnel.Listener;

public class TunnelConnectionContext : ConnectionContext,
    IConnectionInherentKeepAliveFeature,
    // IConnectionEndPointFeature,
    IConnectionIdFeature,
    IConnectionItemsFeature,
    IConnectionLifetimeFeature,
    IConnectionTransportFeature
{
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromMinutes(2);
    private readonly CancellationTokenSource cts = new();
    private readonly MultiplexingStream.Channel channel;

    public TunnelConnectionContext(string connectionId, MultiplexingStream.Channel channel, TunnelEndpoint endpoint)
    {
        this.channel = channel;
        ConnectionId = connectionId;
        Transport = channel;
        _ = this.channel.Completion.ContinueWith(_ => cts.Cancel(), TaskScheduler.Default);
        Features.Set<IConnectionInherentKeepAliveFeature>(this);
        // Features.Set<IConnectionEndPointFeature>(this);
        Features.Set<IConnectionIdFeature>(this);
        Features.Set<IConnectionItemsFeature>(this);
        Features.Set<IConnectionLifetimeFeature>(this);
        Features.Set<IConnectionTransportFeature>(this);
    }

    public override string ConnectionId { get; set; }
    public override IFeatureCollection Features { get; } = new FeatureCollection();
    public override IDictionary<object, object?> Items { get; set; } = new ConnectionItems();
    public override IDuplexPipe Transport { get; set; }
    public bool HasInherentKeepAlive { get; }
    public override CancellationToken ConnectionClosed {
        get => cts.Token;
        set { }
    }
    public override void Abort(ConnectionAbortedException abortReason) => Abort();
    public override void Abort() {
        channel.Dispose();
        cts.Cancel();
    }

    public override async ValueTask DisposeAsync()
    {
        await Transport.Output.CompleteAsync();
        await Transport.Input.CompleteAsync();
        _ = CloseChannelAsync();
    }

    // Disposing a channel discards data that has not been sent yet, so give the remote end time to read the
    // rest of the response and close its side before terminating the channel.
    private async Task CloseChannelAsync()
    {
#pragma warning disable VSTHRD003 // Waiting on (Completion) task outside context
        await channel.Completion.WaitAsync(CloseTimeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
#pragma warning restore VSTHRD003 // Waiting on (Completion) task outside context
        channel.Dispose();
    }
}
