// Codec JSON des tests hors Unity : celui du serveur (mêmes règles que JsonUtility).
using Gomies.Core;
using Gomies.ServerHost;

namespace Gomies.Online.Tests
{
    public sealed class StjCodec : IJsonCodec
    {
        public string ToJson(object value) => ServerJson.Instance.ToJson(value);
        public T FromJson<T>(string json) => ServerJson.Instance.FromJson<T>(json);
    }
}
