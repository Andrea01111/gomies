// Codec JSON des tests hors éditeur (CI) : mêmes règles que JsonUtility et que le serveur
// (champs publics, propriétés calculées ignorées, null omis, énumérations en entiers).
// Sous Unity, OnlineTestKit prend JsonUtilityCodec (#if UNITY_5_3_OR_NEWER).
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gomies.Core
{
    public sealed class StjCodec : IJsonCodec
    {
        public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            IncludeFields = true,
            IgnoreReadOnlyProperties = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            MaxDepth = 32,
        };

        public string ToJson(object value) => value == null ? "" : JsonSerializer.Serialize(value, value.GetType(), Options);

        public T FromJson<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return default;
            try { return JsonSerializer.Deserialize<T>(json, Options); }
            catch (JsonException) { return default; }
        }
    }
}
