using AiLib;
using Moq;
using Newtonsoft.Json.Linq;
using Xunit;

namespace AiLib.Tests;

public class Feature03_StructuredOutputTests
{
    [Fact]
    public void JsonResponseSchema_FromProperties_CreatesCorrectSchema()
    {
        var schema = JsonResponseSchema.FromProperties("test", new()
        {
            ["name"] = "string",
            ["age"] = "integer",
            ["active"] = "boolean"
        });

        Assert.Equal("test", schema.Name);
        Assert.Equal("object", schema.Schema["type"]?.ToString());
        var props = schema.Schema["properties"] as JObject;
        Assert.NotNull(props);
        Assert.Equal("string", props!["name"]?["type"]?.ToString());
        Assert.Equal("integer", props["age"]?["type"]?.ToString());
        Assert.Equal("boolean", props["active"]?["type"]?.ToString());
    }

    [Fact]
    public void JsonResponseSchema_FromProperties_AllFieldsRequired_ByDefault()
    {
        var schema = JsonResponseSchema.FromProperties("test", new()
        {
            ["x"] = "string",
            ["y"] = "number"
        });

        var required = schema.Schema["required"]?.ToObject<List<string>>();
        Assert.NotNull(required);
        Assert.Contains("x", required!);
        Assert.Contains("y", required);
    }

    [Fact]
    public void JsonResponseSchema_FromProperties_CustomRequired()
    {
        var schema = JsonResponseSchema.FromProperties("test",
            new() { ["a"] = "string", ["b"] = "string", ["c"] = "string" },
            required: ["a"]);

        var required = schema.Schema["required"]?.ToObject<List<string>>();
        Assert.Single(required!);
        Assert.Equal("a", required[0]);
    }

    [Fact]
    public void JsonResponseSchema_FromArray_CreatesArraySchema()
    {
        var schema = JsonResponseSchema.FromArray("items", "results", new()
        {
            ["id"] = "integer",
            ["label"] = "string"
        });

        Assert.Equal("items", schema.Name);
        var results = schema.Schema["properties"]?["results"];
        Assert.NotNull(results);
        Assert.Equal("array", results!["type"]?.ToString());
        var itemProps = results["items"]?["properties"] as JObject;
        Assert.NotNull(itemProps);
        Assert.Equal("integer", itemProps!["id"]?["type"]?.ToString());
    }

    [Fact]
    public void JsonResponseSchema_DisallowsAdditionalProperties()
    {
        var schema = JsonResponseSchema.FromProperties("strict", new() { ["x"] = "string" });

        Assert.Equal(false, schema.Schema["additionalProperties"]?.ToObject<bool>());
    }

    [Fact]
    public void AiStructuredResponse_ParsedSuccessfully_WhenDataPresent()
    {
        var response = new AiStructuredResponse<TestModel>
        {
            Ok = true,
            Data = new TestModel { Name = "test", Value = 42 },
            ParsedSuccessfully = true
        };

        Assert.True(response.ParsedSuccessfully);
        Assert.Equal("test", response.Data!.Name);
        Assert.Equal(42, response.Data.Value);
    }

    [Fact]
    public void AiStructuredResponse_NotParsed_WhenDataNull()
    {
        var response = new AiStructuredResponse<TestModel>
        {
            Ok = true,
            Data = null,
            ParsedSuccessfully = false,
            RawText = "invalid json"
        };

        Assert.False(response.ParsedSuccessfully);
        Assert.Null(response.Data);
        Assert.Equal("invalid json", response.RawText);
    }

    [Fact]
    public async Task AskStructuredAsync_CallsGenerateStructured()
    {
        var mock = new Mock<IAiClient>();
        var schema = JsonResponseSchema.FromProperties("r", new() { ["answer"] = "string" });

        mock.Setup(c => c.GenerateStructuredAsync<TestModel>(
                It.IsAny<string>(), "ask", It.IsAny<string>(), It.IsAny<List<string>>(),
                schema, null, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new AiStructuredResponse<TestModel>
            {
                Ok = true,
                Data = new TestModel { Name = "hello", Value = 1 },
                ParsedSuccessfully = true
            });

        var result = await mock.Object.AskStructuredAsync<TestModel>("test", schema);

        Assert.True(result.ParsedSuccessfully);
        Assert.Equal("hello", result.Data!.Name);
    }

    [Fact]
    public void ErrorDiagnosisResult_ToMarkdown_FormatsCorrectly()
    {
        var result = new ErrorDiagnosisResult
        {
            Meaning = "Connection refused",
            Cause = "Service is down",
            Fix = "Restart the service"
        };

        var md = result.ToMarkdown();

        Assert.Contains("**Meaning:**", md);
        Assert.Contains("Connection refused", md);
        Assert.Contains("**Cause:**", md);
        Assert.Contains("Service is down", md);
        Assert.Contains("**Fix:**", md);
        Assert.Contains("Restart the service", md);
    }

    [Fact]
    public void FailureAnalysisResult_ToMarkdown_IncludesAllSections()
    {
        var result = new FailureAnalysisResult
        {
            Patterns = [new() { ErrorType = "timeout", Count = 3 }],
            RootCauses = ["Network issue"],
            Actions = ["Increase timeout"]
        };

        var md = result.ToMarkdown();

        Assert.Contains("timeout", md);
        Assert.Contains("3x", md);
        Assert.Contains("Network issue", md);
        Assert.Contains("Increase timeout", md);
    }

    [Fact]
    public void MismatchExplanationsResult_ToMarkdown_NumbersCorrectly()
    {
        var result = new MismatchExplanationsResult
        {
            Explanations = [
                new() { Number = 1, Field = "Email", Reason = "Case mismatch" },
                new() { Number = 2, Field = "Phone", Reason = "Format differs" }
            ]
        };

        var md = result.ToMarkdown();

        Assert.Contains("1. Email: Case mismatch", md);
        Assert.Contains("2. Phone: Format differs", md);
    }

    record TestModel
    {
        public string Name { get; init; } = "";
        public int Value { get; init; }
    }
}
