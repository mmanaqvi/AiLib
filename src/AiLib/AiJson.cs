using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AiLib;

/// <summary>
/// Abstraction over JSON serialization. Defaults to Newtonsoft.Json but can be
/// replaced with System.Text.Json for reduced dependency footprint.
/// 
/// Usage:
///   // Switch to System.Text.Json globally:
///   AiJson.UseSystemTextJson();
///   
///   // Or provide a custom implementation:
///   AiJson.SetSerializer(new MyCustomSerializer());
/// </summary>
public static class AiJson
{
    private static IAiJsonSerializer _serializer = new NewtonsoftSerializer();

    public static void SetSerializer(IAiJsonSerializer serializer) => _serializer = serializer;

    /// <summary>Switch to System.Text.Json (removes Newtonsoft dependency at runtime).</summary>
    public static void UseSystemTextJson() => _serializer = new SystemTextJsonSerializer();

    /// <summary>Switch back to Newtonsoft.Json (default).</summary>
    public static void UseNewtonsoft() => _serializer = new NewtonsoftSerializer();

    public static string Serialize(object obj) => _serializer.Serialize(obj);
    public static T? Deserialize<T>(string json) => _serializer.Deserialize<T>(json);
}

/// <summary>JSON serializer contract for AiLib.</summary>
public interface IAiJsonSerializer
{
    string Serialize(object obj);
    T? Deserialize<T>(string json);
}

internal class NewtonsoftSerializer : IAiJsonSerializer
{
    public string Serialize(object obj) => JsonConvert.SerializeObject(obj);
    public T? Deserialize<T>(string json) => JsonConvert.DeserializeObject<T>(json);
}

internal class SystemTextJsonSerializer : IAiJsonSerializer
{
    private static readonly System.Text.Json.JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public string Serialize(object obj) => System.Text.Json.JsonSerializer.Serialize(obj, Options);
    public T? Deserialize<T>(string json) => System.Text.Json.JsonSerializer.Deserialize<T>(json, Options);
}
