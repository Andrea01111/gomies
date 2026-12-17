// API éditeur apparues en 2021.2+, absentes de UnityEditor.dll 2021.1 (NuGet Unity3D.SDK) :
// surface minimale pour compiler hors éditeur (tools/ci/ci.py compile).
namespace UnityEditor.Build
{
    public readonly struct NamedBuildTarget
    {
        readonly BuildTargetGroup _group;
        NamedBuildTarget(BuildTargetGroup g) { _group = g; }
        public static readonly NamedBuildTarget Unknown = new NamedBuildTarget(BuildTargetGroup.Unknown);
        public static readonly NamedBuildTarget Standalone = new NamedBuildTarget(BuildTargetGroup.Standalone);
        public static readonly NamedBuildTarget Android = new NamedBuildTarget(BuildTargetGroup.Android);
        public static readonly NamedBuildTarget iOS = new NamedBuildTarget(BuildTargetGroup.iOS);
        public static readonly NamedBuildTarget WebGL = new NamedBuildTarget(BuildTargetGroup.WebGL);
        public BuildTargetGroup ToBuildTargetGroup() => _group;
        public static NamedBuildTarget FromBuildTargetGroup(BuildTargetGroup g) => new NamedBuildTarget(g);
        // les surcharges NamedBuildTarget de PlayerSettings n'existent pas en 2021.1 : on retombe sur BuildTargetGroup
        public static implicit operator BuildTargetGroup(NamedBuildTarget t) => t._group;
    }
}

namespace Gomies.Ci
{
    /// <summary>PlayerSettings.Android.optimizedFramePacing (2022+) : ci.py renomme l'appel vers ici.</summary>
    public static class AndroidPlayerSettings2022 { public static bool optimizedFramePacing { get; set; } }
}
