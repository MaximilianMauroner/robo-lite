#!/usr/bin/env python3
"""Run the same situations against several releases and compare them (WSL on a Windows PC with WHPX).

  python3 tests/evals/run.py                          # v0.0.4, v0.0.5 and HEAD
  python3 tests/evals/run.py v0.0.5 HEAD --only reopen,20-s-pause --repeat 5

Everything lives in %TEMP%\\robolite-evals. An installed Robo-Lite is not touched. Each version needs
about 6 GB there and about 10 minutes. Emulators share one name, so nothing runs in parallel.
"""
import argparse, json, pathlib, shutil, subprocess, sys, time

REPO = pathlib.Path(__file__).resolve().parents[2]
CSC = "/mnt/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
LIBS = "Drawing Windows.Forms IO.Compression IO.Compression.FileSystem Web.Extensions".split()
LOCAL = "Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);"


def windows(path):
    return subprocess.check_output(["wslpath", "-w", str(path)], text=True).strip()


def work_folder():
    temp = subprocess.check_output(["cmd.exe", "/c", "echo %TEMP%"], text=True, cwd="/mnt/c").strip()
    return pathlib.Path(subprocess.check_output(["wslpath", temp], text=True).strip()) / "robolite-evals"


class Version:
    def __init__(self, ref, work):
        self.ref = ref
        self.commit = subprocess.check_output(["git", "rev-parse", "--short", ref + "^{commit}"], cwd=REPO, text=True).strip()
        self.src, self.data, self.log = work / "src" / self.commit, work / "data" / self.commit, work / "log" / self.commit
        self.exe, self.left, self.rows = self.src / "Eval.exe", None, []

    def build(self):
        shutil.rmtree(self.src, ignore_errors=True)
        self.src.mkdir(parents=True)
        self.log.mkdir(parents=True, exist_ok=True)
        archive = subprocess.Popen(["git", "archive", self.commit], cwd=REPO, stdout=subprocess.PIPE)
        subprocess.run(["tar", "x", "-C", self.src], stdin=archive.stdout, check=True)
        bootstrap = self.src / "Bootstrap.cs"
        text = bootstrap.read_text("utf-8-sig")
        assert text.count(LOCAL) == 1, "cannot isolate " + self.ref
        bootstrap.write_text(text.replace(LOCAL, 'Environment.GetEnvironmentVariable("ROBOLITE_EVAL");'), "utf-8")
        shutil.copy(REPO / "tests/evals/Eval.cs", self.src / "Eval.cs")
        subprocess.run([CSC, "/nologo", "/codepage:65001", "/platform:x64", "/optimize+", "/main:Eval", "/out:Eval.exe",
                        "/r:Microsoft.CSharp.dll", *["/r:System.%s.dll" % x for x in LIBS],
                        *[p.name for p in self.src.glob("*.cs")]], cwd=self.src, check=True)

    def start(self, data, log, *args):
        return subprocess.Popen([self.exe, windows(data), windows(log), *args], cwd="/mnt/c",
                                stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

    def stop(self, data):
        subprocess.run(["taskkill.exe", "/f", "/im", "Eval.exe"], capture_output=True, cwd="/mnt/c", timeout=60)
        if data.exists():
            self.start(data, self.log / "stop", "stop").wait(60)

    def run(self, name, *args, data=None, limit=240):
        data = data or self.data
        data.mkdir(parents=True, exist_ok=True)
        log = self.log / ("%02d-%s.txt" % (len(list(self.log.glob("*.txt"))), name.replace(" ", "-")))
        log.touch()
        start = time.time()
        process = self.start(data, log, *args)
        while time.time() < start + limit:
            time.sleep(0.2)
            output = log.read_text("utf-8")
            if output.endswith("BROKEN\n") or output.endswith("BROKEN\r\n"):
                break
            if output.rstrip().rsplit("\n", 1)[-1].startswith("RESULT ") and output.endswith("\n"):
                break
            if not output and time.time() > start + 15:  # WSL sometimes fails to start Windows programs
                process.kill()
                start, process = time.time(), self.start(data, log, *args)
        hung = time.time() >= start + limit
        if hung:
            self.stop(data)
        process.kill()
        if not hung and "RESULT " not in output:
            sys.exit("The harness itself failed in '%s':\n%s" % (name, output[-1500:]))
        result = json.loads(output.rsplit("RESULT ", 1)[1]) if not hung else {}
        result.update(hung=hung, seconds=result.get("seconds", round(time.time() - start, 1)))
        # A note in Android's memory: only the session saved by the previous run knows its text.
        result["kept"] = bool(self.left) and result.get("found") == self.left
        self.left = result.get("left") or self.left  # without a new note the old one must survive
        return result

    def add(self, scenario, passed, seconds, note, raw):
        self.rows.append(dict(version=self.ref, commit=self.commit, scenario=scenario, passed=bool(passed),
                              seconds=seconds, note=note, raw=raw))
        print("%-8s %-24s %-4s %6s  %s" % (self.ref, scenario, "ok" if passed else "FAIL", seconds, note), flush=True)

    def open(self, name, fault=None, **options):
        return self.run(name, "open", *([fault] if fault else []), **options)

    def opened(self, scenario, result, *armed):
        """Pass: the app itself is visible, one click closes it and the previous session was resumed."""
        app = result.get("app", -1)
        fired = result["hung"] or all(r.get("armed") for r in armed)
        if fired and result["kept"] and armed and armed[0] is not result:
            fired = result.get("fired")  # reported by the script inside Android
        if "harness" in result or not fired:
            sys.exit("The fault for '%s' did not work, so the result would mean nothing: %s" % (scenario, result))
        problem = ("hung" if result["hung"] else "Android was still running" if result.get("left running") else result.get("message") or ("empty window" if app < 0 else
                   "opened again after closing" if result.get("reopened") else "" if result["kept"] else "restarted Android"))
        self.add(scenario, not problem, app if app > 0 else None, problem[:90], result)


def files(folder):
    # The lock is only an empty marker.
    return [p for p in folder.rglob("*") if p.is_file() and p.suffix != ".lock"] if folder.exists() else []


def evaluate(v, wanted, repeat, work):
    has = lambda name: not wanted or name in wanted
    if has("setup"):
        v.stop(v.data)
        shutil.rmtree(v.data, ignore_errors=True)
        cancelled = v.run("setup-cancel", "setup", "4")
        time.sleep(2)
        # Small tools that were already complete may stay, the next setup uses them. Android itself may not.
        left = files(v.data)
        android = [p for p in left if {"avd", "system-images", "emulator"} & set(p.relative_to(v.data).parts)]
        size = sum(p.stat().st_size for p in left) / 1e6
        cancelled["files"] = [str(p.relative_to(v.data)) for p in left][:40]
        v.add("cancel setup", not android and size < 100 and cancelled.get("cancelled") and not cancelled["hung"], cancelled["seconds"], "%.0f MB of finished tools kept%s" % (size, ", unfinished Android left behind" if android else ""), cancelled)
        r = v.run("setup", "setup", limit=500)
        v.add("first setup", r.get("ready") and not r["hung"], r["seconds"],
              "longest standstill %s s %s" % (r.get("quiet"), "" if r.get("ready") else r.get("message", "")), r)
    if not files(v.data):
        sys.exit("No profile for %s, run the scenario 'setup' first." % v.ref)
    v.open("first")  # remembers which Android is running, and saves a session
    if has("reopen"):
        for _ in range(repeat + 2):
            v.opened("reopen", v.open("reopen"))
    for scenario, fault in (("slow display", "slow-display"), ("20 s pause", "pause")):
        for _ in range(repeat if has(scenario.replace(" ", "-")) else 0):
            armed = v.open(scenario + " arm", fault)
            time.sleep(4)
            v.opened(scenario, v.open(scenario), armed)
    for scenario, fault in (("drop at start", "drop:300"), ("drop while open", "drop:2500")):
        for _ in range(repeat if has("drop") else 0):
            r = v.open(scenario, fault)
            v.opened(scenario, r, r)
            v.opened("reopen after drop", v.open("after drop"))
    for _ in range(repeat if has("drop") else 0):
        r = v.open("close during drop", "drop-close:2500")
        if not r.get("armed") and not r["hung"]:
            sys.exit("The connection was not dropped.")
        v.add("close during drop", not (r["hung"] or r.get("reopened") or r.get("message")) and "closing" in r, round(r.get("closed", 0) - r.get("closing", 0), 1),
              "hung" if r["hung"] else "opened again after closing" if r.get("reopened") else r.get("message", "")[:90], r)
        v.opened("reopen after that", v.open("after close"))
    for _ in range(repeat if has("cancel") else 0):
        r = v.open("cancel", "cancel:900")
        if (r["hung"] or r.get("window", 0) > 0 or r.get("message")) and v.ref != "v0.0.4":
            v.add("cancel, then reopen", False, None, "hung" if r["hung"] else r.get("message") or "opened although cancelled", r)
            continue
        v.opened("cancel, then reopen", v.open("reopen after cancel"))
    if has("quit"):
        r = v.open("quit", "quit")
        v.add("app closed in Android", r.get("closes itself") and not r.get("message") and r["kept"], None,
              r.get("message") or ("" if r.get("closes itself") else "empty window stays"), r)
    if has("missing"):
        v.open("uninstall", "uninstall")
        r = v.open("missing app")
        v.add("app missing", "Fehler 55" in (r.get("message") or "") and r["window"] < 0, r.get("message after"),
              (r.get("message") or "empty window").replace("\r", "").replace("\n", " ")[:90], r)


def update(old, versions, work):
    """Every version opens the very same 0.0.4 profile, which is restored in place in between."""
    data, saved = work / "data" / "update", work / "data" / "update-saved"
    if not saved.exists():
        shutil.rmtree(data, ignore_errors=True)
        if not old.run("update-setup", "setup", data=data, limit=500).get("ready"):
            sys.exit("Setup of %s failed." % old.ref)
        old.open("update-first", data=data)
        old.stop(data)
        (work / "update-note").write_text(old.left)
        copy(data, saved)
    old.left = (work / "update-note").read_text()
    for v in versions:
        old.stop(data)
        copy(saved, data)
        v.left = old.left
        v.opened("open 0.0.4 profile", v.open("update", data=data))
        v.opened("0.0.4 profile, 2nd open", v.open("update-second", data=data))


def copy(source, target):
    # Android's memory image changes without a new size or date, so copy "same" files, too (/IS /IT).
    code = subprocess.run(["robocopy.exe", windows(source), windows(target.parent) + "\\" + target.name, "/MIR", "/IS", "/IT", "/MT:8",
                           "/NFL", "/NDL", "/NJH", "/NJS", "/NP"], cwd="/mnt/c", stdout=subprocess.DEVNULL).returncode
    assert code < 8, "robocopy failed: %d" % code


def table(rows, versions):
    cells = {}
    for row in rows:
        cells.setdefault(row["scenario"], {}).setdefault(row["version"], []).append(row)
    print("\n%-26s" % "" + "".join("%-20s" % v for v in versions))
    for scenario, by in cells.items():
        line = "%-26s" % scenario
        for v in versions:
            runs = by.get(v, [])
            times = sorted(r["seconds"] for r in runs if r["seconds"])
            line += "%-20s" % ("-" if not runs else "%d/%d%s" % (sum(r["passed"] for r in runs), len(runs),
                               "  %.1f s" % times[len(times) // 2] if times else ""))
        print(line)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("versions", nargs="*", default=["v0.0.4", "v0.0.5", "HEAD"])
    parser.add_argument("--only", default="", help="setup,reopen,slow-display,20-s-pause,drop,cancel,quit,missing,update")
    parser.add_argument("--repeat", type=int, default=3)
    options = parser.parse_args()
    work, wanted = work_folder(), set(filter(None, options.only.split(",")))
    unknown = wanted - set("setup reopen slow-display 20-s-pause drop cancel quit missing update".split())
    if unknown:
        sys.exit("Unknown scenario: " + ", ".join(unknown))
    versions = [Version(ref, work) for ref in options.versions]
    for v in versions:
        v.build()
    output = work / ("results-%s.json" % time.strftime("%Y%m%d-%H%M%S"))
    def save():
        output.write_text(json.dumps([r for v in versions for r in v.rows], indent=1, ensure_ascii=False), "utf-8")
    for v in versions:
        try:
            if wanted != {"update"}:
                evaluate(v, wanted, options.repeat, work)
        finally:
            v.stop(v.data)
            save()
    if (not wanted or "update" in wanted) and len(versions) > 1 and versions[0].ref == "v0.0.4":
        update(versions[0], versions[1:], work)
    save()
    table([r for v in versions for r in v.rows], options.versions)
    print("\n" + str(output))
    # The newest version decides. Older ones are only there for comparison.
    sys.exit(not all(r["passed"] for r in versions[-1].rows))


if __name__ == "__main__":
    main()
