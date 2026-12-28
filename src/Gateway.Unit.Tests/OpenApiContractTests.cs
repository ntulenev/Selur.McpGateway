using System.Text.Json.Nodes;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Transport.Contracts;

namespace Selur.McpGateway.Gateway.Unit.Tests;

public sealed class OpenApiContractTests
{
    [Fact]
    public void BindingRequiresSupportedFieldsBareOriginAndExplicitWriteConsent()
    {
        var request = new ImportRequest(Example("transition"), "tracker",
            "https://tracker.example.test", "transition", "project", ["status"], null, 1);
        Assert.Throws<ConflictException>(() => request.Bind());
        request = request with { ConfirmWrite = true };
        var service = request.Bind();
        Assert.Equal(24, service.Binding!.RetentionHours);
        Assert.True(service.Binding.Definition(service.Id).MandatoryReview);
        Assert.Throws<ArgumentException>(() => (request with { Endpoint = request.Endpoint + "/api" }).Bind());
        Assert.Throws<ArgumentException>(() => (request with { Operation = "lookup" }).Bind());
        Assert.Throws<ArgumentException>(() => (request with { Parameter = "wrong" }).Bind());
        Assert.Throws<ArgumentException>(() => (request with { Fields = null! }).Bind());
        var read = request with
        {
            Document = Example("tracker"),
            Operation = "summary",
            Fields = ["openCount"]
        };
        Assert.Throws<ConflictException>(() => read.Bind());
        Assert.False((read with { ConfirmWrite = false }).Bind().Binding!.Writes);
    }

    [Theory]
    [InlineData("no-window")]
    [InlineData("negative-window")]
    [InlineData("fractional-window")]
    [InlineData("no-reference")]
    [InlineData("wrong-reference")]
    [InlineData("missing-lookup")]
    [InlineData("lookup-without-get")]
    [InlineData("wrong-header")]
    [InlineData("optional-header")]
    [InlineData("wrong-header-type")]
    [InlineData("wrong-location")]
    [InlineData("optional-body")]
    [InlineData("wrong-shape")]
    [InlineData("extra-control")]
    [InlineData("wrong-required")]
    [InlineData("extra-input")]
    [InlineData("wrong-type")]
    [InlineData("extra-constraint")]
    [InlineData("empty-choice")]
    public void UnsupportedTransitionsStayOutOfTheCatalog(string condition)
    {
        var document = JsonNode.Parse(Example("transition"))!;
        var paths = document["paths"]!.AsObject();
        var post = paths["/projects/{project}/transition"]!["post"]!.AsObject();
        var header = post["parameters"]![1]!;
        var body = post["requestBody"]!;
        var schema = body["content"]!["application/json"]!["schema"]!;
        var fields = schema["properties"]!;
        var status = fields["status"]!;
        const string window = "x-selur-idempotency-hours";
        const string lookup = "x-selur-outcome-path";
        switch (condition)
        {
            case "no-window":
                post.Remove(window);
                break;
            case "negative-window":
                post[window] = -1;
                break;
            case "fractional-window":
                post[window] = 0.1;
                break;
            case "no-reference":
                post.Remove(lookup);
                break;
            case "wrong-reference":
                post[lookup] = "/other";
                break;
            case "missing-lookup":
                paths.Remove(RestBinding.OutcomePath);
                break;
            case "lookup-without-get":
                paths[RestBinding.OutcomePath] = new JsonObject();
                break;
            case "wrong-header":
                header["name"] = "Other";
                break;
            case "optional-header":
                header["required"] = false;
                break;
            case "wrong-header-type":
                header["schema"]!["type"] = "number";
                break;
            case "wrong-location":
                header["in"] = "query";
                break;
            case "optional-body":
                body["required"] = false;
                break;
            case "wrong-shape":
                schema["type"] = "array";
                break;
            case "extra-control":
                schema["unknown"] = true;
                break;
            case "wrong-required":
                schema["required"]![0] = "other";
                break;
            case "extra-input":
                fields["other"] = new JsonObject();
                break;
            case "wrong-type":
                status["type"] = "boolean";
                break;
            case "extra-constraint":
                status["pattern"] = "x";
                break;
            case "empty-choice":
                status["enum"]![0] = " ";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(condition));
        }
        var choice = OpenApiReader.Inspect(document.ToJsonString()).Single(c => c.Name == "transition");
        Assert.NotNull(choice.Reason);
        Assert.Empty(choice.Fields);
    }

    [Theory]
    [InlineData("put")]
    [InlineData("patch")]
    [InlineData("head")]
    [InlineData("options")]
    [InlineData("trace")]
    public void UnsupportedVerbsAreReportedButMetadataIsSkipped(string verb)
    {
        var document = Example("tracker").Replace("\"get\"", $"\"{verb}\"");
        Assert.NotNull(Assert.Single(OpenApiReader.Inspect(document)).Reason);
        Assert.Empty(OpenApiReader.Inspect(document.Replace($"\"{verb}\"", "\"summary\"")));
    }

    [Fact]
    public void InspectionBoundsVersionsReferencesAndOperationCount()
    {
        foreach (var name in new[] { "$ref", "$recursiveRef", "$dynamicRef" })
            Assert.Throws<ConflictException>(() => OpenApiReader.Inspect($"{{\"{name}\":1}}"));
        Assert.Throws<ArgumentException>(() => OpenApiReader.Inspect("{}"));
        Assert.Throws<ConflictException>(() => OpenApiReader.Inspect("""{"openapi":"2.0"}"""));
        Assert.Throws<ConflictException>(() => OpenApiReader.Inspect("""{"openapi":null}"""));
        var paths = new JsonObject();
        for (var index = 0; index <= 100; index++)
            paths["/item" + index] = new JsonObject { ["get"] = new JsonObject() };
        var document = new JsonObject { ["openapi"] = "3.1.0", ["paths"] = paths };
        Assert.Throws<ConflictException>(() => OpenApiReader.Inspect(document.ToJsonString()));
    }

    [Theory]
    [InlineData("optional", "required string")]
    [InlineData("numeric", "required string")]
    [InlineData("pattern", "required string")]
    [InlineData("array", "scalar JSON properties")]
    [InlineData("nested", "scalar JSON properties")]
    public void ReadOperationsRequireProjectScopingAndProjectableResponses(string condition, string reason)
    {
        var document = JsonNode.Parse(Example("tracker"))!;
        var get = document["paths"]!["/projects/{project}/summary"]!["get"]!;
        var project = get["parameters"]![0]!;
        var schema = get["responses"]!["200"]!["content"]!["application/json"]!["schema"]!;
        switch (condition)
        {
            case "optional":
                project["required"] = false;
                break;
            case "numeric":
                project["schema"]!["type"] = "integer";
                break;
            case "pattern":
                project["schema"]!["pattern"] = "^CORE";
                break;
            case "array":
                schema["type"] = "array";
                break;
            case "nested":
                schema["properties"] = JsonNode.Parse("""{"issue":{"type":"object"}}""");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(condition));
        }
        var read = Assert.Single(OpenApiReader.Inspect(document.ToJsonString()));
        Assert.Contains(reason, read.Reason);
        Assert.Empty(read.Fields);
    }

    private static string Example(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name + ".json"));
}
