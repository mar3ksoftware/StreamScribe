#!/usr/bin/env python3
"""Cross-language integration runner for StreamScribe.

Runs every port's adapter (tools/cross-language/ in each sibling repo)
against the shared conformance corpus and then against *each other*:

  1. ENCODE  - each port encodes every corpus row. All ports' bytes must
               equal the frozen corpus hex (and therefore each other),
               the corpus bytes must decode + re-encode identically, and
               short (truncated-optional) forms must decode + re-encode
               to bytes starting with the short form. 
  2. EXCHANGE - each port's encoded bytes are written to
               results/exchange/<port>/<case>.bin.
  3. VERIFY  - each port decodes every other port's .bin files and
               re-encodes them; the re-encoded bytes must be identical.

That last leg is what "tested against each other" buys beyond the per-repo
corpus suites: no port is only ever checked against bytes it (or the
corpus generator) produced itself.

Usage (from the StreamScribe (.NET) repo root, works in fish and bash):

  python3 tools/cross-language/run.py                 # all available ports
  python3 tools/cross-language/run.py --only typescript,python
  python3 tools/cross-language/run.py --require-all   # missing port = failure
  python3 tools/cross-language/run.py --no-verify     # encode leg only
  python3 tools/cross-language/run.py --root ~/P/P    # sibling repos elsewhere
  python3 tools/cross-language/run.py -v              # echo every command

Sibling repos are discovered next to this repo (e.g. ~/P/P/StreamScribe.*
next to ~/P/P/StreamScribe). A port is SKIPPED (not failed) when its repo
or toolchain is missing, unless --require-all is given. Exit code is
nonzero iff any check failed (or a required port was skipped).

Standard library only. Requires python3; each port additionally needs its
own toolchain (bun/node, python3, go, dart, cargo, JDK+maven, dotnet).
"""

from __future__ import annotations

import argparse
import json
import shutil
import subprocess
import sys
from pathlib import Path

SCRIPT_DIR = Path(__file__).resolve().parent
DOTNET_REPO = SCRIPT_DIR.parent.parent
CASES_REL = "tests/StreamScribe.Tests/WireVectors/conformance-corpus.json"


def which_any(commands: list[str]) -> str | None:
    for cmd in commands:
        found = shutil.which(cmd)
        if found:
            return found
    return None


class Port:
    """One port's adapter invocation recipe."""

    def __init__(self, name: str, candidates: list[str]):
        self.name = name
        self.candidates = candidates
        self.repo: Path | None = None
        self.skip_reason: str | None = None
        self.prep_failed: str | None = None

    # -- discovery ------------------------------------------------------
    def discover(self, roots: list[Path]) -> None:
        if self.name == "dotnet":
            self.repo = DOTNET_REPO
            return
        for root in roots:
            for cand in self.candidates:
                path = root / cand
                if path.is_dir():
                    self.repo = path
                    return
        self.skip_reason = (
            "repo not found (looked for "
            + ", ".join(str(r / c) for r in roots for c in self.candidates)
            + ")"
        )

    # -- per-port hooks (overridden) ------------------------------------
    def adapter_missing(self) -> str | None:
        return None

    def prep(self, verbose: bool) -> None:
        return None

    def encode_cmd(self, corpus: Path, out: Path) -> list[str]:
        raise NotImplementedError

    def verify_cmd(self, corpus: Path, exchange: Path, out: Path) -> list[str]:
        raise NotImplementedError

    def runtime(self) -> str | None:
        return shutil.which("python3") or shutil.which("python")


