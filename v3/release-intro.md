- If the original passes a function pointer to another method, Harmony could fail to find that method when you patched it. Harmony now preserves the signature, including generic parameters, `in` modifiers and unmanaged calling conventions. This also fixes access to function pointer fields on generic types.
- Harmony now uses [MonoMod.Core 1.4.0-prerelease.4](https://www.nuget.org/packages/MonoMod.Core/1.4.0-prerelease.4). It fixes [methods that return structs on 32-bit Mono](https://github.com/MonoMod/MonoMod/pull/368) and [ARM64 jump detection and a race in pattern matching](https://github.com/MonoMod/MonoMod/pull/371).

On 32-bit Mono, patching a very short method can still crash the process. See [MonoMod #377](https://github.com/MonoMod/MonoMod/issues/377).
