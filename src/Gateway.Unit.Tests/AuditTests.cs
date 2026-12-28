using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class AuditTests
{
    [Theory]
    [InlineData("Applied", true)]
    [InlineData("Not applied", true)]
    [InlineData("Still unknown", false)]
    public void OnlyDefinitiveFindingsResolveAnInvestigation(string value, bool resolves)
    {
        var result = new FindingOutcome(value);
        Assert.Equal(resolves, result.Resolves);
        Assert.Equal(value, result.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("applied")]
    [InlineData("Still unknown ")]
    [InlineData("Applied\n")]
    public void RejectsUnknownFindings(string? value)
    {
        Assert.Throws<ArgumentException>(() => new FindingOutcome(value!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("case-42")]
    [InlineData("OPS-14\n")]
    [InlineData("ABCDEFGHIJKLM-1")]
    [InlineData("OPS-1234567890123")]
    [InlineData("OPS-14 details")]
    public void EvidenceContainsOnlyABoundedCaseIdentifier(string? value)
    {
        Assert.Throws<ArgumentException>(() => new EvidenceReference(value!));
        Assert.Equal("ABCDEFGHIJKL-123456789012", new EvidenceReference("ABCDEFGHIJKL-123456789012").Value);
    }
}