class TypeScriptPort(Port):
    def __init__(self):
        super().__init__("typescript", ["StreamScribe.TypeScript", "streamscribe-ts-repo"])

    def adapter_missing(self):
        return None if (self.repo / "tools/cross-language/adapter.mjs").is_file() else "adapter.mjs missing"

    def prep(self, verbose: bool) -> None:
        assert self.repo is not None
        if (self.repo / "dist/src/index.js").is_file():
            return
        bun = shutil.which("bun")
        if not (self.repo / "node_modules/typescript").exists():
            if bun:
                run(["bun", "install"], cwd=self.repo, verbose=verbose, what="bun install")
            else:
                run(["npm", "install", "--ignore-scripts", "--no-audit", "--no-fund"],
                    cwd=self.repo, verbose=verbose, what="npm install")
        if bun:
            run(["bun", "run", "build"], cwd=self.repo, verbose=verbose, what="bun run build")
        else:
            run(["npm", "run", "build"], cwd=self.repo, verbose=verbose, what="npm run build")

    def _runtime(self) -> str:
        return shutil.which("node") or shutil.which("bun") or "node"

    def encode_cmd(self, corpus: Path, out: Path) -> list[str]:
        assert self.repo is not None
        return [self._runtime(), str(self.repo / "tools/cross-language/adapter.mjs"),
                "encode", str(corpus), str(out)]

    def verify_cmd(self, corpus: Path, exchange: Path, out: Path) -> list[str]:
        assert self.repo is not None
        return [self._runtime(), str(self.repo / "tools/cross-language/adapter.mjs"),
                "verify", str(corpus), str(exchange), str(out)]


class PythonPort(Port):
    def __init__(self):
        super().__init__("python", ["StreamScribe.Python", "streamscribe-py-repo"])

    def adapter_missing(self):
        return None if (self.repo / "tools/cross-language/adapter.py").is_file() else "adapter.py missing"

    def encode_cmd(self, corpus: Path, out: Path) -> list[str]:
        assert self.repo is not None
        return [self.runtime() or "python3",
                str(self.repo / "tools/cross-language/adapter.py"),
                "encode", str(corpus), str(out)]

    def verify_cmd(self, corpus: Path, exchange: Path, out: Path) -> list[str]:
        assert self.repo is not None
        return [self.runtime() or "python3",
                str(self.repo / "tools/cross-language/adapter.py"),
                "verify", str(corpus), str(exchange), str(out)]


class GoPort(Port):
    def __init__(self):
        super().__init__("go", ["StreamScribe.Go", "streamscribe-go-repo"])

    def adapter_missing(self):
        return None if (self.repo / "tools/cross-language/main.go").is_file() else "main.go missing"

    def encode_cmd(self, corpus: Path, out: Path) -> list[str]:
        return ["go", "run", "./tools/cross-language", "encode", str(corpus), str(out)]

    def verify_cmd(self, corpus: Path, exchange: Path, out: Path) -> list[str]:
        return ["go", "run", "./tools/cross-language", "verify", str(corpus), str(exchange), str(out)]


class DartPort(Port):
    def __init__(self):
        super().__init__("dart", ["StreamScribe.Dart", "streamscribe-dart-repo"])

    def adapter_missing(self):
        return None if (self.repo / "tool/cross_language.dart").is_file() else "tool/cross_language.dart missing"

    def prep(self, verbose: bool) -> None:
        assert self.repo is not None
        if not (self.repo / ".dart_tool/package_config.json").is_file():
            run(["dart", "pub", "get"], cwd=self.repo, verbose=verbose, what="dart pub get")

    def encode_cmd(self, corpus: Path, out: Path) -> list[str]:
        return ["dart", "tool/cross_language.dart", "encode", str(corpus), str(out)]

    def verify_cmd(self, corpus: Path, exchange: Path, out: Path) -> list[str]:
        return ["dart", "tool/cross_language.dart", "verify", str(corpus), str(exchange), str(out)]


