using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SCMJF.Telefonia.Core.Abstractions;
using SCMJF.Telefonia.Core.Enums;
using SCMJF.Telefonia.Infrastructure.DependencyInjection;
using SCMJF.Telefonia.Infrastructure.Events;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class TelephonyDataChangeHubTests
{
    [Fact]
    public void PublishRaisesCombinedAreasForEveryHealthySubscriber()
    {
        var hub = CreateHub();
        var received = new List<TelephonyDataArea>();
        object? sender = null;
        hub.DataChanged += (value, args) =>
        {
            sender = value;
            received.Add(args.Areas);
        };
        hub.DataChanged += (_, args) => received.Add(args.Areas);

        var areas = TelephonyDataArea.Calls | TelephonyDataArea.Devices;
        hub.Publish(areas);

        Assert.Same(hub, sender);
        Assert.Equal([areas, areas], received);
    }

    [Fact]
    public void PublishIgnoresNoneAndRejectsUnknownFlags()
    {
        var hub = CreateHub();
        var notifications = 0;
        hub.DataChanged += (_, _) => notifications++;

        hub.Publish(TelephonyDataArea.None);

        Assert.Equal(0, notifications);
        Assert.Throws<ArgumentOutOfRangeException>(() => hub.Publish((TelephonyDataArea)(1 << 20)));
        Assert.Equal(0, notifications);
    }

    [Fact]
    public void PublishIsolatesFailingSubscribers()
    {
        var hub = CreateHub();
        var healthySubscriberCalled = false;
        hub.DataChanged += (_, _) => throw new InvalidOperationException("subscriber failure");
        hub.DataChanged += (_, _) => healthySubscriberCalled = true;

        var exception = Record.Exception(() => hub.Publish(TelephonyDataArea.Contacts));

        Assert.Null(exception);
        Assert.True(healthySubscriberCalled);
    }

    [Fact]
    public void DependencyInjectionMapsBothContractsToTheSameSingleton()
    {
        using var temporary = new TemporaryApplicationDirectory();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTelefoniaInfrastructure(temporary.Paths);
        using var provider = services.BuildServiceProvider();

        var hub = provider.GetRequiredService<TelephonyDataChangeHub>();
        var publisher = provider.GetRequiredService<ITelephonyDataChangePublisher>();
        var source = provider.GetRequiredService<ITelephonyDataChangeSource>();

        Assert.Same(hub, publisher);
        Assert.Same(hub, source);
    }

    private static TelephonyDataChangeHub CreateHub() =>
        new(NullLogger<TelephonyDataChangeHub>.Instance);
}
