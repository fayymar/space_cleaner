#!/usr/bin/env python3
"""
Unity-free compile check for SPACE CLEANER.

Compiles the project's assemblies (Core, Runtime, Editor, EditMode/PlayMode tests) with the
Roslyn compiler shipped inside the Unity Editor, against the Editor's own managed assemblies
(UnityEngine / UnityEditor modules, .NET Standard 2.1 reference) and the source code of the
packages the project uses (Input System, Test Framework). It needs no Unity licence and does
not start the Editor.

It is NOT a substitute for opening the project in Unity: it does not run Unity's script
compilation pipeline, asset import, IL post-processing or tests. It catches API/typing errors
(wrong member names, missing usings, wrong argument types) early.

Inputs come from an unpacked Unity Editor, e.g. the official GameCI image:
    docker create --name ue unityci/editor:ubuntu-6000.3.30f1-windows-mono-4
    docker cp ue:/opt/unity/Editor/Data ./EditorData            # or only the needed sub-folders

Usage:
    python3 Tools/UnityCompileCheck/unity_compile_check.py \
        --editor-data /path/to/Editor/Data \
        --inputsystem /path/to/com.unity.inputsystem/package \
        --out /tmp/compile-check
Exit code 0 when every assembly compiles without errors.
"""
import argparse
import json
import os
import subprocess
import sys

UNITY_VERSION = (6000, 3, 30)

# Script define symbols Unity sets for an Editor targeting Windows x64 (Mono backend,
# .NET Standard 2.1, Input System package active). Version symbols are generated below.
BASE_DEFINES = [
    "UNITY_6000_3_30", "UNITY_6000_3", "UNITY_6000",
    "PLATFORM_STANDALONE_WIN", "PLATFORM_STANDALONE", "UNITY_STANDALONE_WIN", "UNITY_STANDALONE",
    "ENABLE_MONO", "NET_STANDARD_2_1", "NET_STANDARD", "NETSTANDARD2_1", "NETSTANDARD",
    "ENABLE_INPUT_SYSTEM", "DEBUG", "TRACE", "UNITY_ASSERTIONS", "ENABLE_PROFILER",
    "CSHARP_7_3_OR_NEWER", "UNITY_INCLUDE_TESTS", "UNITY_TESTS_FRAMEWORK",
]
EDITOR_DEFINES = ["UNITY_EDITOR", "UNITY_EDITOR_64", "UNITY_EDITOR_LINUX"]

# Version defines of Unity.InputSystem.asmdef that apply to Unity 6000.3.30 and the modules in
# Packages/manifest.json. UNITY_INPUT_SYSTEM_ENABLE_UI is deliberately left out: it needs the
# uGUI sources, and the UI integration is not used by the game in M1.
INPUTSYSTEM_DEFINES = [
    "UNITY_INPUT_SYSTEM_ENABLE_PHYSICS",
    "UNITY_INPUT_SYSTEM_PLATFORM_SCROLL_DELTA",
    "UNITY_INPUT_SYSTEM_INPUT_MODULE_SCROLL_DELTA",
    "UNITY_INPUT_SYSTEM_INPUT_MODULE_NAVIGATION_DEVICE_TYPE",
    "UNITY_INPUT_SYSTEM_SENDPOINTERHOVERTOPARENT",
    "UNITY_INPUT_SYSTEM_PLATFORM_POLLING_FREQUENCY",
]

NOWARN = "0169,0649,0414,0618,0612,1701,1702,1705,0219,0162,0168,0067,0108,0109,0114,0429,0436,8321,8618,8632,8669"


def version_defines():
    out = []
    for year in range(2017, 2024):
        for minor in range(1, 5):
            out.append(f"UNITY_{year}_{minor}_OR_NEWER")
    out.append("UNITY_5_3_OR_NEWER")
    out.append("UNITY_5_6_OR_NEWER")
    for minor in range(0, UNITY_VERSION[1] + 1):
        out.append(f"UNITY_6000_{minor}_OR_NEWER")
    return out


