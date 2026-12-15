using UnityEngine;

namespace Gomies.Core
{
    /// <summary>IJsonCodec de Unity (JsonUtility : champs publics des classes [Serializable]).</summary>
    public sealed class JsonUtilityCodec : IJsonCodec
    {
        public string ToJson(object value) => value == null ? "" : JsonUtility.ToJson(value);
        public T FromJson<T>(string json) => string.IsNullOrEmpty(json) ? default : JsonUtility.FromJson<T>(json);
    }
}
