#!/usr/bin/env python3
"""Validation du projet Unity SANS éditeur (CI GitHub Actions et sessions cloud).

  python3 unity/tools/ci/ci.py tests     [--suite Nom] [--no-run]
      Exécute les tests EditMode avec .NET 8 + NUnit :
        - suites « pures » : sources des asmdef C# pur (noEngineReferences) + tests ;
        - suites « shim » : quelques fichiers moteur choisis (SHIM_FILES), compilés
          contre un UnityEngine managé minimal (tools/ci/UnityShim : Vector3, Quaternion,
          Mathf, JsonUtility via System.Text.Json, PlayerPrefs en mémoire...) ;
        - suites « unity » : besoin du vrai moteur (PhysX, GameObject) -> job GameCI seulement.
      Chaque test asmdef = un assembly (même découpage qu'Unity), dossier courant = unity/.

  python3 unity/tools/ci/ci.py compile
      Compile CHAQUE asmdef (runtime, éditeur, tests) contre les DLL de référence Unity
      (NuGet UnityEngine.Modules 2021.3) + tools/ci/UnityStubs (API Unity 6, Input System,
      URP, UnityEditor...). Attrape les erreurs de compilation, n'exécute rien.

Les projets générés vont dans build/ci/ (ignoré par git).
"""
import argparse
import glob
import json
import os
import re
import shutil
import subprocess
import sys
import xml.sax.saxutils as sx

HERE = os.path.dirname(os.path.abspath(__file__))
UNITY = os.path.normpath(os.path.join(HERE, "..", ".."))
REPO = os.path.normpath(os.path.join(UNITY, ".."))
ASSETS = os.path.join(UNITY, "Assets", "Gomies")
OUT = os.path.join(REPO, "build", "ci")

UNITY_MODULES = "2021.3.33"   # NuGet UnityEngine.Modules (références, corps vides)
UNITY_EDITOR_SDK = "2021.1.14.1"  # NuGet Unity3D.SDK : on n'en prend que UnityEditor.dll
NUNIT = [("Microsoft.NET.Test.Sdk", "17.11.1"), ("NUnit", "3.14.0"), ("NUnit3TestAdapter", "4.6.0")]
LANG = "9.0"                  # C# d'Unity 6

# Fichiers moteur compilables contre le shim, par asmdef (chemins relatifs à Assets/Gomies).
# Une suite « shim » inclut, pour chaque asmdef moteur de sa fermeture, exactement ces fichiers.
SHIM_FILES = {
    "Gomies.Core": [
        "Core/Runtime/Contracts.cs", "Core/Runtime/GameEvents.cs", "Core/Runtime/Services.cs",
        "Core/Runtime/MatchContracts.cs", "Core/Runtime/MenuContracts.cs", "Core/Runtime/SpellContracts.cs",
        "Core/Runtime/GrabContracts.cs", "Core/Runtime/GomieContracts.cs", "Core/Runtime/FallContracts.cs",
        "Core/Runtime/OptionsContracts.cs", "Core/Runtime/Layers.cs", "Core/Runtime/JsonUtilityCodec.cs",
    ],
    "Gomies.Meta": [
        "Meta/Runtime/ProfileContracts.cs", "Meta/Runtime/ProfileAdapters.cs", "Meta/Runtime/MetaStore.cs",
        "Meta/Runtime/OnlineProfileAdapter.cs",
    ],
    "Gomies.Fall": [
        "Fall/Runtime/FallConfig.cs", "Fall/Runtime/Util/SeededRng.cs", "Fall/Runtime/Util/FallMath.cs",
        "Fall/Runtime/Driver/DeckLayout.cs",
    ],
    "Gomies.Rendering": [],  # dépendance transitive, rien d'utile aux tests
    "Gomies.Character": [
        "Character/Runtime/Motion/GomieMotor.cs", "Character/Runtime/Tuning/GomieTuning.cs",
        "Character/Runtime/View/GltfSpace.cs", "Character/Runtime/View/GomiePose.cs",
        "Character/Runtime/View/JellySpring.cs",
        "Character/Runtime/Input/FallGestures.cs", "Character/Runtime/Grab/GrabSystem.cs",
    ],
}

# Suites qui demandent le vrai moteur (raison affichée) : exécutées par le job GameCI.
UNITY_ONLY = {
    "Gomies.Character.Tests.PlayMode": "PhysX (UnityTest, WaitForFixedUpdate)",
}

# Fichiers de test écartés d'une suite shim (nom de fichier -> raison).
SHIM_SKIP_FILES = {
    "Gomies.Fall.Tests.EditMode": {"FallTests.cs": "FallTube : GameObject et colliders réels"},
}

TEST_REFS = {"UnityEngine.TestRunner", "UnityEditor.TestRunner"}


