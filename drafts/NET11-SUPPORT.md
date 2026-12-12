# .NET 11 support

Build `v3` with SDK `11.0.100` and the published `MonoMod.Core 1.4.0-prerelease.4` package. The pinned source submodule lacks the async entry-point API.

Keep the legacy targets and conditional test dependencies. Test release packages against the newest advertised framework.
CI runs .NET 11 on Windows x86 and x64 and on Linux and macOS x64 and ARM64.
Unix Mono jobs use the SDK 10 VSTest runner because VSTest 18.11 removed Mono execution support. Keep the framework and completed-report checks.

## Runtime boundaries

- MonoMod detours the runtime-async variant of an ordinary `Task` method, including before its first call.
  See the [patching guide](../Documentation/articles/patching-edgecases.md#runtime-async-in-net-11) and [runtime boundaries](../docs/infix/README.md#net-11-runtime-async).
  `RuntimeAsync` checks reference and value locals across two suspensions before, during and after a body patch.
  A passing run does not establish that the JIT took the path in [dotnet/runtime#138991](https://github.com/dotnet/runtime/pull/138991).
- `TieredCompilation` checks patches installed before and after a method gets hot. It requires a Release build with tiering enabled.
- MonoMod compares detour argument types. When .NET 11 cannot express a function pointer in a dynamic signature, Harmony emits an assembly.
  `FunctionPointerSignatures` checks patching, reverse patching and unmanaged calling conventions.
  `FunctionPointerMembers` checks generic methods, fields and parameter modifiers. A member reference must keep the original generic parameters so it still selects the same overload after unpatching.
  For signature inspection alone, use `ReadMethodBody(method, null)`. Direct local declaration through the runtime emitter has [separate limitations](https://github.com/dotnet/runtime/pull/136454).
- `DynamicMethodExceptionPatches` checks collection of retired replacements with catch and finally blocks. It does not force the [JIT retry path](https://github.com/dotnet/runtime/pull/138628).

## Local checks with prerelease.4

The Release solution build passed across the framework matrix. The macOS x64 runs used Rosetta.

| Full Release suite | ARM64 passed / skipped | x64 passed / skipped |
| --- | --- | --- |
| .NET 11.0.1 | 1,537 / 16 | 1,537 / 16 |
| .NET 10.0.16 | 1,509 / 17 | 1,510 / 16 |

Each run skipped 14 Hot Reload cases. The focused Debug runs with Hot Reload enabled passed all 64 selected tests on x64 for each runtime.
The extra .NET 10 ARM64 skip covers the known shared generic detour limitation.
On Windows x86 Mono 6.12, the focused four-byte struct test passed 1,024 instance calls and the unpatch check.

Eight concurrent Harmony callers each completed 32 patch and unpatch cycles on all four macOS configurations.
Harmony serializes installation. A separate probe bypassed Harmony and created MonoMod detours concurrently.
On .NET 11.0.1 under Rosetta it returned wrong values and later crashed in `MacOSSystem.PatchData`.
The cause and whether this differs from prerelease.3 remain unknown.
