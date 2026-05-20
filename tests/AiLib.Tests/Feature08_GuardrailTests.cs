using AiLib;
using Moq;
using Xunit;

namespace AiLib.Tests;

public class Feature08_GuardrailTests
{
    // --- Default Rules ---

    [Fact]
    public void Defaults_PassCleanResponse()
    {
        var g = OutputGuardrails.CreateDefaults();
        var result = g.Validate("prompt", "This is a valid response with enough content.");

        Assert.True(result.Passed);
        Assert.Empty(result.Violations);
    }

    [Fact]
    public void Defaults_FailEmptyResponse()
    {
        var g = OutputGuardrails.CreateDefaults();
        var result = g.Validate("prompt", "");

        Assert.False(result.Passed);
        Assert.Contains(result.Violations, v => v.Contains("empty") || v.Contains("short"));
    }

    [Fact]
    public void Defaults_FailApologyFiller()
    {
        var g = OutputGuardrails.CreateDefaults();

        var result = g.Validate("prompt", "I apologize, but as an AI I cannot help with that.");

        Assert.False(result.Passed);
        Assert.Contains(result.Violations, v => v.Contains("filler"));
    }

    [Fact]
    public void Defaults_FailExcessiveLength()
    {
        var g = OutputGuardrails.CreateDefaults();
        var result = g.Validate("prompt", new string('x', 3500));

        Assert.False(result.Passed);
        Assert.Contains(result.Violations, v => v.Contains("long"));
    }

    // --- Custom Rules ---

    [Fact]
    public void AddRule_CustomValidation()
    {
        var g = new OutputGuardrails();
        g.AddRule("no-code", (_, r) => !r.Contains("```"), "No code blocks allowed");

        Assert.True(g.Validate("", "plain text").Passed);
        Assert.False(g.Validate("", "here is ```code```").Passed);
    }

    [Fact]
    public void AddRule_MultipleRules_AllChecked()
    {
        var g = new OutputGuardrails();
        g.AddRule("rule1", (_, r) => r.Length > 5, "Too short");
        g.AddRule("rule2", (_, r) => !r.Contains("bad"), "Contains bad word");

        var result = g.Validate("", "bad");

        Assert.False(result.Passed);
        Assert.Equal(2, result.Violations.Count);
    }

    [Fact]
    public void AddRule_PromptAccessible()
    {
        var g = new OutputGuardrails();
        g.AddRule("echo-check", (prompt, response) => response.Contains(prompt), "Must reference prompt");

        Assert.True(g.Validate("hello", "You said hello, here's my answer.").Passed);
        Assert.False(g.Validate("hello", "Completely unrelated response.").Passed);
    }

    // --- Builder Integration ---

    [Fact]
    public void WithGuardrails_AddsRulesToService()
    {
        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .WithGuardrails(g => g.AddRule("must-ok", (_, r) => r.Contains("ok"), "Must say ok"))
            .Build();

        Assert.True(ai.Guardrails.Validate("", "This is ok").Passed);
        Assert.False(ai.Guardrails.Validate("", "This fails").Passed);
    }

    [Fact]
    public void WithGuardrails_StacksOnDefaults()
    {
        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .WithGuardrails(g => g.AddRule("custom", (_, r) => r.Contains("x"), "Must have x"))
            .Build();

        // Fails default (too short) AND custom (no x)
        var result = ai.Guardrails.Validate("", "");
        Assert.False(result.Passed);
        Assert.True(result.Violations.Count >= 1);
    }

    // --- GenerateWithGuardrails ---

    [Fact]
    public async Task GenerateWithGuardrails_PassesOnFirstTry()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "A valid response that passes all checks." });

        var g = OutputGuardrails.CreateDefaults();
        var (response, validation) = await g.GenerateWithGuardrailsAsync(
            mock.Object, "test", "type", "summary", [], maxRetries: 2);

        Assert.True(response.Ok);
        Assert.True(validation.Passed);
    }

    [Fact]
    public async Task GenerateWithGuardrails_ReturnsFailedValidation_AfterMaxRetries()
    {
        var mock = new Mock<IAiClient>();
        mock.Setup(c => c.GenerateAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<string>>(),
                null, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new AiResponse { Ok = true, Explanation = "" }); // always empty = fails

        var g = OutputGuardrails.CreateDefaults();
        var (response, validation) = await g.GenerateWithGuardrailsAsync(
            mock.Object, "test", "type", "summary", [], maxRetries: 1);

        Assert.False(validation.Passed);
    }

    // --- GuardrailResult ---

    [Fact]
    public void GuardrailResult_Passed_WhenNoViolations()
    {
        var result = new GuardrailResult { Passed = true, Violations = [] };
        Assert.True(result.Passed);
        Assert.Empty(result.Violations);
    }

    [Fact]
    public void GuardrailResult_Failed_WithViolationMessages()
    {
        var result = new GuardrailResult
        {
            Passed = false,
            Violations = ["[rule1] Too short", "[rule2] Contains PII"]
        };

        Assert.False(result.Passed);
        Assert.Equal(2, result.Violations.Count);
        Assert.Contains("[rule1]", result.Violations[0]);
    }
}
