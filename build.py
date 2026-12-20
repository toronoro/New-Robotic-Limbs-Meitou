"""Build the adapter and its empty dependency header, then exercise synthetic data only."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parent
DISTRIBUTION = "meitou-0370-20261219/distribution.json"
PIN = "f7c1465684e1cfcc363aa83c8036a2aee6c9aa9a2e195e0558f0e002304626ed"
LIBS = ("Meitou.Core.dll", "Meitou.Data.dll", "Meitou.Simulation.dll", "MeitouClient.dll", "0Harmony.dll")
NAME = "NewRoboticLimbsMeitou"
MODULE = "ScarletDustAnimationLinks"


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


# Only the reviewed Windows release. A public checkout does not require the maintainer’s workspace.
CLIENT_FILES = {
    "Meitou.Core.dll": "869f5bd09090248b8aae5ad84ae3eef77203cf6755f56af551238f5c409ef98e",
    "Meitou.Data.dll": "ab33fa04e2baea798a0590e8a6ec71aa586f2db3fcd1df5a0b746ad248343c64",
    "Meitou.Simulation.dll": "b219cde629b503f13b5fdfb9615ecff87d840b19d4423b991ebae7a794879286",
    "MeitouClient.dll": "896939068f82a0db9d4d753102247e5f028f1b3131a33ff414f6a861214615cf",
    "0Harmony.dll": "8c91fca602d5d5b98bb6002b5092fcd6cd0a64dc5e91f267fec58bc6c9d2ba88",
    "MeitouClient.deps.json": "9bdf3398337c600e0e9187d7ef0446bf41eec4abc04846fde3747b1204e86e26"
}


def environment(sdk, client):
    if sdk is not None and client is not None:
        return sdk.resolve(strict=True), client.resolve(strict=True), ROOT, None
    if sdk is not None or client is not None or ROOT.parent.name != NAME or ROOT.name != "repo":
        raise RuntimeError("Specify both --sdk and --client for a public checkout")
    sys.path.insert(0, str(ROOT.parents[2]))
    from workspace import Workspace, checked, relative

    workspace = Workspace()
    if relative(workspace.roots["projects"], NAME + "/repo") != ROOT:
        raise RuntimeError("Unexpected build root")
    if workspace.config["sdk"]["version"] != "11.0.100":
        raise RuntimeError("Recheck the compiler before changing SDK")
    client = relative(workspace.meitou, "versions/0.37.0")
    pins = json.loads(checked(workspace.roots["evidence"], DISTRIBUTION, PIN).read_bytes())
    for name, expected in CLIENT_FILES.items():
        if expected != pins[name]:
            raise RuntimeError("Distribution mismatch: " + name)
        checked(client, name, expected)
    return workspace.sdk(), client, relative(ROOT.parent, "build"), PIN


def main():
    if not sys.flags.isolated:
        raise RuntimeError("Run with python -I -B")
    parser = argparse.ArgumentParser()
    parser.add_argument("number", type=int, choices=range(1, 10000), metavar="BUILD_NUMBER")
    parser.add_argument("--sdk", type=Path, help="Trusted .NET SDK root containing dotnet.exe")
    parser.add_argument("--client", type=Path, help="Trusted, complete MeitouClient v0.37.0 win-x64 directory")
    args = parser.parse_args()
    sdk, client, output, distribution = environment(args.sdk, args.client)
    compiler = sdk / "sdk/11.0.100"
    refs = sdk / "packs/Microsoft.NETCore.App.Ref/11.0.0/ref/net11.0"
    if not refs.is_dir() or not (compiler / "Roslyn/bincore/csc.dll").is_file():
        raise RuntimeError("Expected .NET SDK 11.0.100 for Windows")
    if any(digest(client / name) != pin for name, pin in CLIENT_FILES.items()):
        raise RuntimeError("Expected the pinned MeitouClient v0.37.0 binaries")
    libraries = [client / lib for lib in LIBS]
    deps = client / "MeitouClient.deps.json"
    build = output / f"dev-{args.number:04d}"
    build.mkdir()
    temp = build / "tmp"
    temp.mkdir()
    env = {k: v for k, v in os.environ.items() if k.upper() in {"SYSTEMROOT", "WINDIR", "SYSTEMDRIVE", "PROCESSOR_ARCHITECTURE"}}
    env.update(TMP=str(temp), TEMP=str(temp), DOTNET_MULTILEVEL_LOOKUP="0", DOTNET_NOLOGO="1", DOTNET_CLI_TELEMETRY_OPTOUT="1")
    dot = sdk / "dotnet.exe"
    opts = ["-nologo", "-nostdlib+", "-nullable:enable", "-langversion:preview", "-deterministic+", "-optimize+", "-warnaserror+"]
    opts += [f'-r:"{path}"' for path in [*sorted(refs.glob("*.dll")), *libraries]]
    sources = [ROOT / "src" / name for name in ("Integration.cs", "MotionLinks.cs")]
    check = ROOT / "checks/Offline.cs"
    manifest = ROOT / "src/meitou.json"
    inputs = {str(f.relative_to(ROOT)): digest(f) for f in [*sources, check, manifest, ROOT / "build.py"]}

    def run(*cmd):
        subprocess.run([dot, *cmd], cwd=build, env=env, timeout=75, check=True)

    def compile_code(target, kind, extra):
        response = build / (target + ".rsp")
        lines = [*opts, "-target:" + kind, "-out:" + target + ".dll", *extra]
        with response.open("x", encoding="utf-8-sig") as out:
            out.write("\n".join(lines) + "\n")
        run(compiler / "Roslyn/bincore/csc.dll", "-noconfig", "@" + response.name)

    compile_code(NAME, "library", [f'"{p}"' for p in sources])
    compile_code("Offline", "exe", [f"-r:{NAME}.dll", f'"{check}"'])
    run("exec", "--depsfile", deps, "--runtimeconfig", compiler / "dotnet.runtimeconfig.json",
        "--additionalprobingpath", client, build / "Offline.dll", manifest)
    if inputs != {key: digest(ROOT / key) for key in inputs}:
        raise RuntimeError("Source changed during build")
    receipt = dict(scope="synthetic records only", engine="0.37.0", sdk="11.0.100", source=inputs,
                   distribution=distribution, dll=digest(build / (NAME + ".dll")), checks=digest(build / "Offline.dll"),
                   module=digest(build / (MODULE + ".mod")), dependency="ScarletDustArchive.mod")
    package = build / MODULE
    package.mkdir()
    for src in (build / (NAME + ".dll"), build / (MODULE + ".mod"), manifest):
        with (package / src.name).open("xb") as f:
            f.write(src.read_bytes())
    if {p.name: digest(p) for p in package.iterdir()} != {
        NAME + ".dll": receipt["dll"], MODULE + ".mod": receipt["module"],
        "meitou.json": inputs[str(manifest.relative_to(ROOT))],
    }:
        raise RuntimeError("Candidate files differ from the checked outputs")
    with (build / "verified.json").open("x", encoding="utf-8") as f:
        json.dump(receipt, f, indent=2)
    print(receipt["dll"])


if __name__ == "__main__":
    main()
