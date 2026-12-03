# Locking, failures and reference hosts

This page is for host authors. It collects the rules that apply while Harmony installs a body through your host, and it describes the two hosts that the tests use. Read [Host Harmony in a runtime](hosting.md) first.

## Locking and re-entry

Harmony calls the eligibility check and the installer while it holds its shared patch lock. The same is true for the baseline reads during the construction of a patch. But a standalone read of the instructions or the body of a method can call the baseline reader outside of that lock, at the same time as an installation. So keep the reader safe for those concurrent calls.

The body writer and the token importer run synchronously inside the installation. Two rules prevent deadlocks. Code that runs while Harmony holds its lock must not wait for another thread that uses Harmony. And do not acquire a lock of your runtime before you call Harmony if the installation needs that same lock.

The installer must not call patch, unpatch, reverse patch or rebuild operations. Harmony rejects a re-entry into the same method or the same generic family with an `InvalidOperationException`. Its message starts with `Cannot re-enter Harmony while installing a body for the same target or generic family: `. `Instantiations` stays available during an installation.

## Failed installations and pins

The `net35` and `netstandard2.0` builds of Harmony cannot export bodies, even when a newer runtime loads them. There, the body writer throws a `NotSupportedException` with the message `Exporting a method body requires a modern Harmony target framework.` This restriction is about the export. An installer can still use a callable replacement that is not `null` without calling the writer.

A pin survives a failed installer. Once the registered installer has started, Harmony keeps the pin of the method and the pins of its family, even if the installer throws. If the construction fails before the installer starts, Harmony releases the provisional pins. It also releases the provisional pin of a failed attempt with the default detour.

If a failure leaves the native state unknown, quarantine that method and refuse further updates for it. You cannot move a pinned method to another installer by declining it later.

## Reference hosts

The repository contains two hosts that the tests use. Their coverage is limited:

- `HarmonyTests/Patching/MethodBodyExportHost.cs` writes the exported bytes into a fresh module with `System.Reflection.Metadata`. Then it detours the original to that module.
- `HarmonyTests/Patching/MethodBodyHotReloadHost.cs` installs the bytes into the original methods through .NET hot reload. It needs a Debug build, and `DOTNET_MODIFIABLE_ASSEMBLIES=debug` must be set before the test process starts.

Their metadata emitter covers the shapes that the tests use. It is not a complete runtime adapter. Before you adapt it, review signature modifiers, function pointers, collectible dependencies, assembly resolution and the access checks of your runtime.

`HostingDocumentation` compiles the [host registration example](hosting.md#register-a-host) and executes its exported bodies through the module emitter. It checks the replacement of the baseline, rebuilding, unpatching and the selection of permanent stand-ins. It does not prove an installation into original methods. The separate hot reload fixture supplies that evidence for the cases it tests.
