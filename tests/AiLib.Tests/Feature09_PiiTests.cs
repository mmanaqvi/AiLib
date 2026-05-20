using AiLib;
using Xunit;

namespace AiLib.Tests;

public class Feature09_PiiTests
{
    // --- Detection ---

    [Fact]
    public void Detect_FindsSSN()
    {
        var results = PiiRedactor.Detect("SSN: 123-45-6789");
        Assert.Contains(results, r => r.type == "SSN" && r.match == "123-45-6789");
    }

    [Fact]
    public void Detect_FindsEmail()
    {
        var results = PiiRedactor.Detect("Contact user@example.com");
        Assert.Contains(results, r => r.type == "Email" && r.match == "user@example.com");
    }

    [Fact]
    public void Detect_FindsPhone()
    {
        var results = PiiRedactor.Detect("Call 555-123-4567");
        Assert.Contains(results, r => r.type == "Phone");
    }

    [Fact]
    public void Detect_FindsCreditCard()
    {
        var results = PiiRedactor.Detect("Card: 4111-1111-1111-1111");
        Assert.Contains(results, r => r.type == "CreditCard");
    }

    [Fact]
    public void Detect_ReturnsEmpty_WhenNoPii()
    {
        var results = PiiRedactor.Detect("Normal text about data processing.");
        Assert.Empty(results);
    }

    [Fact]
    public void Detect_FindsMultipleTypes()
    {
        var results = PiiRedactor.Detect("SSN 123-45-6789, email test@x.com, phone 555-111-2222");
        Assert.True(results.Count >= 3);
    }

    [Fact]
    public void Detect_EmptyInput_ReturnsEmpty()
    {
        Assert.Empty(PiiRedactor.Detect(""));
    }

    // --- ContainsPii ---

    [Fact]
    public void ContainsPii_True_ForSSN()
    {
        Assert.True(PiiRedactor.ContainsPii("My SSN is 123-45-6789"));
    }

    [Fact]
    public void ContainsPii_True_ForEmail()
    {
        Assert.True(PiiRedactor.ContainsPii("Email: admin@corp.com"));
    }

    [Fact]
    public void ContainsPii_False_ForCleanText()
    {
        Assert.False(PiiRedactor.ContainsPii("Profile 12345678 has a sync error."));
    }

    [Fact]
    public void ContainsPii_False_ForEmpty()
    {
        Assert.False(PiiRedactor.ContainsPii(""));
    }

    // --- Redaction ---

    [Fact]
    public void Redact_ReplacesSSN()
    {
        var result = PiiRedactor.Redact("SSN is 123-45-6789");
        Assert.Contains("[SSN]", result);
        Assert.DoesNotContain("123-45-6789", result);
    }

    [Fact]
    public void Redact_ReplacesEmail()
    {
        var result = PiiRedactor.Redact("Email: test@example.com");
        Assert.Contains("[EMAIL]", result);
        Assert.DoesNotContain("test@example.com", result);
    }

    [Fact]
    public void Redact_ReplacesPhone()
    {
        var result = PiiRedactor.Redact("Call 555-123-4567");
        Assert.Contains("[PHONE]", result);
        Assert.DoesNotContain("555-123-4567", result);
    }

    [Fact]
    public void Redact_ReplacesCreditCard()
    {
        var result = PiiRedactor.Redact("Card 4111-1111-1111-1111");
        Assert.Contains("[CREDIT_CARD]", result);
    }

    [Fact]
    public void Redact_MultipleTypes()
    {
        var result = PiiRedactor.Redact("SSN: 123-45-6789, email: a@b.com");
        Assert.Contains("[SSN]", result);
        Assert.Contains("[EMAIL]", result);
    }

    [Fact]
    public void Redact_EmptyInput_ReturnsEmpty()
    {
        Assert.Equal("", PiiRedactor.Redact(""));
    }

    [Fact]
    public void Redact_NoPii_ReturnsOriginal()
    {
        var input = "Normal text without PII.";
        Assert.Equal(input, PiiRedactor.Redact(input));
    }

    // --- Guardrail Integration: AddPiiRule ---

    [Fact]
    public void AddPiiRule_BlocksResponseWithPii()
    {
        var g = new OutputGuardrails();
        g.AddPiiRule();

        var result = g.Validate("prompt", "The SSN is 123-45-6789.");

        Assert.False(result.Passed);
        Assert.Contains(result.Violations, v => v.Contains("PII"));
    }

    [Fact]
    public void AddPiiRule_PassesCleanResponse()
    {
        var g = new OutputGuardrails();
        g.AddPiiRule();

        var result = g.Validate("prompt", "The profile has a sync delay.");

        Assert.True(result.Passed);
    }

    // --- Guardrail Integration: AddPiiLeakRule ---

    [Fact]
    public void AddPiiLeakRule_AllowsEchoedPii()
    {
        var g = new OutputGuardrails();
        g.AddPiiLeakRule();

        var result = g.Validate(
            "Explain error for user@example.com",
            "The user user@example.com has a sync issue.");

        Assert.True(result.Passed);
    }

    [Fact]
    public void AddPiiLeakRule_BlocksHallucinatedPii()
    {
        var g = new OutputGuardrails();
        g.AddPiiLeakRule();

        var result = g.Validate(
            "Explain the error",
            "Contact admin@internal.corp for help.");

        Assert.False(result.Passed);
    }

    [Fact]
    public void AddPiiLeakRule_PassesWhenNoPiiInResponse()
    {
        var g = new OutputGuardrails();
        g.AddPiiLeakRule();

        var result = g.Validate("test", "Clean response with no PII.");

        Assert.True(result.Passed);
    }
}