class RustPort(Port):
    def __init__(self):
        super().__init__("rust", ["StreamScribe.Rust", "streamscribe-rust-repo"])

    def adapter_missing(self):
        return None if (self.repo / "examples/cross_language.rs").is_file() else "examples/cross_language.rs missing"

    def encode_cmd(self, corpus: Path, out: Path) -> list[str]:
        return ["cargo", "run", "-q", "--example", "cross_language", "--",
                "encode", str(corpus), str(out)]

    def verify_cmd(self, corpus: Path, exchange: Path, out: Path) -> list[str]:
        return ["cargo", "run", "-q", "--example", "cross_language", "--",
                "verify", str(corpus), str(exchange), str(out)]


class JavaPort(Port):
    def __init__(self):
        super().__init__("java", ["StreamScribe.Java", "streamscribe-java-repo"])

    def adapter_missing(self):
        rel = "src/test/java/software/mar3ksoftware/streamscribe/CrossLanguageMain.java"
        return None if (self.repo / rel).is_file() else "CrossLanguageMain.java missing"

    def prep(self, verbose: bool) -> None:
        mvn = self._mvn()
        run([mvn, "-q", "test-compile"], cwd=self.repo, verbose=verbose, what="mvn test-compile")

    def _mvn(self) -> str:
        assert self.repo is not None
        wrapper = self.repo / "mvnw"
        return str(wrapper) if wrapper.is_file() else (shutil.which("mvn") or "mvn")

    def _java_cmd(self, *adapter_args: str) -> list[str]:
        return ["java", "-cp", "target/classes:target/test-classes",
                "software.mar3ksoftware.streamscribe.CrossLanguageMain", *adapter_args]

    def encode_cmd(self, corpus: Path, out: Path) -> list[str]:
        return self._java_cmd("encode", str(corpus), str(out))

    def verify_cmd(self, corpus: Path, exchange: Path, out: Path) -> list[str]:
        return self._java_cmd("verify", str(corpus), str(exchange), str(out))


class DotNetPort(Port):
    def __init__(self):
        super().__init__("dotnet", [])

    def adapter_missing(self):
        rel = "tools/cross-language/StreamScribe.CrossLanguage/StreamScribe.CrossLanguage.csproj"
        return None if (DOTNET_REPO / rel).is_file() else "StreamScribe.CrossLanguage project missing"

    def encode_cmd(self, corpus: Path, out: Path) -> list[str]:
        return ["dotnet", "run", "--project",
                "tools/cross-language/StreamScribe.CrossLanguage", "--",
                "encode", str(corpus), str(out)]

    def verify_cmd(self, corpus: Path, exchange: Path, out: Path) -> list[str]:
        return ["dotnet", "run", "--project",
                "tools/cross-language/StreamScribe.CrossLanguage", "--",
                "verify", str(corpus), str(exchange), str(out)]


def all_ports() -> list[Port]:
    return [TypeScriptPort(), PythonPort(), GoPort(), DartPort(),
            RustPort(), JavaPort(), DotNetPort()]


# Toolchain commands whose presence/absence decides SKIP per port.
TOOLCHAINS: dict[str, list[str]] = {
    "typescript": ["node", "bun"],
    "python": ["python3", "python"],
    "go": ["go"],
    "dart": ["dart"],
    "rust": ["cargo"],
    "java": ["java", "mvn"],
    "dotnet": ["dotnet"],
}


# ---------------------------------------------------------------------------
# Command execution
# ---------------------------------------------------------------------------

class CommandFailed(Exception):
    pass


def run(cmd: list[str], cwd: Path | None, verbose: bool, what: str) -> str:
    if verbose:
        print(f"  $ {' '.join(cmd)}" + (f"   (in {cwd})" if cwd else ""), flush=True)
    proc = subprocess.run(cmd, cwd=cwd, capture_output=True, text=True)
    output = (proc.stdout or "") + (proc.stderr or "")
    if proc.returncode != 0:
        tail = output.strip()[-3000:]
        raise CommandFailed(f"{what} failed (exit {proc.returncode}):\n{tail}")
    return output


# ---------------------------------------------------------------------------
# Comparison (pure functions; unit-testable without any toolchain)
# ---------------------------------------------------------------------------

