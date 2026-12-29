#!/usr/bin/env python3
"""Run the same situations against several releases and compare them (WSL on a Windows PC with WHPX).

  python3 tests/evals/run.py                          # v0.0.4, v0.0.5 and HEAD
  python3 tests/evals/run.py v0.0.5 HEAD --only reopen,pause --repeat 5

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
        self.exe, self.boot, self.rows = self.src / "Eval.exe", None, []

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
            subprocess.run(["taskkill.exe", "/f", "/im", "Eval.exe"], capture_output=True, cwd="/mnt/c", timeout=60)
            self.start(data, log.with_suffix(".stop"), "stop").wait(60)
        process.kill()
        if not hung and "RESULT " not in output:
            sys.exit("The harness itself failed in '%s':\n%s" % (name, output[-1500:]))
        result = json.loads(output.rsplit("RESULT ", 1)[1]) if not hung else {}
        result.update(hung=hung, seconds=result.get("seconds", round(time.time() - start, 1)))
        boot = result.get("boot")
        result["kept"], self.boot = bool(boot) and boot == self.boot, boot or self.boot
        return result

    def add(self, scenario, passed, seconds, note, raw):
        self.rows.append(dict(version=self.ref, commit=self.commit, scenario=scenario, passed=bool(passed),
                              seconds=seconds, note=note, raw=raw))
        print("%-8s %-24s %-4s %6s  %s" % (self.ref, scenario, "ok" if passed else "FAIL", seconds, note), flush=True)

    def open(self, name, fault=None, **options):
        return self.run(name, "open", *([fault] if fault else []), **options)

    def opened(self, scenario, result, need_session=True):
        """Pass: the app itself is visible, nothing hung and, where it matters, the session survived."""
        app = result.get("app", -1)
        note = ("hung" if result["hung"] else result.get("message") or
                ("empty window" if app < 0 else "" if result["kept"] else "restarted Android"))
        note = result.get("harness", note)
        self.add(scenario, app > 0 and not result["hung"] and not result.get("message") and (result["kept"] or not need_session),
                 app if app > 0 else None, note.replace("\r", "").replace("\n", " ")[:90], result)


def files(folder):
    # The lock is only an empty marker.
    return [p for p in folder.rglob("*") if p.is_file() and p.suffix != ".lock"] if folder.exists() else []


def evaluate(v, wanted, repeat, work):
    has = lambda name: not wanted or name in wanted
    if has("setup"):
        shutil.rmtree(v.data, ignore_errors=True)
        cancelled = v.run("setup-cancel", "setup", "4")
        time.sleep(2)
        left = sum(p.stat().st_size for p in files(v.data)) / 1e6
        cancelled["files"] = [str(p.relative_to(v.data)) for p in files(v.data)][:20]
        v.add("cancel setup", left < 1 and not cancelled["hung"], cancelled["seconds"], "%.0f MB left behind" % left, cancelled)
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
            r = v.open(scenario)
            if not armed.get("armed"):
                r["harness"] = "fault was not armed"
            v.opened(scenario, r)
    for scenario, ms in (("drop at start", 300), ("drop while open", 2500)):
        for _ in range(repeat if has("drop") else 0):
            v.opened(scenario, v.open(scenario, "drop:%d" % ms))
            v.open("after drop")
    for _ in range(repeat if has("cancel") else 0):
        v.open("cancel", "cancel:900")
        v.opened("cancel, then reopen", v.open("reopen after cancel"))
    if has("quit"):
        r = v.open("quit", "quit")
        v.add("app closed in Android", r.get("closes itself"), None, "" if r.get("closes itself") else "empty window stays", r)
    if has("missing"):
        v.open("uninstall", "uninstall")
        r = v.open("missing app")
        v.add("app missing", r.get("message") and r["window"] < 0, r.get("message after"),
              (r.get("message") or "empty window").replace("\r", "").replace("\n", " ")[:90], r)


def update(old, versions, work):
    """Every version opens the very same 0.0.4 profile, which is restored in place in between."""
    data, saved = work / "data" / "update", work / "data" / "update-saved"
    if not saved.exists():
        shutil.rmtree(data, ignore_errors=True)
        if not old.run("update-setup", "setup", data=data, limit=500).get("ready"):
            sys.exit("Setup of %s failed." % old.ref)
        old.open("update-first", data=data)
        copy(data, saved)
    for v in versions:
        copy(saved, data)
        v.opened("open 0.0.4 profile", v.open("update", data=data), need_session=False)
        v.opened("0.0.4 profile, 2nd open", v.open("update-second", data=data))


def copy(source, target):
    code = subprocess.run(["robocopy.exe", windows(source), windows(target.parent) + "\\" + target.name, "/MIR", "/MT:8",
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
            save()
    if (not wanted or "update" in wanted) and versions[0].ref == "v0.0.4":
        update(versions[0], versions[1:], work)
    save()
    table([r for v in versions for r in v.rows], options.versions)
    print("\n" + str(output))


if __name__ == "__main__":
    main()
