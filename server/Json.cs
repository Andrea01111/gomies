// Codec JSON du serveur : mêmes règles que JsonUtility côté Unity
// (champs publics, pas de propriétés calculées, énumérations en entiers,
// null omis pour que JsonUtility garde les valeurs par défaut).
using System.Text.Json;
using System.Text.Json.Serialization;
using Gomies.Core;

namespace Gomies.ServerHost
{
    public sealed class ServerJson : IJsonCodec
    {
        public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            IncludeFields = true,
            IgnoreReadOnlyProperties = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            MaxDepth = 32,
        };

        public static readonly ServerJson Instance = new ServerJson();

        public string ToJson(object value) => value == null ? "{}" : JsonSerializer.Serialize(value, value.GetType(), Options);

        public T FromJson<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return default;
            try { return JsonSerializer.Deserialize<T>(json, Options); }
            catch (JsonException) { return default; }
        }
    }
}
