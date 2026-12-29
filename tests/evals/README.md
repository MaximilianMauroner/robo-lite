# Release comparison

Runs the same everyday situations against several versions of Robo-Lite and shows the differences.
Needs Windows with WHPX, started from WSL:

    python3 tests/evals/run.py                                   # v0.0.4, v0.0.5 and HEAD
    python3 tests/evals/run.py v0.0.5 HEAD --only reopen,drop --repeat 5

`run.py` builds each version from Git together with `Eval.cs`, which clicks through the real windows and
causes the faults. Everything is kept in `%TEMP%\robolite-evals`, including one log per run. An installed
Robo-Lite is not touched. Windows of the emulator appear while it runs, about 10 minutes per version.

| Scenario | Passes when |
|---|---|
| cancel setup | nothing is left behind |
| first setup | it ends with "Ready" |
| reopen | the app is visible and Android was resumed, not restarted |
| slow display | same, although Android creates its display 3 s late (as after a PC restart) |
| 20 s pause | same, although Android does not answer for 20 s after resuming |
| drop at start / while open | same, although the connection to Android is cut |
| cancel, then reopen | same, after an earlier start was cancelled. v0.0.4 had no way to cancel |
| app closed in Android | the window closes by itself |
| app missing | a message appears instead of an empty window |
| open 0.0.4 profile | the app still opens after updating from 0.0.4 |

An empty window for 45 s, any error message and a run over 240 s count as failures.
Times are from this PC only. A tablet is much slower, so compare versions, not absolute numbers.
