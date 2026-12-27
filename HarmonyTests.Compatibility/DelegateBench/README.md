# Delegate creation and invocation

Keep Harmony's current delegate implementation. In this comparison, creating a static or reference-type method delegate with Harmony cost much less than compiling an expression. Cached calls were close enough that the faster choice varied by case and runtime. Open struct methods deserve a separate look. On Mono, the expression used about a third of the managed memory to build the delegate and took less time to build and invoke.

The two implementations also differ in behavior. When a base method is virtual and the receiver overrides it, Harmony can call the base implementation directly. The expression calls the override. Harmony throws for the tested incompatible signature. The expression helper returns null. Neither case is timed. The comparison keeps Harmony's existing Mono handling of bound non-virtual calls.

## Results

Harmony `4bd714bc` and the [BUTR delegate compiler](https://github.com/BUTR/Harmony.Extensions/blob/81aef991086241a5fce28efb7a6b9bc037784ae0/src/Harmony.Extensions/AccessTools2.Delegate.Shared.cs) ran on macOS 27.3.1 on Apple silicon. Both processes used x64 under Rosetta. The .NET runtime was 10.0.11 with tiered compilation off. Mono 6.12.0.206 ran the net472 build. These measurements do not predict native x64, Windows .NET Framework or Unity performance.

Each cell gives **Harmony / BUTR**. Times include the loop and the same typed invocation helper. Treat small differences in nanoseconds with caution. The allocation counter measures managed bytes on the calling thread. It excludes native code and JIT memory.

### .NET 10

| Case | Create (µs) | Create (bytes) | Call (ns) | Call (bytes) |
|---|---:|---:|---:|---:|
| static | 0.20 / 17.16 | 64 / 5232 | 3.78 / 3.56 | 0 / 0 |
| open | 0.34 / 19.80 | 104 / 5504 | 3.81 / 3.58 | 0 / 0 |
| bound | 0.20 / 35.98 | 64 / 5856 | 3.14 / 3.45 | 0 / 0 |
| virtual | 0.42 / 22.56 | 104 / 5504 | 3.99 / 3.12 | 0 / 0 |
| bound-virtual | 0.36 / 36.41 | 64 / 5856 | 4.03 / 4.25 | 0 / 0 |
| interface | 0.44 / 20.57 | 104 / 5504 | 4.49 / 5.81 | 0 / 0 |
| struct | 13.17 / 20.39 | 17063 / 5512 | 11.09 / 7.72 | 0 / 0 |
| ref-out | 0.29 / 19.68 | 64 / 5424 | 5.62 / 6.29 | 0 / 0 |
| constructor | 1.47 / 25.37 | 1416 / 5312 | 10.98 / 8.68 | 24 / 24 |

### Mono

| Case | Create (µs) | Create (bytes) | Call (ns) | Call (bytes) |
|---|---:|---:|---:|---:|
| static | 0.67 / 23.88 | 208 / 6160 | 4.40 / 6.09 | 0 / 0 |
| open | 1.25 / 27.05 | 296 / 6600 | 5.26 / 6.81 | 0 / 0 |
| bound | 0.90 / 29.20 | 208 / 6768 | 4.55 / 6.17 | 0 / 0 |
| virtual | 1.20 / 26.73 | 296 / 6600 | 8.08 / 7.80 | 0 / 0 |
| bound-virtual | 0.87 / 29.27 | 208 / 6768 | 4.97 / 6.39 | 0 / 0 |
| interface | 1.31 / 25.30 | 296 / 6600 | 7.29 / 6.04 | 0 / 0 |
| struct | 45.33 / 27.05 | 20098 / 6600 | 13.11 / 6.01 | 0 / 0 |
| ref-out | 0.61 / 24.57 | 208 / 6360 | 4.67 / 6.43 | 0 / 0 |
| constructor | 10.28 / 24.14 | 1256 / 6120 | 9.44 / 9.51 | 24 / 24 |

The constructor case creates a new object on each call. The other cases reuse the receiver. The ref/out test verifies both updated arguments as well as the return value.

## Reproduce the comparison

Set `CURRENT_HARMONY` to an absolute path to the matching Release Fat DLL and `RUNTIME_HOST` to the x64 runtime executable. Use `dotnet` for net10.0 and `mono` for net472. From the repository root, run the following command for each pair, changing `FRAMEWORK` to match.

```bash
FRAMEWORK=net10.0 bash HarmonyTests.Compatibility/DelegateBench/run.sh
```

The script downloads the single pinned source file into the ignored artifacts directory, checks its SHA-256 digest and compiles it with [the benchmark](Program.cs). It checks each pair before timing it. The benchmark resolves the metadata before timing, warms each strategy with 20 creations and 50,000 calls, then takes seven samples of 200 creations and 500,000 cached calls. It reports the median for each metric. Harmony runs first in each pair. The raw results are in `HarmonyTests.Compatibility/artifacts/bench-<framework>/results.txt`.
