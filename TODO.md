# TODO

No verified open items remain from the two 2026-09-08 reviews.

Keep reproduced defects, measured performance opportunities, and cleanup verified against the current code. Remove completed items; retain their evidence in the [first verification record](HarmonyTests.Compatibility/ReviewProbes/README.md) or [part-two verification record](HarmonyTests.Compatibility/ReviewProbes/PART2.md).

## A detour overruns a 3-byte method on x86 Mono

Problem: Mono 6.12 for x86 compiles `static int F() => 0` to 3 bytes (`33 C0 C3`). The detour jump needs 5 bytes. Mono can place one of its trampolines 4 bytes after the start of the method. The jump then overwrites the first byte of that trampoline. A later call through the trampoline stops the process with an access violation (`0xC0000005`) or a fail-fast (`0xC0000409`).

Evidence from Windows, 2026-12-03:

- `InfixOperations.Literal_positions_normalize_opcode_forms_and_deduplicate_selected_occurrences` stops the test process on every run, in all four .NET Framework builds. Its original `ThreeTwos` is such a method. Without this test, the suite passes on x86 Mono.
- In a failing run, the bytes at the method after the patch are `E9-13-32-7E-FE-50-69-AB-00-E9-F2-2C-36-FB`. The jump is 5 bytes. Bytes 5 to 13 are the rest of a 10-byte `push imm32`, `jmp rel32` sequence that started at byte 4.
- A program that uses only MonoMod.Core shows the same bytes before and after the detour: `33-C0-C3-00-68-…` becomes `E9-5B-F8-FF-FF-…`. Mono allocated the sequence at byte 4 for a delegate.
- In a passing run, the next code starts 8 bytes after the start of the method.
- No crash occurs if the method ran before the patch, or if its body is larger.
- x64 Mono compiles the same method to 11 bytes. The 5-byte jump fits. A longer jump for a distant target is not examined.
- x86 Mono on Linux is not examined.

Cause: `PlatformTripleDetourFactory` in MonoMod.Core applies a managed detour without a size limit. Reported as [MonoMod#377](https://github.com/MonoMod/MonoMod/issues/377) with the program.

Outcome: MonoMod.Core does not write a detour that is longer than the native code of its target, and Harmony uses that release. Then add `x86` to the `windows-mono` matrix in `.github/workflows/test.yml`.

To reproduce: extract the x86 Mono 6.12 installer for Windows with `msiexec /a`, add its `System` folder to `PATH`, and compile `.github/scripts/MonoRunner.cs` in the `net472` test output as the `Perform Tests Windows Mono` step does. Then run `mono.exe MonoRunner.exe HarmonyTests.dll --where "class == HarmonyLibTests.Patching.InfixOperations"`.
