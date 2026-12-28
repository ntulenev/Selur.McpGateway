using Microsoft.Extensions.Options;

using Moq;

using Selur.McpGateway.Models.Audit;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class NotificationConfigurationTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("invalid", false)]
    [InlineData("http://receiver.example.test/events", false)]
    [InlineData("https://receiver.example.test/events?token=sample", false)]
    [InlineData("http://127.0.0.1/events", true)]
    [InlineData("https://receiver.example.test/events", true)]
    public void OnlyOptionalOrValidDeliveryAddressesAreAccepted(string? endpoint, bool valid)
    {
        var options = new NotificationOptions { Endpoint = endpoint };
        Assert.Equal(valid, options.IsValid());
    }

    [Fact]
    public void DisabledDeliveryRequiresNoDatabaseAccess()
    {
        var database = new Mock<IDatabase>(MockBehavior.Strict);
        var queue = new NotificationQueue(database.Object, new TestClock(),
            Options.Create(new NotificationOptions()));
        Assert.Null(queue.Take());
        Assert.Equal(new DeliveryStatus(false, 0, 0, 0), queue.Status());
        database.VerifyNoOtherCalls();
    }

    [Fact]
    public void DestinationIdentityFollowsTheCanonicalReceiverIncludingItsPath()
    {
        var options = new NotificationOptions { Endpoint = "https://RECEIVER.example.test:443/a" };
        var first = options.Destination;
        Assert.NotNull(first);
        options.Endpoint = "https://receiver.example.test/a";
        Assert.Equal(first, options.Destination);
        options.Endpoint = "https://receiver.example.test/b";
        Assert.NotEqual(first, options.Destination);
        options.Endpoint = null;
        Assert.Null(options.Destination);
    }
}
