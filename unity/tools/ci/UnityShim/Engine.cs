// Squelettes d'UnityEngine pour les tests hors éditeur : assez pour COMPILER les fichiers listés
// dans ci.py (SHIM_FILES) et exécuter leur logique pure. Pas de scène, pas de physique.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UnityEngine
{
    public struct Color : IEquatable<Color>
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white => new Color(1, 1, 1);
        public static Color black => new Color(0, 0, 0);
        public static Color clear => new Color(0, 0, 0, 0);
        public static Color red => new Color(1, 0, 0);
        public static Color green => new Color(0, 1, 0);
        public static Color blue => new Color(0, 0, 1);
        public static Color yellow => new Color(1, 0.921568632f, 0.0156862754f);
        public static Color gray => new Color(0.5f, 0.5f, 0.5f);
        public static Color Lerp(Color x, Color y, float t)
        {
            t = Mathf.Clamp01(t);
            return new Color(x.r + (y.r - x.r) * t, x.g + (y.g - x.g) * t, x.b + (y.b - x.b) * t, x.a + (y.a - x.a) * t);
        }
        public static Color operator *(Color c, float d) => new Color(c.r * d, c.g * d, c.b * d, c.a * d);
        public static Color operator *(Color x, Color y) => new Color(x.r * y.r, x.g * y.g, x.b * y.b, x.a * y.a);
        public static Color operator +(Color x, Color y) => new Color(x.r + y.r, x.g + y.g, x.b + y.b, x.a + y.a);
        public bool Equals(Color o) => r == o.r && g == o.g && b == o.b && a == o.a;
        public override bool Equals(object o) => o is Color c && Equals(c);
        public override int GetHashCode() => HashCode.Combine(r, g, b, a);
        public static bool operator ==(Color x, Color y) => x.Equals(y);
        public static bool operator !=(Color x, Color y) => !x.Equals(y);
    }

    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }

    public static class Debug
    {
        public static readonly List<string> Logs = new List<string>();
        public static void Log(object m) => Logs.Add("[log] " + m);
        public static void LogWarning(object m) => Logs.Add("[warning] " + m);
        public static void LogError(object m) => Logs.Add("[error] " + m);
        public static void LogException(Exception e) => Logs.Add("[exception] " + e);
        public static void Log(object m, Object ctx) => Log(m);
        public static void LogWarning(object m, Object ctx) => LogWarning(m);
        public static void LogError(object m, Object ctx) => LogError(m);
        public static void LogFormat(string f, params object[] a) => Log(string.Format(f, a));
        public static void LogWarningFormat(string f, params object[] a) => LogWarning(string.Format(f, a));
        public static void LogErrorFormat(string f, params object[] a) => LogError(string.Format(f, a));
        public static void Assert(bool c, string m = null) { if (!c) LogError("Assertion: " + m); }
        public static void DrawLine(Vector3 a, Vector3 b, Color c, float d = 0f) { }
        public static void DrawRay(Vector3 a, Vector3 b, Color c, float d = 0f) { }
    }

    /// <summary>Approximation de JsonUtility (champs publics, pas de propriétés, énumérations en entiers).</summary>
    public static class JsonUtility
    {
        static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            IncludeFields = true,
            IgnoreReadOnlyProperties = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        };
        public static string ToJson(object o) => o == null ? "" : JsonSerializer.Serialize(o, o.GetType(), Options);
        public static string ToJson(object o, bool pretty) => ToJson(o);
        public static T FromJson<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
        public static object FromJson(string json, Type t) => JsonSerializer.Deserialize(json, t, Options);
    }

    public static class PlayerPrefs
    {
        static readonly Dictionary<string, object> Store = new Dictionary<string, object>();
        public static void SetString(string k, string v) => Store[k] = v;
        public static void SetInt(string k, int v) => Store[k] = v;
        public static void SetFloat(string k, float v) => Store[k] = v;
        public static string GetString(string k, string d = "") => Store.TryGetValue(k, out var v) && v is string s ? s : d;
        public static int GetInt(string k, int d = 0) => Store.TryGetValue(k, out var v) && v is int i ? i : d;
        public static float GetFloat(string k, float d = 0f) => Store.TryGetValue(k, out var v) && v is float f ? f : d;
        public static bool HasKey(string k) => Store.ContainsKey(k);
        public static void DeleteKey(string k) => Store.Remove(k);
        public static void DeleteAll() => Store.Clear();
        public static void Save() { }
    }

    public enum RuntimePlatform { WindowsEditor = 7, LinuxEditor = 16, OSXEditor = 0, Android = 11, IPhonePlayer = 8 }
    public enum SystemLanguage { English = 10, French = 14, Spanish = 34, Unknown = 42 }

    public static class Application
    {
        public static string persistentDataPath = Path.Combine(Path.GetTempPath(), "gomies-ci");
        public static string temporaryCachePath = Path.GetTempPath();
        public static string dataPath = Path.Combine(Directory.GetCurrentDirectory(), "Assets");
        public static bool isPlaying => false;
        public static bool isEditor => true;
        public static bool isMobilePlatform => false;
        public static RuntimePlatform platform => RuntimePlatform.LinuxEditor;
        public static SystemLanguage systemLanguage => SystemLanguage.French;
        public static string version => "0.0.0-ci";
        public static int targetFrameRate { get; set; }
    }

    public static class Random
    {
        static System.Random _r = new System.Random(0);
        public static void InitState(int seed) => _r = new System.Random(seed);
        public static float value => (float)_r.NextDouble();
        public static float Range(float min, float max) => min + (float)_r.NextDouble() * (max - min);
        public static int Range(int min, int max) => min >= max ? min : _r.Next(min, max);
    }

    public static class Time
    {
        public static float time, deltaTime = 1f / 60f, fixedDeltaTime = 0.02f, unscaledTime, unscaledDeltaTime = 1f / 60f;
        public static float timeScale = 1f, realtimeSinceStartup;
        public static int frameCount;
    }

    [Flags]
    public enum HideFlags { None = 0, HideInHierarchy = 1, HideInInspector = 2, DontSaveInEditor = 4, NotEditable = 8,
                            DontSaveInBuild = 16, DontUnloadUnusedAsset = 32, DontSave = 52, HideAndDontSave = 61 }

    /// <summary>Aucune ressource hors éditeur : Load rend null (les appelants retombent sur leurs valeurs par défaut).</summary>
    public static class Resources
    {
        public static T Load<T>(string path) where T : Object => null;
        public static Object Load(string path) => null;
        public static T[] LoadAll<T>(string path) where T : Object => new T[0];
    }

    public class Object
    {
        public string name { get; set; }
        public HideFlags hideFlags { get; set; }
        public static void Destroy(Object o) { }
        public static void Destroy(Object o, float t) { }
        public static void DestroyImmediate(Object o) { }
        public static void DontDestroyOnLoad(Object o) { }
        public static implicit operator bool(Object o) => !ReferenceEquals(o, null);
        public int GetInstanceID() => GetHashCode();
    }

    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject, new() => new T();
    }

    public class Component : Object
    {
        public GameObject gameObject { get; internal set; }
        public Transform transform => gameObject?.transform;
        public T GetComponent<T>() where T : class => gameObject?.GetComponent<T>();
    }

    public class Behaviour : Component { public bool enabled { get; set; } = true; }
    public class MonoBehaviour : Behaviour { }

    public class Transform : Component
    {
        public Vector3 position { get; set; }
        public Vector3 localPosition { get; set; }
        public Quaternion rotation { get; set; } = Quaternion.identity;
        public Quaternion localRotation { get; set; } = Quaternion.identity;
        public Vector3 localScale { get; set; } = Vector3.one;
        public Transform parent { get; set; }
        public void SetParent(Transform p, bool worldPositionStays = true) => parent = p;
    }

    public sealed class GameObject : Object
    {
        readonly List<Component> _components = new List<Component>();
        public GameObject(string name = "GameObject")
        {
            this.name = name;
            transform = new Transform { gameObject = this };
            _components.Add(transform);
        }
        public Transform transform { get; }
        public bool activeSelf { get; private set; } = true;
        public void SetActive(bool v) => activeSelf = v;
        public T AddComponent<T>() where T : Component, new()
        {
            var c = new T { gameObject = this };
            _components.Add(c);
            return c;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (var c in _components) if (c is T t) return t;
            return null;
        }
    }

    public class Rigidbody : Component
    {
        public Vector3 position { get; set; }
        public Quaternion rotation { get; set; } = Quaternion.identity;
        public Vector3 linearVelocity { get; set; }
        public Vector3 velocity { get => linearVelocity; set => linearVelocity = value; }
        public Vector3 angularVelocity { get; set; }
        public float mass { get; set; } = 1f;
        public float linearDamping { get; set; }
        public float angularDamping { get; set; } = 0.05f;
        public bool isKinematic { get; set; }
        public bool useGravity { get; set; } = true;
    }

    public class Collider : Component
    {
        public bool isTrigger { get; set; }
        public Rigidbody attachedRigidbody => gameObject?.GetComponent<Rigidbody>();
    }
    public class SphereCollider : Collider { public float radius { get; set; } = 0.5f; public Vector3 center { get; set; } }

    public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad, AfterAssembliesLoaded, BeforeSplashScreen, SubsystemRegistration }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute() { }
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType t) { }
    }

    [AttributeUsage(AttributeTargets.Field)] public sealed class SerializeField : Attribute { }
    [AttributeUsage(AttributeTargets.Field)] public sealed class HideInInspector : Attribute { }
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)] public sealed class HeaderAttribute : Attribute { public HeaderAttribute(string h) { } }
    [AttributeUsage(AttributeTargets.Field)] public sealed class TooltipAttribute : Attribute { public TooltipAttribute(string t) { } }
    [AttributeUsage(AttributeTargets.Field)] public sealed class RangeAttribute : Attribute { public RangeAttribute(float a, float b) { } }
    [AttributeUsage(AttributeTargets.Field)] public sealed class MinAttribute : Attribute { public MinAttribute(float a) { } }
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)] public sealed class SpaceAttribute : Attribute { public SpaceAttribute() { } public SpaceAttribute(float h) { } }
    [AttributeUsage(AttributeTargets.Field)] public sealed class TextAreaAttribute : Attribute { public TextAreaAttribute() { } public TextAreaAttribute(int a, int b) { } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class DisallowMultipleComponent : Attribute { }
    [AttributeUsage(AttributeTargets.Class)] public sealed class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int o) { } }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)] public sealed class RequireComponent : Attribute { public RequireComponent(Type t) { } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class AddComponentMenu : Attribute { public AddComponentMenu(string m) { } public AddComponentMenu(string m, int o) { } }
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class CreateAssetMenuAttribute : Attribute
    {
        public string fileName { get; set; }
        public string menuName { get; set; }
        public int order { get; set; }
    }
}

namespace UnityEngine.Serialization
{
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
    public sealed class FormerlySerializedAsAttribute : Attribute { public FormerlySerializedAsAttribute(string n) { } }
}