def load_asmdefs():
    defs = {}
    for path in sorted(glob.glob(os.path.join(ASSETS, "**", "*.asmdef"), recursive=True)):
        with open(path, encoding="utf-8") as f:
            d = json.load(f)
        d["_dir"] = os.path.dirname(path)
        d["_path"] = path
        defs[d["name"]] = d
    return defs


def sources(asm, defs):
    """Fichiers .cs d'un asmdef : son dossier, sans les sous-dossiers qui ont leur propre asmdef."""
    root = asm["_dir"]
    others = [d["_dir"] + os.sep for d in defs.values() if d["_dir"] != root and d["_dir"].startswith(root + os.sep)]
    out = []
    for f in sorted(glob.glob(os.path.join(root, "**", "*.cs"), recursive=True)):
        if any(f.startswith(o) for o in others):
            continue
        out.append(f)
    return out


def closure(name, defs):
    seen, order = set(), []

    def visit(n):
        if n in seen or n not in defs:
            return
        seen.add(n)
        for r in defs[n].get("references", []):
            visit(r)
        order.append(n)
    visit(name)
    return order


def is_test(d):
    return any(r in TEST_REFS for r in d.get("references", []))


def is_pure(d):
    return bool(d.get("noEngineReferences"))


def rel(p, start):
    return os.path.relpath(p, start).replace(os.sep, "/")


EDITOR_REF = f"""  <ItemGroup>
    <PackageReference Include="Unity3D.SDK" Version="{UNITY_EDITOR_SDK}" ExcludeAssets="all" GeneratePathProperty="true" />
    <Reference Include="UnityEditor"><HintPath>$(PkgUnity3D_SDK)/lib/UnityEditor.dll</HintPath><Private>false</Private></Reference>
  </ItemGroup>"""


