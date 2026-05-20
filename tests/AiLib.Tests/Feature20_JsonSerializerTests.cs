using AiLib;
using Xunit;

namespace AiLib.Tests;

public class Feature20_JsonSerializerTests : IDisposable
{
    public void Dispose()
    {
        // Always reset to default after tests
        AiJson.UseNewtonsoft();
    }

    [Fact]
    public void Newtonsoft_Serialize()
    {
        AiJson.UseNewtonsoft();
        var json = AiJson.Serialize(new { name = "test", value = 42 });

        Assert.Contains("\"name\"", json);
        Assert.Contains("\"test\"", json);
        Assert.Contains("42", json);
    }

    [Fact]
    public void Newtonsoft_Deserialize()
    {
        AiJson.UseNewtonsoft();
        var json = "{\"Name\":\"hello\",\"Count\":7}";
        var obj = AiJson.Deserialize<TestDto>(json);

        Assert.NotNull(obj);
        Assert.Equal("hello", obj!.Name);
        Assert.Equal(7, obj.Count);
    }

    [Fact]
    public void SystemTextJson_Serialize()
    {
        AiJson.UseSystemTextJson();
        var json = AiJson.Serialize(new TestDto { Name = "stj", Count = 99 });

        Assert.Contains("stj", json);
        Assert.Contains("99", json);
    }

    [Fact]
    public void SystemTextJson_Deserialize()
    {
        AiJson.UseSystemTextJson();
        var json = "{\"name\":\"world\",\"count\":3}";
        var obj = AiJson.Deserialize<TestDto>(json);

        Assert.NotNull(obj);
        Assert.Equal("world", obj!.Name);
        Assert.Equal(3, obj.Count);
    }

    [Fact]
    public void SystemTextJson_CaseInsensitive()
    {
        AiJson.UseSystemTextJson();
        var json = "{\"NAME\":\"upper\",\"COUNT\":5}";
        var obj = AiJson.Deserialize<TestDto>(json);

        Assert.NotNull(obj);
        Assert.Equal("upper", obj!.Name);
        Assert.Equal(5, obj.Count);
    }

    [Fact]
    public void SwitchAtRuntime_Works()
    {
        AiJson.UseNewtonsoft();
        var json1 = AiJson.Serialize(new { x = 1 });

        AiJson.UseSystemTextJson();
        var json2 = AiJson.Serialize(new { x = 1 });

        Assert.Contains("1", json1);
        Assert.Contains("1", json2);
    }

    [Fact]
    public void CustomSerializer_CanBeSet()
    {
        var custom = new UpperCaseSerializer();
        AiJson.SetSerializer(custom);

        var json = AiJson.Serialize(new { test = "value" });

        Assert.Equal("CUSTOM_SERIALIZED", json);
    }

    [Fact]
    public void CustomSerializer_Deserialize()
    {
        var custom = new UpperCaseSerializer();
        AiJson.SetSerializer(custom);

        var result = AiJson.Deserialize<TestDto>("anything");

        Assert.NotNull(result);
        Assert.Equal("custom", result!.Name);
    }

    [Fact]
    public void Newtonsoft_NullInput_ReturnsNull()
    {
        AiJson.UseNewtonsoft();
        var result = AiJson.Deserialize<TestDto>("null");

        Assert.Null(result);
    }

    [Fact]
    public void SystemTextJson_RoundTrip()
    {
        AiJson.UseSystemTextJson();
        var original = new TestDto { Name = "roundtrip", Count = 123 };

        var json = AiJson.Serialize(original);
        var back = AiJson.Deserialize<TestDto>(json);

        Assert.NotNull(back);
        Assert.Equal(original.Name, back!.Name);
        Assert.Equal(original.Count, back.Count);
    }

    // --- Helpers ---

    record TestDto
    {
        public string Name { get; init; } = "";
        public int Count { get; init; }
    }

    class UpperCaseSerializer : IAiJsonSerializer
    {
        public string Serialize(object obj) => "CUSTOM_SERIALIZED";
        public T? Deserialize<T>(string json)
        {
            if (typeof(T) == typeof(TestDto))
                return (T)(object)new TestDto { Name = "custom", Count = 0 };
            return default;
        }
    }
}
