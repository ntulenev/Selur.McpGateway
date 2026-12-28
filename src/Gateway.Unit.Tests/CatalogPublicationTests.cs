using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class CatalogPublicationTests
{
    [Fact]
    public void ComparisonPreservesArraysConstraintsAndAmbiguousObjects()
    {
        Assert.True(SchemaComparison.Equivalent("""{"a":[{"x":1,"y":2}]}""", """{"a":[{"y":2,"x":1}]}"""));
        Assert.False(SchemaComparison.Equivalent("""{"enum":[1,2]}""", """{"enum":[2,1]}"""));
        Assert.False(SchemaComparison.Equivalent("""{"minimum":1}""", """{"minimum":2}"""));
        Assert.False(SchemaComparison.Equivalent("""{"x":1,"x":2}""", """{"x":2,"x":1}"""));
    }
}