def compare_encode(corpus_cases: list[dict],
                   encode_results: dict[str, dict]) -> list[str]:
    """Every port's hex must equal the frozen corpus hex; decodeOk/shortOk true."""
    failures: list[str] = []
    for case in corpus_cases:
        name = case["name"]
        expected = case.get("hex")
        for port_name, result in sorted(encode_results.items()):
            entries = {e.get("name"): e for e in result.get("cases", [])}
            entry = entries.get(name)
            if entry is None:
                failures.append(f"{name}: {port_name} produced no entry")
                continue
            if entry.get("error"):
                failures.append(f"{name}: {port_name} encode error: {entry['error']}")
            if entry.get("hex") != expected:
                failures.append(
                    f"{name}: {port_name} hex {entry.get('hex')!r} != corpus hex {expected!r}")
            if entry.get("decodeOk") is not True:
                failures.append(f"{name}: {port_name} decodeOk is not true")
            short_ok = entry.get("shortOk")
            if short_ok is not None and short_ok is not True:
                failures.append(f"{name}: {port_name} shortOk is not true")
    return failures


def compare_verify(verify_results: dict[str, dict]) -> list[str]:
    """Every cross-decode entry must be ok with rehex == the source bytes."""
    failures: list[str] = []
    for port_name, result in sorted(verify_results.items()):
        for entry in result.get("results", []):
            label = f"{entry.get('case')}: {port_name} decoding {entry.get('source')}"
            if entry.get("error"):
                failures.append(f"{label}: {entry['error']}")
                continue
            if entry.get("ok") is not True:
                failures.append(f"{label}: ok is not true (rehex={entry.get('rehex')!r})")
    return failures


# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------