def csproj(path, *, tfm, items, packages=(), defines=(), refs=(), extra=""):
    lines = ['<Project Sdk="Microsoft.NET.Sdk">', "  <PropertyGroup>",
             f"    <TargetFramework>{tfm}</TargetFramework>",
             f"    <LangVersion>{LANG}</LangVersion>",
             "    <Nullable>disable</Nullable><ImplicitUsings>disable</ImplicitUsings>",
             "    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>",
             "    <IsPackable>false</IsPackable><TreatWarningsAsErrors>false</TreatWarningsAsErrors>",
             "    <NoWarn>CS0028;CS0649;CS0414;CS0067;CS0169;CS0618;CS0162;CS0168;CS0219;CS1998;CS8981</NoWarn>",
             "    <SatelliteResourceLanguages>en</SatelliteResourceLanguages>",
             f"    <DefineConstants>$(DefineConstants);{';'.join(defines)}</DefineConstants>",
             "    <GenerateAssemblyInfo>false</GenerateAssemblyInfo>",
             "  </PropertyGroup>", extra, "  <ItemGroup>"]
    d = os.path.dirname(path)
    for f in items:
        lines.append(f'    <Compile Include="{sx.escape(rel(f, d))}" />')
    for n, v in packages:
        lines.append(f'    <PackageReference Include="{n}" Version="{v}" />')
    for r in refs:
        lines.append(f'    <ProjectReference Include="{sx.escape(rel(r, d))}" />')
    lines += ["  </ItemGroup>", "</Project>", ""]
    os.makedirs(d, exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        f.write("\n".join(lines))


# ---------------------------------------------------------------- tests


def plan_tests(defs):
    """-> liste de (suite, mode, fichiers, raison)."""
    plans = []
    for name, d in sorted(defs.items()):
        if not is_test(d):
            continue
        if name in UNITY_ONLY:
            plans.append((name, "unity", [], UNITY_ONLY[name]))
            continue
        files, mode, missing = [], "pure", []
        for dep in closure(name, defs):
            dd = defs[dep]
            if dep == name:
                for f in sources(dd, defs):
                    if os.path.basename(f) in SHIM_SKIP_FILES.get(name, {}):
                        continue
                    files.append(f)
            elif is_pure(dd):
                files += sources(dd, defs)
            elif dep in SHIM_FILES:
                mode = "shim"
                files += [os.path.join(ASSETS, p) for p in SHIM_FILES[dep]]
            else:
                missing.append(dep)
        if missing:
            plans.append((name, "unity", [], "dépend de " + ", ".join(missing)))
        else:
            if any(open(f, encoding="utf-8").read().find("using UnityEngine") >= 0 for f in files):
                mode = "shim"
            plans.append((name, mode, files, ""))
    return plans


def gen_tests(defs, only=None):
    root = os.path.join(OUT, "tests")
    shutil.rmtree(root, ignore_errors=True)
    shim = sorted(glob.glob(os.path.join(HERE, "UnityShim", "*.cs")))
    support = sorted(glob.glob(os.path.join(HERE, "Support", "*.cs")))
    projects, report = [], []
    for name, mode, files, why in plan_tests(defs):
        if only and name not in only:
            continue
        if mode == "unity":
            report.append((name, "Unity seulement", why))
            continue
        d = os.path.join(root, name)
        os.makedirs(d, exist_ok=True)
        with open(os.path.join(d, "CiWorkingDirectory.cs"), "w", encoding="utf-8") as f:
            f.write("// généré par tools/ci/ci.py : les tests lisent des fichiers relatifs au projet Unity\n"
                    "[NUnit.Framework.SetUpFixture]\npublic sealed class CiWorkingDirectory\n{\n"
                    "    [NUnit.Framework.OneTimeSetUp] public void Go() => System.IO.Directory.SetCurrentDirectory("
                    + json.dumps(UNITY) + ");\n}\n")
        items = files + [os.path.join(d, "CiWorkingDirectory.cs")]
        if "Gomies.Core.Data" in closure(name, defs):
            items += support  # codec JSON des tests (IJsonCodec vit dans Core.Data)
        if mode == "shim":
            items += shim
        p = os.path.join(d, name + ".csproj")
        csproj(p, tfm="net8.0", items=items, packages=NUNIT, defines=["GOMIES_CI"])
        projects.append(p)
        report.append((name, mode, f"{len(files)} fichiers"))
    return projects, report


def run(cmd, **kw):
    print("$ " + " ".join(cmd), flush=True)
    return subprocess.call(cmd, **kw)


def cmd_tests(args):
    defs = load_asmdefs()
    projects, report = gen_tests(defs, args.suite)
    for n, m, w in report:
        print(f"  {n:40} {m:16} {w}")
    for suite, files in SHIM_SKIP_FILES.items():
        for f, why in files.items():
            print(f"  {suite:40} {'sans ' + f:16} {why}")
    root = os.path.join(OUT, "tests")
    for old in glob.glob(os.path.join(root, "Gomies.Ci.Tests.sln*")):
        os.remove(old)
    if run(["dotnet", "new", "sln", "-n", "Gomies.Ci.Tests", "-o", root], stdout=subprocess.DEVNULL):
        return 1
    # .sln (SDK 8) ou .slnx (SDK 10+, préinstallé sur les runners GitHub)
    sln = glob.glob(os.path.join(root, "Gomies.Ci.Tests.sln*"))[0]
    if run(["dotnet", "sln", sln, "add"] + projects, stdout=subprocess.DEVNULL):
        return 1
    if args.no_run:
        return 0
    results = os.path.join(OUT, "test-results")
    shutil.rmtree(results, ignore_errors=True)
    code = run(["dotnet", "test", sln, "--nologo", "-v", "q", "--logger", "trx", "--results-directory", results])
    print("\n" + (f"OK : {len(projects)} suites exécutées hors éditeur" if code == 0 else "ÉCHEC des tests (voir ci-dessus)"))
    return code


# ---------------------------------------------------------------- compile

# Unity 6 a renommé ces API ; les DLL de référence 2021.3 ont encore l'ancien nom. Appliqué à une
# COPIE des sources moteur. Les membres de Rigidbody ne sont renommés que sur une variable rb/body.
RENAMES = [
    (r"\b(\w*(?:[rR]b|[bB]ody))\.linearVelocity\b", r"\1.velocity"),
    (r"\b(\w*(?:[rR]b|[bB]ody))\.linearDamping\b", r"\1.drag"),
    (r"\b(\w*(?:[rR]b|[bB]ody))\.angularDamping\b", r"\1.angularDrag"),
    (r"\bPhysicsMaterial(Combine)?\b", r"PhysicMaterial\1"),
    # FrameTiming (2022.1+) : champs détaillés ramenés au temps CPU global de 2021.3
    (r"\.cpu(MainThreadFrameTime|RenderThreadFrameTime|MainThreadPresentWaitTime)\b", r".cpuFrameTime"),
    (r"\bPlayerSettings\.Android\.optimizedFramePacing\b", r"Gomies.Ci.AndroidPlayerSettings2022.optimizedFramePacing"),
    # Manipulator.(Un)RegisterCallbacks... : public en 2021.3, protected en Unity 6
    (r"\bprotected override void (RegisterCallbacksOnTarget|UnregisterCallbacksFromTarget)\b", r"public override void \1"),
]
COMPILE_DEFINES = ["UNITY_5_3_OR_NEWER", "UNITY_2019_4_OR_NEWER", "UNITY_2021_3_OR_NEWER",
                   "ENABLE_INPUT_SYSTEM", "UNITY_INCLUDE_TESTS", "GOMIES_CI"]
EDITOR_DEFINES = ["UNITY_EDITOR"]


def gen_compile(defs):
    root = os.path.join(OUT, "compile")
    shutil.rmtree(root, ignore_errors=True)
    src_root = os.path.join(root, "src")
    stubs_dir = os.path.join(root, "Gomies.Ci.UnityStubs")
    stubs = os.path.join(stubs_dir, "Gomies.Ci.UnityStubs.csproj")
    unity_pkg = [("UnityEngine.Modules", UNITY_MODULES)]
    csproj(stubs, tfm="netstandard2.1", items=sorted(glob.glob(os.path.join(HERE, "UnityStubs", "*.cs"))),
           packages=unity_pkg + [("NUnit", "3.14.0")], defines=COMPILE_DEFINES + EDITOR_DEFINES, extra=EDITOR_REF)
    projects = {}
    for name, d in defs.items():
        projects[name] = os.path.join(root, name, name + ".csproj")
    for name, d in sorted(defs.items()):
        items = []
        for f in sources(d, defs):
            dst = os.path.join(src_root, rel(f, ASSETS))
            os.makedirs(os.path.dirname(dst), exist_ok=True)
            with open(f, encoding="utf-8") as fi:
                text = fi.read()
            if not is_pure(d):
                for a, b in RENAMES:
                    text = re.sub(a, b, text)
            with open(dst, "w", encoding="utf-8") as fo:
                fo.write(text)
            items.append(dst)
        refs = [projects[r] for r in d.get("references", []) if r in projects]
        editor = d.get("includePlatforms") == ["Editor"]
        editor_code = editor or is_test(d)
        if is_pure(d):
            csproj(projects[name], tfm="netstandard2.1", items=items, refs=refs, defines=["GOMIES_CI"])
        else:
            csproj(projects[name], tfm="netstandard2.1", items=items, refs=refs + [stubs],
                   packages=unity_pkg + ([("NUnit", "3.14.0")] if is_test(d) else []),
                   defines=COMPILE_DEFINES + (EDITOR_DEFINES if editor_code else []),
                   extra=EDITOR_REF if editor_code else "")
    sln = os.path.join(root, "Gomies.Ci.Compile.proj")
    with open(sln, "w", encoding="utf-8") as f:
        f.write('<Project Sdk="Microsoft.Build.Traversal/4.1.0">\n  <ItemGroup>\n')
        for p in sorted(projects.values()):
            f.write(f'    <ProjectReference Include="{sx.escape(rel(p, root))}" />\n')
        f.write("  </ItemGroup>\n</Project>\n")
    return sln, len(projects)


ERR = re.compile(r"^(?P<file>[^(\s]+\.cs)\((?P<line>\d+),(?P<col>\d+)\): (?P<kind>error|warning) (?P<code>CS\d+): (?P<msg>.*?)(?: \[[^\]]*\])?$")


def report_build(output, src_root):
    """Ramène les chemins de la copie (build/ci/compile/src) vers unity/Assets/Gomies ; annotations GitHub."""
    seen, errors = set(), 0
    gh = os.environ.get("GITHUB_ACTIONS") == "true"
    for line in output.splitlines():
        m = ERR.match(line.strip())
        if not m or m.group("kind") != "error":
            continue
        f = m.group("file")
        if f.startswith(src_root):
            f = os.path.join(ASSETS, os.path.relpath(f, src_root))
        f = rel(f, REPO)
        key = (f, m.group("line"), m.group("code"))
        if key in seen:
            continue
        seen.add(key)
        errors += 1
        print(f"{f}({m.group('line')},{m.group('col')}): {m.group('code')} {m.group('msg')}")
        if gh:
            print(f"::error file={f},line={m.group('line')},col={m.group('col')}::{m.group('code')} {m.group('msg')}")
    return errors


def cmd_compile(args):
    defs = load_asmdefs()
    sln, n = gen_compile(defs)
    print(f"{n} asmdef -> {os.path.dirname(sln)}")
    if args.no_run:
        return 0
    cmd = ["dotnet", "build", sln, "--nologo", "-v", "q", "-clp:ErrorsOnly;NoSummary"]
    print("$ " + " ".join(cmd), flush=True)
    p = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
    errors = report_build(p.stdout, os.path.join(OUT, "compile", "src"))
    if p.returncode and not errors:
        print(p.stdout)  # échec hors compilation C# (restauration NuGet...)
    print(f"OK : les {n} asmdef compilent" if p.returncode == 0 else f"ÉCHEC : {errors} erreur(s) de compilation")
    return p.returncode


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    t = sub.add_parser("tests")
    t.add_argument("--suite", action="append", help="nom de l'asmdef de test (répétable)")
    t.add_argument("--no-run", action="store_true")
    t.set_defaults(fn=cmd_tests)
    c = sub.add_parser("compile")
    c.add_argument("--no-run", action="store_true")
    c.set_defaults(fn=cmd_compile)
    args = ap.parse_args()
    sys.exit(args.fn(args))


if __name__ == "__main__":
    main()
