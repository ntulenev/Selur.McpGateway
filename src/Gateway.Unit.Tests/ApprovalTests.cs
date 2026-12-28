using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class ApprovalTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("verified")]
    [InlineData("Verified ")]
    [InlineData("Free text")]
    public void ApprovalReasonsRejectUnlistedLabels(string? value)
    {
        Assert.Throws<ArgumentException>(() => new ApprovalReason(value!));
    }
}
