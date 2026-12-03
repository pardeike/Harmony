# Host Harmony in a runtime

<div id="hosting"></div>

Normally, Harmony applies a patch with a detour. It creates a copy of the original method that contains the patched code. Then it writes a jump at the start of the original that leads into that copy.

Some runtimes can replace the body of a method themselves, for example through hot reload or with a profiler that rewrites IL. Such a runtime does not need the jump. It can put the patched code into the original method, and it stays in control of the moment when the new code takes effect.

`MethodBodyPatching` connects such a runtime to Harmony. This page calls the runtime side the **host**. The work is divided like this:

- Harmony still builds the patched method. It applies the transpilers, adds the calls to the patch methods, sorts the patches and checks the injections.
- The host supplies the body of the method without Harmony's patches. This page calls that body the **baseline**. The host also creates the metadata tokens that the new body needs, and it installs the result.

![note] Read this page if you maintain a runtime, a game engine, a mod loader or a profiler. If you write patches, you do not need it, with one exception. If you patch a generic method that a host owns, read the [rules for generic patch methods](hosting-generics.md#generic-patch-methods).

## What a host controls

The host decides when a replacement takes effect and how it works together with other rewrites of the runtime. For such a method, Harmony does not write a native detour. The original method runs the patched body. Helpers that Harmony generates can still add calls and stack frames.

A host can also do something that the detour cannot do. It can install one body for every instantiation of a generic definition. A patch on a single instantiation then runs inside that body, behind a check of the type arguments. This needs two things: the host accepts the method, and the host has registered an installer. A method that the host declines keeps the ordinary detour, including its [generic limitations](patching-edgecases.md#generics).

## Register a host

A host has up to three parts: an eligibility check, a baseline reader and an installer. Register each part once during startup, before Harmony patches a method that the host accepts:

[!code-csharp[host](../examples/hosting.cs?name=host)]

The example is not complete on its own. It needs two things from you. The first is a baseline reader. It must read from the input of your pipeline or from the original assembly image, and never from a body that was installed. The second is an implementation of `MyRuntime` that creates real metadata tokens and installs bytes. These operations are specific to your runtime, so the example cannot provide them. The class `MyRuntime` is shown on the page [Import tokens](hosting-tokens.md#what-the-importer-receives).

With both in place, an ordinary patch goes through your host. Take this method and its patch:

[!code-csharp[patch](../examples/hosting.cs?name=patch)]

First register your host with `MyHost.Register(runtime, readBaseline)`, and let your eligibility check accept `Game.Score`. Then apply the patch as usual, for example with `harmony.CreateClassProcessor(typeof(ScorePatch)).Patch()`. Harmony builds the patched body and your installer installs it. After that, `new Game().Score(10)` returns `11`.

If you leave a part out, it keeps its default. Without an eligibility check, the host owns no methods. Without a baseline reader, Harmony reads the body with reflection. Without an installer, Harmony uses the detour. Passing `null` registers nothing, and it does not remove a delegate that is already registered. A second non-null registration of the same part throws an `InvalidOperationException`.

When Harmony patches a method for the first time, it remembers whether the host accepted it. This page calls that retained choice a **pin**. As soon as one method is pinned to the host, you cannot add another part. This is also true if you only registered an eligibility check, so that the accepted method still uses the detour. Harmony throws an `InvalidOperationException`:

```text
Method-body patching parts cannot be registered after a host-owned target has been pinned.
```

Methods that the host declined do not prevent a registration, but they keep the detour. To avoid a host that is only partly configured, register all parts before you patch.

### Eligibility

The eligibility check answers one question: can your runtime replace the body of this method? Keep it free of side effects. Decline what your runtime cannot rewrite, such as a method without IL or a method with a calling convention that you do not support.

For generic methods, the question depends on your setup:

- If you have an installer and the method is a closed generic method, Harmony asks about its fully open definition. It does not ask about the closed instantiation.
- A partially open method is different. If you have an installer, Harmony asks about the method itself, and it throws a `NotSupportedException` if the host accepts it. The message starts with `Definition-wide installation requires the fully open generic definition: `.
- If you have no installer, Harmony can ask about a closed instantiation directly. Generic methods then keep the ordinary detour behavior.

If the eligibility check throws, the patch attempt fails and Harmony creates no pin.

### Baseline reader

The baseline reader returns a fresh `MethodBody` of the method without Harmony's patches. Its tokens must resolve in the module of the method and in its generic context. For a definition that the host owns, Harmony can ask for a constructed view, including a closed instantiation. Return the locals and the tokens for the view that Harmony asked for.

Reflection is only suitable as long as `GetMethodBody()` returns the baseline. If your runtime replaces bodies in a way that changes what reflection returns, read the input of your pipeline or the original assembly image instead. A rebuild must read the latest baseline, and not a cached body that was installed.

### Installer

The installer receives three things: the original method, a callable replacement and a function that writes the body. If the installation covers a whole generic definition, the original is the definition and the callable replacement is `null`.

A [runtime-async method](patching-edgecases.md#runtime-async-in-net-11) in .NET 11 needs Harmony's detour. If your host owns such a method and has an installer, Harmony rejects the patch before it calls the installer.

To get the bytes, call the body writer once, on the thread of the installation, and pass your token importer. Do this before you change the body in your runtime. The writer returns a complete CLI method body with its header, its instructions, the token of its local signature and its exception sections. A second call, a call from another thread or a call after the installer has returned throws.

Install synchronously. If the installation fails, throw. Harmony then publishes neither the new patches nor the persistent state it prepared for them.

Two more rules apply:

- The `net35` and `netstandard2.0` builds of Harmony cannot export bodies, even when a newer runtime loads them. There, the body writer throws a `NotSupportedException` with the message `Exporting a method body requires a modern Harmony target framework.` This restriction is about the export. An installer can still use a callable replacement that is not `null` without calling the writer.
- A pin survives a failed installer. Once the registered installer has started, Harmony keeps the pin of the method and the pins of its family, even if the installer throws. If the construction fails before the installer starts, Harmony releases the provisional pins. It also releases the provisional pin of a failed attempt with the default detour.

If a failure leaves the native state unknown, quarantine that method and refuse further updates for it. You cannot move a pinned method to another installer by declining it later.

### Locking and re-entry

Harmony calls the eligibility check and the installer while it holds its shared patch lock. The same is true for the baseline reads during the construction of a patch. But a standalone read of the instructions or the body of a method can call the baseline reader outside of that lock, at the same time as an installation. So keep the reader safe for those concurrent calls.

The body writer and the token importer run synchronously inside the installation. Two rules prevent deadlocks. Code that runs while Harmony holds its lock must not wait for another thread that uses Harmony. And do not acquire a lock of your runtime before you call Harmony if the installation needs that same lock.

The installer must not call patch, unpatch, reverse patch or rebuild operations. Harmony rejects a re-entry into the same method or the same generic family with an `InvalidOperationException`. Its message starts with `Cannot re-enter Harmony while installing a body for the same target or generic family: `. `Instantiations` stays available during an installation.

## Import tokens

A method body refers to types, methods, fields and strings by metadata tokens, and a token is valid in one module only. So when Harmony writes a body, it asks your importer for the token of each value. The importer returns a token that is valid in the module of the installation, or `0` if it cannot bind the value. For a call that the importer refuses, Harmony can offer a **stand-in**. That is another method with the same signature that forwards the call.

The page [Import tokens](hosting-tokens.md) lists the values that your importer receives.

<div id="refused-calls-and-stand-ins"></div>

If your importer cannot supply a token for a call, see [refused calls and stand-ins](hosting-tokens.md#refused-calls-and-stand-ins).

<div id="access-checks"></div>

For private patch methods and Harmony's internal helpers, see [access checks](hosting-tokens.md#access-checks).

## What patch authors notice

The patch API keeps its method signatures. With a host, these results and limits change:

- If the host installs one body for a generic family, `Patch()` returns the method that you patched. That is the open definition or the closed instantiation.
- For a constructor that is installed through a generic family, `Patch()` returns `null`, whether the constructor is open or closed.
- For all other methods, `Patch()` returns the generated callable replacement.
- If the host puts the body into the original method, stack frames name the original method. `Harmony.GetOriginalMethod` returns that method unchanged.
- A reverse patch is not supported if its stub is a generic method that the host owns. That includes closed instantiations and methods of generic types. Harmony rejects it with a `NotSupportedException` before it pins anything. The message starts with `Reverse patches into host-owned generic targets are not supported: `, followed by the description of the stub.

## Generics under a host

If you have an installer and accept a generic definition, Harmony installs one body for the whole family of that definition. A prefix, postfix or finalizer on a closed instantiation runs in that body, behind a check for the exact type arguments.

The page [Generics under a host](hosting-generics.md) explains how this works, in which order the patches run and what fails.

<div id="generic-callbacks"></div>
<div id="generic-patch-methods"></div>

If you write a generic patch method for such an original, read the [rules for generic patch methods](hosting-generics.md#generic-patch-methods).

## When the baseline changes

Your runtime can rewrite a method for its own reasons, and then the baseline of that method changes. Tell Harmony with `MethodBodyPatching.Rebuild(method)`, outside of an installation. Harmony reads the new baseline and builds the method again from the patches that it has published. For the definition of a family, this also works when only its instantiations have patches.

To rebuild a reverse patch, pass its stub to `Rebuild`. This also works for a stub that uses the default detour. Harmony copies the original again with the transpilers that it saved when you applied the reverse patch. A successful ordinary installation on the stub replaces what it saved, and a failed installation keeps it. If another copy of Harmony applied the reverse patch that is active now, this copy refuses to rebuild it.

A method that never had a successful installation can still be pinned, for example after a failed first attempt. Such a pin cannot rebuild. Harmony throws an `InvalidOperationException` that starts with `Harmony has no rebuild information for `. After a successful installation, you can rebuild the method, also when you have removed its last patch.

## Reference hosts

The repository contains two hosts that the tests use. Their coverage is limited:

- `HarmonyTests/Patching/MethodBodyExportHost.cs` writes the exported bytes into a fresh module with `System.Reflection.Metadata`. Then it detours the original to that module.
- `HarmonyTests/Patching/MethodBodyHotReloadHost.cs` installs the bytes into the original methods through .NET hot reload. It needs a Debug build, and `DOTNET_MODIFIABLE_ASSEMBLIES=debug` must be set before the test process starts.

Their metadata emitter covers the shapes that the tests use. It is not a complete runtime adapter. Before you adapt it, review signature modifiers, function pointers, collectible dependencies, assembly resolution and the access checks of your runtime.

`HostingDocumentation` compiles the example from this page and executes its exported bodies through the module emitter. It checks the replacement of the baseline, rebuilding, unpatching and the selection of permanent stand-ins. It does not prove an installation into original methods. The separate hot reload fixture supplies that evidence for the cases it tests.

[note]: ../images/note.png
