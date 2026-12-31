# Performance benchmarks

The opt-in benchmark suite is in `tests/Pardeh.Skinning.Tests/PerfBench.cs`. It includes synthetic 10,000- and 50,000-item library sorting/filtering measurements, skin construction/session startup, frame rendering, and per-tick work.

## Reproducible Windows run

1. Open **Actions → Performance benchmarks → Run workflow** on the branch or commit to measure.
2. Wait for the **Windows x64 — library and skin benchmarks** job.
3. Download the `pardeh-performance-windows-<run>` artifact.
4. Compare `performance-results.txt` only with runs from a comparable runner/runtime. The workflow also stores `test.log`; benchmark measurements do not replace the regular correctness tests.

The workflow downloads the same FFmpeg build used by the regular Windows test workflow, sets `PARDEH_BENCH=1`, and records results through `PARDEH_BENCH_OUT`. Benchmarks are deliberately opt-in and do not impose timing thresholds on CI, because hosted-runner load is variable.

## Local run

From a PowerShell terminal with the .NET 11 SDK and FFmpeg prerequisites installed:

```powershell
$env:PARDEH_BENCH = "1"
$env:PARDEH_BENCH_OUT = "performance-results.txt"
dotnet run --project tests/Pardeh.Skinning.Tests
```

For media-file decoder measurements, also set `PARDEH_BENCH_MEDIA` to a folder containing a representative music library. The test reads files only and does not print their names. Synthetic library measurements do not require personal media.

## Scope and limitations

This workflow measures Windows x64 hosted-runner behavior. It is not a substitute for measurements on a physical Android device; Android cold-start, storage-provider, and UI-thread behavior must be measured on target hardware and recorded separately.
