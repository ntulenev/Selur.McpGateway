using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class SchemaTests
{
    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"type":3}""")]
    [InlineData("""{"type":"array"}""")]
    [InlineData("""{"properties":{"a":{}}}""")]
    [InlineData("""{"properties":{"project":{"type":"number"}}}""")]
    [InlineData("""{"properties":{"a":{"type":"object"}}}""")]
    [InlineData("""{"properties":{"a":{"type":"string","minLength":-1}}}""")]
    [InlineData("""{"properties":{"a":{"type":"string","minimum":0}}}""")]
    [InlineData("""{"properties":{"a":{"type":"integer","maximum":1e500}}}""")]
    [InlineData("""{"properties":{"a":{"type":"boolean","enum":[]}}}""")]
    [InlineData("""{"properties":{"a":{"type":"string","pattern":"."}}}""")]
    [InlineData("""{"properties":{"a":{"type":"integer","type":"number"}}}""")]
    [InlineData("""{"additionalProperties":{}}""")]
    public void UnsupportedConstraintsCannotBeGranted(string schema)
    {
        var tool = _case.Tool with { Schema = schema };
        Assert.False(tool.Supported);
        Assert.Throws<ArgumentException>(() => new Grant(_case.Role, tool, _case.Grant.Rules));
    }

    [Theory]
    [InlineData("1", TypeCode.Decimal, true)]
    [InlineData("2.0", TypeCode.Decimal, true)]
    [InlineData("2.1", TypeCode.Decimal, false)]
    [InlineData("0", TypeCode.Decimal, false)]
    [InlineData("3", TypeCode.Decimal, false)]
    [InlineData("2", TypeCode.String, false)]
    [InlineData("1e500", TypeCode.Decimal, false)]
    public void NumericLimitsUseExactValues(string value, TypeCode kind, bool expected)
    {
        var tool = _case.Tool with
        {
            Schema = """{"properties":{"status":{"type":"integer","minimum":1,"maximum":2,"enum":[1,2]}}}"""
        };
        var grant = new Grant(_case.Role, tool, PolicyScenario.Rules());
        Assert.Equal(expected, grant.Allows(_case.Member, [new(new("status"), value, kind)]));
    }

    [Fact]
    public void ReviewedWritesRequireExplicitStatusesAndCannotDisableReview()
    {
        var binding = new RestBinding("move", "/items/{id}", "id", ["title"], _case.Tool.Schema, 24);
        var tool = binding.Definition(_case.Service.Id);
        Assert.True(tool.MandatoryReview);
        Assert.Throws<ArgumentException>(() => new Grant(_case.Role, tool, PolicyScenario.Rules()));
        Assert.Throws<ConflictException>(() =>
            (_case.Review with { Enabled = false }).Apply(_case.State with { Tools = [tool] }));
        Assert.Throws<ArgumentException>(() =>
            new RestBinding("move", "/items/{id}/{id}", "id", ["status"], "{}"));
        Assert.Throws<ArgumentException>(() =>
            new RestBinding("move", "/items/{id}", "id", ["id", "id"], "{}"));
    }

    [Fact]
    public void HandoverIsBoundedToOneDayAndMillisecondStoragePrecision()
    {
        var now = _case.State.AsOf;
        new HandoverWindow(now.AddDays(1)).Validate(now);
        Assert.Throws<ArgumentException>(() => new HandoverWindow(now.AddTicks(1)).Validate(now));
        Assert.Throws<ArgumentException>(() =>
            new HandoverWindow(now.AddDays(1).AddTicks(1)).Validate(now));
    }

    [Theory]
    [InlineData("false", TypeCode.Boolean, false)]
    [InlineData("true", TypeCode.Boolean, true)]
    [InlineData("true", TypeCode.String, false)]
    [InlineData("unknown", TypeCode.Boolean, false)]
    public void BooleanChoicesRequireTheDeclaredScalarKind(string text, TypeCode kind, bool expected)
    {
        var tool = _case.Tool with
        {
            Schema = """{"properties":{"status":{"type":"boolean","enum":[null,true]}}}"""
        };
        var grant = new Grant(_case.Role, tool, PolicyScenario.Rules());
        Assert.Equal(expected, grant.Allows(_case.Member, [new(new("status"), text, kind)]));
    }

    [Theory]
    [InlineData("x", false)]
    [InlineData("abc", false)]
    [InlineData("🦭a", true)]
    public void StringBoundsCountUnicodeScalars(string text, bool expected)
    {
        var tool = _case.Tool with
        {
            Schema = """{"properties":{"status":{"type":"string","minLength":2,"maxLength":2}}}"""
        };
        var grant = new Grant(_case.Role, tool, PolicyScenario.Rules());
        Assert.Equal(expected, grant.Allows(_case.Member, [new(new("status"), text, TypeCode.String)]));
    }

    private readonly PolicyScenario _case = new();
}