def sources_for_asmdef(asmdef_path):
    """All .cs files under the asmdef's folder, excluding sub-folders that own another asmdef."""
    root = os.path.dirname(asmdef_path)
    files = []
    for dirpath, dirnames, filenames in os.walk(root):
        if dirpath != root and any(f.endswith(".asmdef") for f in filenames):
            dirnames[:] = []
            continue
        dirnames[:] = [d for d in dirnames if not d.endswith("~") and not d.startswith(".")]
        files += [os.path.join(dirpath, f) for f in filenames if f.endswith(".cs")]
    return sorted(files)


class Compiler:
    def __init__(self, editor_data, out_dir):
        self.data = editor_data
        self.out = out_dir
        os.makedirs(out_dir, exist_ok=True)
        dotnet = os.path.join(editor_data, "NetCoreRuntime", "dotnet")
        csc = os.path.join(editor_data, "DotNetSdkRoslyn", "csc.dll")
        if not (os.path.exists(dotnet) and os.path.exists(csc)):
            sys.exit("Unity Roslyn compiler not found under " + editor_data)
        self.csc = [dotnet, csc]
        ns = os.path.join(editor_data, "NetStandard")
        self.framework = [os.path.join(ns, "ref", "2.1.0", "netstandard.dll")]
        for sub in ("netfx", "netstandard"):
            d = os.path.join(ns, "compat", "2.1.0", "shims", sub)
            if os.path.isdir(d):
                self.framework += [os.path.join(d, f) for f in sorted(os.listdir(d)) if f.endswith(".dll")]
        managed = os.path.join(editor_data, "Managed", "UnityEngine")
        all_dlls = sorted(f for f in os.listdir(managed) if f.endswith(".dll"))
        self.engine_refs = [os.path.join(managed, f) for f in all_dlls
                            if f.startswith("UnityEngine.") and f != "UnityEngine.dll"]
        self.editor_refs = self.engine_refs + [os.path.join(managed, f) for f in all_dlls
                                               if f.startswith("UnityEditor.") and f != "UnityEditor.dll"]
        self.results = []

    def compile(self, name, sources, refs, defines, editor, unsafe=False, label=None):
        out_dll = os.path.join(self.out, name + ".dll")
        rsp = os.path.join(self.out, name + ".rsp")
        args = ["-nologo", "-target:library", "-nostdlib", "-noconfig", "-langversion:9.0",
                "-deterministic", "-optimize-", "-debug-", "-warn:4", "-nowarn:" + NOWARN,
                "-out:" + out_dll]
        if unsafe:
            args.append("-unsafe")
        defs = BASE_DEFINES + version_defines() + (EDITOR_DEFINES if editor else []) + defines
        args.append("-define:" + ";".join(defs))
        for r in self.framework + (self.editor_refs if editor else self.engine_refs) + refs:
            args.append("-r:" + r)
        args += sources
        with open(rsp, "w") as fh:
            fh.write("\n".join('"' + a + '"' if " " in a else a for a in args))
        proc = subprocess.run(self.csc + ["@" + rsp], capture_output=True, text=True)
        output = (proc.stdout + proc.stderr).strip()
        errors = [l for l in output.splitlines() if ": error " in l]
        warnings = [l for l in output.splitlines() if ": warning " in l]
        ok = proc.returncode == 0 and not errors
        self.results.append((label or name, ok, len(sources), len(errors), len(warnings)))
        status = "OK " if ok else "FAIL"
        print(f"[{status}] {label or name}: {len(sources)} files, {len(errors)} errors, {len(warnings)} warnings")
        for line in errors[:60]:
            print("    " + line)
        for line in warnings[:20]:
            print("    " + line)
        return out_dll if ok else None


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--editor-data", required=True, help="Unity Editor/Data folder (6000.3.30f1)")
    ap.add_argument("--inputsystem", required=True, help="com.unity.inputsystem package folder (1.20.1)")
    ap.add_argument("--test-framework", help="com.unity.test-framework package folder (default: Editor/Data/Resources/PackageManager/BuiltInPackages)")
    ap.add_argument("--nunit", help="Unity's nunit.framework.dll (default: from com.unity.ext.nunit in BuiltInPackages)")
    ap.add_argument("--project", default=os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..")))
    ap.add_argument("--out", required=True)
    a = ap.parse_args()

    builtin = os.path.join(a.editor_data, "Resources", "PackageManager", "BuiltInPackages")
    test_framework = a.test_framework or os.path.join(builtin, "com.unity.test-framework")
    nunit = a.nunit or os.path.join(builtin, "com.unity.ext.nunit", "net40", "unity-custom", "nunit.framework.dll")
    proj = os.path.join(a.project, "Assets", "SpaceCleaner")
    c = Compiler(a.editor_data, a.out)
    ok = True

    def asm(path):
        return os.path.join(proj, path)

    # ---- packages (Editor variant)
    inputsys_src = sources_for_asmdef(os.path.join(a.inputsystem, "InputSystem", "Unity.InputSystem.asmdef"))
    inputsys = c.compile("Unity.InputSystem", inputsys_src, [], INPUTSYSTEM_DEFINES, editor=True, unsafe=True,
                         label="Unity.InputSystem 1.20.1 (package, editor)")
    testrunner = c.compile("UnityEngine.TestRunner",
                           sources_for_asmdef(os.path.join(test_framework, "UnityEngine.TestRunner", "UnityEngine.TestRunner.asmdef")),
                           [nunit], [], editor=True, label="UnityEngine.TestRunner 1.6.0 (package, editor)")
    if not (inputsys and testrunner):
        print("Package compilation failed; cannot check project assemblies.")
        return 2
    inputsys_tf = c.compile("Unity.InputSystem.TestFramework",
                            sources_for_asmdef(os.path.join(a.inputsystem, "Tests", "TestFixture", "Unity.InputSystem.TestFramework.asmdef")),
                            [inputsys, testrunner, nunit], INPUTSYSTEM_DEFINES, editor=True, unsafe=True,
                            label="Unity.InputSystem.TestFramework (package, editor)")

    # ---- project, Editor variant (what the Unity Editor compiles)
    core = c.compile("SpaceCleaner.Core", sources_for_asmdef(asm("Scripts/Core/SpaceCleaner.Core.asmdef")), [], [], editor=True)
    runtime = core and c.compile("SpaceCleaner.Runtime", sources_for_asmdef(asm("Scripts/Runtime/SpaceCleaner.Runtime.asmdef")),
                                 [core, inputsys], [], editor=True)
    editor = runtime and c.compile("SpaceCleaner.Editor", sources_for_asmdef(asm("Scripts/Editor/SpaceCleaner.Editor.asmdef")),
                                   [core, runtime], [], editor=True)
    editmode = editor and c.compile("SpaceCleaner.Tests.EditMode", sources_for_asmdef(asm("Tests/EditMode/SpaceCleaner.Tests.EditMode.asmdef")),
                                    [core, runtime, editor, testrunner, nunit], [], editor=True)
    playmode = runtime and inputsys_tf and c.compile(
        "SpaceCleaner.Tests.PlayMode", sources_for_asmdef(asm("Tests/PlayMode/SpaceCleaner.Tests.PlayMode.asmdef")),
        [core, runtime, inputsys, inputsys_tf, testrunner, nunit], [], editor=True)
    ok &= all([core, runtime, editor, editmode, playmode])

    # ---- player variant (Windows build): no UnityEditor references allowed in runtime code
    player_dir = os.path.join(a.out, "player")
    p = Compiler(a.editor_data, player_dir)
    p_inputsys = p.compile("Unity.InputSystem", inputsys_src, [], INPUTSYSTEM_DEFINES, editor=False, unsafe=True,
                           label="Unity.InputSystem (player)")
    p_core = p.compile("SpaceCleaner.Core", sources_for_asmdef(asm("Scripts/Core/SpaceCleaner.Core.asmdef")), [], [], editor=False,
                       label="SpaceCleaner.Core (player)")
    p_runtime = p_core and p_inputsys and p.compile(
        "SpaceCleaner.Runtime", sources_for_asmdef(asm("Scripts/Runtime/SpaceCleaner.Runtime.asmdef")),
        [p_core, p_inputsys], [], editor=False, label="SpaceCleaner.Runtime (player)")
    ok &= bool(p_runtime)

    print()
    print("Summary:")
    for label, good, files, errs, warns in c.results + p.results:
        print(f"  {'OK  ' if good else 'FAIL'} {label:55s} files={files:4d} errors={errs} warnings={warns}")
    print("RESULT:", "PASS" if ok else "FAIL")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