def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--root", type=Path, default=None,
                        help="parent directory holding the sibling repos "
                             "(default: parent of this repo)")
    parser.add_argument("--only", default=None,
                        help="comma-separated port names to run "
                             "(typescript,python,go,dart,rust,java,dotnet)")
    parser.add_argument("--results-dir", type=Path, default=None,
                        help="output directory (default: tools/cross-language/results)")
    parser.add_argument("--require-all", action="store_true",
                        help="a skipped port fails the run (final-gate mode)")
    parser.add_argument("--no-verify", action="store_true",
                        help="skip the port-vs-port decode leg")
    parser.add_argument("-v", "--verbose", action="store_true",
                        help="echo every external command")
    args = parser.parse_args(argv)

    roots = [args.root.expanduser().resolve()] if args.root else [DOTNET_REPO.parent]
    results_dir = (args.results_dir or (SCRIPT_DIR / "results")).resolve()
    exchange_dir = results_dir / "exchange"
    results_dir.mkdir(parents=True, exist_ok=True)

    corpus_path = DOTNET_REPO / CASES_REL
    if not corpus_path.is_file():
        print(f"error: canonical corpus not found at {corpus_path}", file=sys.stderr)
        return 2
    corpus = json.loads(corpus_path.read_text(encoding="utf-8"))
    corpus_cases = corpus["cases"]
    print(f"corpus: {corpus_path} ({len(corpus_cases)} cases)")

    wanted = {p.strip() for p in args.only.split(",")} if args.only else None
    ports = [p for p in all_ports() if wanted is None or p.name in wanted]
    if wanted is not None:
        unknown = wanted - {p.name for p in all_ports()}
        if unknown:
            print(f"error: unknown port(s): {', '.join(sorted(unknown))}", file=sys.stderr)
            return 2

    failures: list[str] = []
    skipped: list[str] = []
    active: list[Port] = []

    for port in ports:
        port.discover(roots)
        if port.repo is None:
            skipped.append(f"{port.name}: {port.skip_reason}")
            continue
        toolchain = TOOLCHAINS.get(port.name, [])
        missing = [c for c in toolchain
                   if shutil.which(c) is None and not (port.name == "java" and c == "mvn")]
        # java needs JDK + maven: java binary via PATH (mvnw bundled counts for maven only)
        if port.name == "java":
            has_java = shutil.which("java") is not None
            has_mvn = shutil.which("mvn") is not None or (port.repo / "mvnw").is_file()
            if not has_java or not has_mvn:
                skipped.append(f"{port.name}: needs java and mvn on PATH")
                continue
        elif missing:
            skipped.append(f"{port.name}: toolchain missing ({', '.join(missing)})")
            continue
        adapter_issue = port.adapter_missing()
        if adapter_issue:
            skipped.append(f"{port.name}: {adapter_issue}")
            continue
        active.append(port)

    # prep phase
    ready: list[Port] = []
    for port in active:
        try:
            port.prep(args.verbose)
            ready.append(port)
        except CommandFailed as exc:
            failures.append(f"{port.name} prep: {exc}")
            port.prep_failed = str(exc)

    # encode phase
    encode_results: dict[str, dict] = {}
    for port in ready:
        out = results_dir / f"{port.name}-encode.json"
        try:
            run(port.encode_cmd(corpus_path, out), cwd=port.repo,
                verbose=args.verbose, what=f"{port.name} encode")
            encode_results[port.name] = json.loads(out.read_text(encoding="utf-8"))
            count = len(encode_results[port.name].get("cases", []))
            print(f"encode  {port.name:<11} {count} cases -> {out.name}")
        except (CommandFailed, OSError, json.JSONDecodeError) as exc:
            failures.append(f"{port.name} encode: {exc}")

    encode_failures = compare_encode(corpus_cases, encode_results)
    failures.extend(encode_failures)
    n_ok = len(encode_results)
    print(f"encode leg: {n_ok} port(s), {len(encode_failures)} failure(s)")

    # exchange phase
    if not args.no_verify and encode_results:
        if exchange_dir.exists():
            shutil.rmtree(exchange_dir)
        for port_name, result in encode_results.items():
            dest = exchange_dir / port_name
            dest.mkdir(parents=True, exist_ok=True)
            for entry in result.get("cases", []):
                hex_bytes = entry.get("hex")
                if hex_bytes:
                    (dest / f"{entry['name']}.bin").write_bytes(bytes.fromhex(hex_bytes))

        # verify phase
        verify_results: dict[str, dict] = {}
        for port in ready:
            if port.name not in encode_results:
                continue
            out = results_dir / f"{port.name}-verify.json"
            try:
                run(port.verify_cmd(corpus_path, exchange_dir, out), cwd=port.repo,
                    verbose=args.verbose, what=f"{port.name} verify")
                verify_results[port.name] = json.loads(out.read_text(encoding="utf-8"))
                count = len(verify_results[port.name].get("results", []))
                print(f"verify  {port.name:<11} {count} cross-decodes -> {out.name}")
            except (CommandFailed, OSError, json.JSONDecodeError) as exc:
                failures.append(f"{port.name} verify: {exc}")

        verify_failures = compare_verify(verify_results)
        failures.extend(verify_failures)
        total = sum(len(r.get("results", [])) for r in verify_results.values())
        print(f"verify leg: {total} cross-decodes, {len(verify_failures)} failure(s)")

    for line in skipped:
        print(f"SKIP  {line}")
    if args.require_all:
        for line in skipped:
            failures.append(f"required port skipped: {line}")

    if failures:
        print(f"\nFAIL ({len(failures)} failure(s)):")
        for failure in failures[:200]:
            print(f"  - {failure}")
        if len(failures) > 200:
            print(f"  ... and {len(failures) - 200} more")
        return 1

    print("\nPASS: all ports agree byte-for-byte, and every port decoded "
          "every other port's bytes."
          if not args.no_verify else
          "\nPASS: all ports encode byte-identically (verify leg skipped).")
    if skipped and not args.require_all:
        print("note: some ports were skipped (missing repo/toolchain); "
              "use --require-all for the full gate.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
