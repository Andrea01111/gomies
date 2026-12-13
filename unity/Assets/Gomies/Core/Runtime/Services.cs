using System;
using System.Collections.Generic;

namespace Gomies.Core
{
    /// <summary>
    /// Registre minimal de services partagés entre modules, pour éviter les
    /// références croisées entre asmdef. Exemple : l'arène fait
    /// Services.Register&lt;IArenaSim&gt;(this) dans Awake, la chute fait
    /// Services.Get&lt;IArenaSim&gt;() quand un Gomie atterrit.
    /// Vidé à chaque entrée en Play Mode (GameBootstrap).
    /// </summary>
    public static class Services
    {
        static readonly Dictionary<Type, object> Map = new Dictionary<Type, object>();

        public static void Register<T>(T service) where T : class
        {
            Map[typeof(T)] = service ?? throw new ArgumentNullException(nameof(service));
        }

        /// <summary>Retire le service seulement s'il s'agit bien de cette instance.</summary>
        public static void Unregister<T>(T service) where T : class
        {
            if (Map.TryGetValue(typeof(T), out var cur) && ReferenceEquals(cur, service)) Map.Remove(typeof(T));
        }

        public static T Get<T>() where T : class
        {
            if (Map.TryGetValue(typeof(T), out var s)) return (T)s;
            throw new InvalidOperationException($"Service non enregistré : {typeof(T).Name}");
        }

        public static bool TryGet<T>(out T service) where T : class
        {
            if (Map.TryGetValue(typeof(T), out var s)) { service = (T)s; return true; }
            service = null;
            return false;
        }

        public static void Clear() => Map.Clear();
    }
}
