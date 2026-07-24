using System.Net;
using System.Text.Json;

namespace SCMJF.Telefonia.Listener.Tests;

public sealed class ListenerEndpointTests
{
    [Fact]
    public async Task LegacyEndpointCapturesAndQueuesTheCompleteEvent()
    {
        await using var host = await ListenerTestHost.StartAsync(cancellationToken: TestCancellation);

        var response = await host.Client.GetAsync(
            "/?evento=INCOMING&mac=805E0C22913E&ip_tel=172.18.93.168" +
            "&modelo=SIP-T23G&firmware=44.84.200.8&ramal_local=STJF-2199" +
            "&local=sip%3ASTJF-2199%40172.18.80.1&remote=sip%3A2197%40172.18.80.1" +
            "&nome_remoto=Jos%C3%A9&call_id=45452&caller_id=Jos%C3%A9&futuro=preservado",
            TestCancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await host.Processor.WaitForCountAsync(1, TestCancellation);

        var incomingEvent = Assert.Single(host.Store.Events);
        Assert.Equal("INCOMING", incomingEvent.EventName);
        Assert.True(incomingEvent.IsKnownEvent);
        Assert.Equal("172.18.93.168", incomingEvent.RemoteIp);
        Assert.Equal("172.18.93.168", incomingEvent.PhoneIp);
        Assert.Equal("STJF-2199", incomingEvent.LocalExtension);
        Assert.Equal("45452", incomingEvent.CallId);
        Assert.Equal("José", incomingEvent.RemoteDisplayName);
        Assert.Equal(TimeSpan.Zero, incomingEvent.ReceivedAtUtc.Offset);
        Assert.Equal("preservado", incomingEvent.AdditionalParameters["futuro"].Single());
        Assert.Same(incomingEvent, Assert.Single(host.Processor.Events));
    }

    [Fact]
    public async Task DefinitiveEndpointUsesTheSameProcessingPipeline()
    {
        await using var host = await ListenerTestHost.StartAsync(cancellationToken: TestCancellation);

        var response = await host.Client.GetAsync(
            "/api/telefonia/evento?evento=ESTABLISHED&mac=805E0C22913E&call_id=45452",
            TestCancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await host.Processor.WaitForCountAsync(1, TestCancellation);

        var persisted = Assert.Single(host.Store.Events);
        var processed = Assert.Single(host.Processor.Events);
        Assert.Same(persisted, processed);
        Assert.Equal("ESTABLISHED", persisted.EventName);
        Assert.Equal("45452", persisted.CallId);
    }

    [Fact]
    public async Task HealthReturnsListenerPortVersionAndUtcTimestamp()
    {
        await using var host = await ListenerTestHost.StartAsync(
            options => options.Port = 18088,
            cancellationToken: TestCancellation);

        var response = await host.Client.GetAsync("/health", TestCancellation);
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestCancellation));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ok", json.RootElement.GetProperty("status").GetString());
        Assert.True(json.RootElement.GetProperty("listener").GetBoolean());
        Assert.Equal(18088, json.RootElement.GetProperty("port").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("version").GetString()));
        Assert.Equal(
            TimeSpan.Zero,
            json.RootElement.GetProperty("timestampUtc").GetDateTimeOffset().Offset);
        Assert.Empty(host.Store.Events);
    }

    [Fact]
    public async Task SourceIpOutsideTheAllowListIsForbiddenWithoutPersistence()
    {
        await using var host = await ListenerTestHost.StartAsync(
            options => options.AllowedSourceIps = ["172.18.93.168"],
            remoteIp: "172.18.93.169",
            cancellationToken: TestCancellation);

        var response = await host.Client.GetAsync("/?evento=INCOMING", TestCancellation);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(host.Store.Events);
        Assert.Empty(host.Processor.Events);
    }

    [Fact]
    public async Task IPv4MappedSourceAddressMatchesTheConfiguredPhoneIp()
    {
        await using var host = await ListenerTestHost.StartAsync(
            remoteIp: "::ffff:172.18.93.168",
            cancellationToken: TestCancellation);

        var response = await host.Client.GetAsync("/?evento=INCOMING", TestCancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("172.18.93.168", Assert.Single(host.Store.Events).RemoteIp);
    }

    [Fact]
    public async Task RequiredTokenIsComparedAndNeverPersistedOrLogged()
    {
        const string testToken = "token-de-teste-nao-secreto";
        await using var host = await ListenerTestHost.StartAsync(options =>
        {
            options.RequireToken = true;
            options.Token = testToken;
        }, cancellationToken: TestCancellation);

        var missing = await host.Client.GetAsync("/?evento=INCOMING", TestCancellation);
        var invalid = await host.Client.GetAsync("/?evento=INCOMING&token=incorreto", TestCancellation);
        var accepted = await host.Client.GetAsync($"/?evento=INCOMING&token={testToken}", TestCancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        var incomingEvent = Assert.Single(host.Store.Events);
        Assert.DoesNotContain(testToken, incomingEvent.QueryString, StringComparison.Ordinal);
        Assert.Equal("[REDACTED]", incomingEvent.Parameters["token"].Single());
        Assert.DoesNotContain(
            host.Logs.Messages,
            message => message.Contains(testToken, StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnknownEventIsAcceptedAndPreservesItsRawName()
    {
        await using var host = await ListenerTestHost.StartAsync(cancellationToken: TestCancellation);

        var response = await host.Client.GetAsync(
            "/api/telefonia/evento?evento=FUTURE_EVENT&call_id=abc-123",
            TestCancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var incomingEvent = Assert.Single(host.Store.Events);
        Assert.Equal("FUTURE_EVENT", incomingEvent.RawEventName);
        Assert.Equal("UNKNOWN", incomingEvent.EventName);
        Assert.False(incomingEvent.IsKnownEvent);
    }

    [Fact]
    public async Task MissingEventNameIsRejectedWithoutCreatingARawEvent()
    {
        await using var host = await ListenerTestHost.StartAsync(cancellationToken: TestCancellation);

        var response = await host.Client.GetAsync("/?mac=805E0C22913E", TestCancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.Store.Events);
    }

    private static CancellationToken TestCancellation => TestContext.Current.CancellationToken;
}
