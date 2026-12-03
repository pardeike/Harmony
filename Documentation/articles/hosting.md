# Host Harmony in a runtime

<div id="hosting"></div>

Normally, Harmony applies a patch with a detour. It creates a copy of the original method that contains the patched code. Then it writes a jump at the start of the original that leads into that copy.

Some runtimes can replace the body of a method themselves, for example through hot reload or with a profiler that rewrites IL. Such a runtime does not need the jump. It can put the patched code into the original method, and it stays in control of the moment when the new code takes effect.

`MethodBodyPatching` connects such a runtime to Harmony. This page calls the runtime side the **host**. The work is divided like this:

- Harmony still builds the patched method. It applies the transpilers, adds the calls to the patch methods, sorts the patches and checks the injections.
- The host supplies the body of the method without Harmony's patches. This page calls that body the **baseline**. The host also creates the metadata tokens that the new body needs, and it installs the result.

![note] Read this page if you maintain a runtime, a game engine, a mod loader or a profiler. If you write patches, you do not need it, with one exception. If you patch a generic method that a host owns, read the [rules for generic patch methods](#generic-callbacks).

## What a host controls

The host decides when a replacement takes effect and how it works together with other rewrites of the runtime. For such a method, Harmony does not write a native detour. The original method runs the patched body. Helpers that Harmony generates can still add calls and stack frames.

A host can also do something that the detour cannot do. It can install one body for every instantiation of a generic definition. A patch on a single instantiation then runs inside that body, behind a check of the type arguments. This needs two things: the host accepts the method, and the host has registered an installer. A method that the host declines keeps the ordinary detour, including its [generic limitations](patching-edgecases.md#generics).

## Register a host

A host has up to three parts: an eligibility check, a baseline reader and an installer. Register each part once during startup, before Harmony patches a method that the host accepts:

[!code-csharp[host](../examples/hosting.cs?name=host)]

The example is not complete on its own. It needs two things from you. The first is a baseline reader. It must read from the input of your pipeline or from the original assembly image, and never from a body that was installed. The second is an implementation of `MyRuntime` that creates real metadata tokens and installs bytes. These operations are specific to your runtime, so the example cannot provide them.

If you leave a part out, it keeps its default. Without an eligibility check, the host owns no methods. Without a baseline reader, Harmony reads the body with reflection. Without an installer, Harmony uses the detour. Passing `null` registers nothing, and it does not remove a delegate that is already registered. A second non-null registration of the same part throws an `InvalidOperationException`.

Harmony remembers for each method which installer it uses. This page calls that retained choice a **pin**. As soon as Harmony has pinned one method to the host, you cannot add another part. Harmony throws an `InvalidOperationException`:

```text
Method-body patching parts cannot be registered after a host-owned target has been pinned.
```

Methods that are pinned to the detour do not prevent a registration, but they keep the detour. To avoid a host that is only partly configured, register all parts before you patch.

### Eligibility

The eligibility check answers one question: can your runtime replace the body of this method? Keep it free of side effects. Decline what your runtime cannot rewrite, such as a method without IL or a method with a calling convention that you do not support.

For generic methods, the question depends on your setup:

- If you have an installer and the method is a closed generic method, Harmony asks about its fully open definition. It does not ask about the closed instantiation.
- A partially open method is different. Harmony asks about it, and it throws a `NotSupportedException` if the host accepts it. The message starts with `Definition-wide installation requires the fully open generic definition: `.
- If you have no installer, Harmony can ask about a closed instantiation directly. Generic methods then keep the ordinary detour behavior.

If the eligibility check throws, the patch attempt fails and Harmony creates no pin.

### Baseline reader

The baseline reader returns a fresh `MethodBody` of the method without Harmony's patches. Its tokens must resolve in the module of the method and in its generic context. For a definition that the host owns, Harmony can ask for a constructed view, including a closed instantiation. Return the locals and the tokens for the view that Harmony asked for.

Reflection is only suitable as long as `GetMethodBody()` returns the baseline. If your runtime replaces bodies in a way that changes what reflection returns, read the input of your pipeline or the original assembly image instead. A rebuild must read the latest baseline, and not a cached body that was installed.

### Installer

The installer receives three things: the original method, a callable replacement and a function that writes the body. If the installation covers a whole generic definition, the original is the definition and the callable replacement is `null`.

A [runtime-async method](patching-edgecases.md#runtime-async-in-net-11) in .NET 11 needs Harmony's detour. If your host owns such a method and has an installer, Harmony rejects the patch before it calls the installer.

To get the bytes, call the body writer once, on the thread of the installation, and pass your token importer. The writer returns a complete CLI method body with its header, its instructions, the token of its local signature and its exception sections. A second call, a call from another thread or a call after the installer has returned throws.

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

A method body refers to types, methods, fields and strings by metadata tokens, and a token is valid in one module only. So when Harmony writes a body, it asks your importer for the token of each value. Your runtime implements the importer and the installation with its own metadata APIs:

[!code-csharp[runtime](../examples/hosting.cs?name=runtime)]

The body writer passes the following values to the importer. Return a token that is valid in the module of the installation. Return `0` if the value, or a dependency that it needs, cannot be bound.

| Value | Meaning |
| --- | --- |
| `Type` | A type token, including arrays, pointers, and constructed generic types. |
| `MethodBase` | A method or constructor, possibly a `DynamicMethod`. |
| `FieldInfo` | A field. |
| `string` | A string literal. |
| `byte[]` | A standalone signature for locals or `calli`, already containing imported tokens. |
| `KeyValuePair<Type, bool>` with `true` | A generic definition instantiated over its own type parameters. |
| `KeyValuePair<MemberInfo, bool>` with `true` | A member on its self-instantiated declaring type, or a generic method instantiated over its own parameters. |

The last two rows are markers. They occur in bodies that cover a whole generic definition. A bare member keeps its ordinary metadata meaning. For the member marker, do this:

- Use the signature of the definition.
- If the declaring type is a generic definition, emit a MemberRef. Its parent is the TypeSpec of that type, instantiated over its own type parameters.
- For a generic method, emit a MethodSpec too. A generic method definition uses its own parameters. A method that is already constructed keeps its arguments.

Check all dependencies that a value references, including the types in its signature and the arguments of constructed generics. It is not enough to check the assembly of the member itself. The example rejects members of a collectible assembly before it creates a token. Your runtime implementation must also reject the dependencies that its module cannot reference.

### Refused calls and stand-ins

Your importer refuses a value by returning `0`. For a refused call, Harmony tries to help. If the called method is static and has no open generic parameters, Harmony offers a **stand-in**. That is another method with the same signature that forwards the call through a delegate. This includes calls to patch methods that are a `DynamicMethod`.

Harmony offers a stand-in in two steps:

1. The first stand-in is collectible. It stays alive as long as its patch method is alive. If your host imports a patch method directly, the host owns the lifetime of that patch method.
2. If your module cannot reference a collectible assembly, return `0` for that stand-in too. Harmony then offers a permanent stand-in that stays for the lifetime of the process.

Permanent stand-ins are reused where that is possible:

- The permanent stand-ins for generated closed helpers reuse one delegate field for each combination of original, helper site and signature. A successful installation updates that field. A failed installation keeps the previous delegate. Older bodies that call the same stand-in also see the delegate of the latest successful installation.
- An ordinary patch method that comes from reflection is identified by its module, its metadata token, its declaring type and its method arguments.
- Unrelated dynamic methods keep separate permanent stand-ins.

So the number of stand-ins for closed helpers is bounded by the distinct combinations of original, site and signature. It does not grow with the number of rebuilds. New dynamic patch methods still add permanent entries, and unpatching does not unload permanent assemblies.

Some things cannot have a delegate stand-in:

- Generated open generic helpers. If the importer refuses such a helper, Harmony offers a permanent assembly that contains its generic context. These assemblies can accumulate across rebuilds. A permanent helper cannot reference a collectible dependency. Harmony rejects that case and names the dependency.
- Other open generic patch methods. They must bind directly.
- A method operand of `ldtoken`, `ldftn` or `ldvirtftn`. A forwarding method would change the identity of the method, so the export fails if the importer refuses such an operand.

Other refusals that Harmony does not support fail the export too.

Generating generic helpers needs a runtime that supports a collectible `AssemblyLoadContext`. On .NET Framework and Mono, `Patch()` refuses an Infix patch on a generic method definition. It throws a `HarmonyException` whose inner `NotSupportedException` names this requirement. This happens before the installation, and Harmony does not record the patch.

If your host resolves assemblies by name, it must resolve the `HarmonyDynamicMethod_*` stand-ins and the `HarmonyGenerated_*` permanent helpers. It must also resolve the assemblies of the patch methods and all other dependencies of the body. If assembly names overlap, preserve the exact identities that are loaded.

### Access checks

The runtime still checks access for the calls in an installed body. A host that uses hot reload or ReJIT must account for two things: private patch methods, and Harmony's internal `GenericFamily` helpers for guards and conversions. Public patch methods alone do not solve the access to those internal helpers.

The module host in the tests emits `IgnoresAccessChecksTo` attributes for its references. The hot reload tests run in an assembly that is a friend of Harmony, and they use patch methods that their originals can access. So those tests do not prove that an arbitrary application module can call private patch methods or internal helpers. The host runtime or the target module needs a suitable mechanism to ignore those access checks.

## What patch authors notice

The patch API keeps its method signatures. With a host, these results and limits change:

- For a method that is installed for a whole definition, `Patch()` returns the open definition.
- For a method that is installed through its generic family, `Patch()` returns the requested instantiation.
- For a constructor that is installed through a generic family, `Patch()` returns `null`, whether the constructor is open or closed.
- For all other methods, `Patch()` returns the generated callable replacement.
- Stack frames in an installed body name the original method. `Harmony.GetOriginalMethod` returns that method unchanged.
- Reverse patches into generic methods that the host owns are not supported, including closed instantiations. Harmony rejects them with a `NotSupportedException` before it pins anything. The message starts with `Reverse patches into host-owned generic targets are not supported: `, followed by the description of the method.

## Generics under a host

If you have an installer and accept a generic definition, Harmony installs one body for the whole family of that definition. A prefix, postfix or finalizer on a closed instantiation runs in that body, behind a check for the exact type arguments.

An instantiation that has a transpiler or an Infix patch needs more. It gets its own closed helper body. Harmony builds that helper from the patches of the definition and the patches of the instantiation. The body of the definition calls the helper behind the check for that instantiation. As a result, the transpilers of the definition also run on closed IL, and they must tolerate types and operands that are already substituted.

The call to the helper adds one stack frame: caller, definition body, helper. Code that inspects the stack or depends on its caller can observe that. For its own stack frame helpers, Harmony maps the helper back to the instantiation. In the patch methods of an instantiation, `__originalMethod` is that instantiation. `__state` stays separate for each patch class and each method that the patch was applied to, also inside a closed helper.

Harmony orders the patches of the definition and of the instantiation together. Within each patch type, the existing sorter for priority and before/after merges both. Their indices can interleave, so the patches of the definition do not always come first. If priority and index are equal, the patch of the definition runs first, whichever member started the rebuild.

Removing works in the other direction. When you remove the last transpiler or Infix patch of an instantiation, that instantiation returns to the guarded body of the family. When you remove persistent Infix state, Harmony also removes the slots it kept and the hook for their disposal.

`MethodBodyPatching.Instantiations(definition)` lists the closed instantiations that are pinned, including the one that is being installed. A host can compile them after it has written the definition. An instantiation that nobody uses may be compiled only at its first call. So instructions that are invalid for that instantiation can fail after `Patch()` has returned.

Two things fail early. A member operand that uses a generic parameter from outside of the family fails before the installation. And if a sibling instantiation already uses the detour, a new closed method keeps the detour too. A definition that the host accepts cannot join a family that the detour holds, so Harmony reports a conflict.

<div id="generic-callbacks"></div>

### Generic patch methods

This section is for patch authors too.

If your prefix, postfix or finalizer is generic, apply its generic method definition. It must declare exactly as many generic parameters as the original has in total. Harmony assigns the parameters of the declaring type first and then the parameters of the method. On a closed original, it uses the type arguments of that instantiation. `MakeGenericMethod` also enforces the constraints of your patch method.

For an original that is installed through a definition, Harmony rejects two things: a generic patch method that you constructed yourself, and a patch method on a constructed generic patch class. The reason is how Harmony shares its patch information. It stores a patch method by module and token, and that cannot keep fixed type arguments. If you want a fixed instantiation of your patch method on purpose, use a patch factory. Harmony runs the factory again at each rebuild and keeps the concrete method that it returns.

Injections follow the same idea:

- An injection in a patch on the definition must match the open type, or it must accept every type that the constraints guarantee. An injection of type `object` remains supported where the value can be represented as an object. A closed injection such as `string value` cannot take a `T value` without constraints. The [unchecked reference option](patching-injections.md#unchecked-reference-binding) does not bypass this guarantee.
- A patch on an instantiation is checked against the closed types, for its injections and for its pass-through results. `ref` injections keep the original address. Pointers and byref-like values keep their storage.
- Harmony currently rejects function pointer signatures in a generic family before it installs anything.

Transpilers stay what they are: functions that run when Harmony builds the method. Infix patch methods stay non-generic. The helpers that Harmony generates for an Infix can carry the generic context of the outer method.

## When the baseline changes

Your runtime can rewrite a method for its own reasons, and then the baseline of that method changes. Tell Harmony with `MethodBodyPatching.Rebuild(method)`, outside of an installation. Harmony reads the new baseline and builds the method again from the patches that it has published. For the definition of a family, this also works when only its instantiations have patches.

Reverse patches rebuild from their active recipe. That includes stand-ins that use the default detour. A successful ordinary installation supersedes that recipe, and a failed installation preserves it. If another copy of Harmony that takes part installs a new reverse patch, the former copy refuses to rebuild that foreign recipe.

A pin that has neither patches nor an active recipe cannot rebuild. Harmony throws an `InvalidOperationException` that starts with `Harmony has no rebuild information for `.

## Reference hosts

The repository contains two hosts that the tests use. Their coverage is limited:

- `HarmonyTests/Patching/MethodBodyExportHost.cs` writes the exported bytes into a fresh module with `System.Reflection.Metadata`. Then it detours the original to that module.
- `HarmonyTests/Patching/MethodBodyHotReloadHost.cs` installs the bytes into the original methods through .NET hot reload. It needs a Debug build, and `DOTNET_MODIFIABLE_ASSEMBLIES=debug` must be set before the test process starts.

Their metadata emitter covers the shapes that the tests use. It is not a complete runtime adapter. Before you adapt it, review signature modifiers, function pointers, collectible dependencies, assembly resolution and the access checks of your runtime.

`HostingDocumentation` compiles the example from this page and executes its exported bodies through the module emitter. It checks the replacement of the baseline, rebuilding, unpatching and the selection of permanent stand-ins. It does not prove an installation into original methods. The separate hot reload fixture supplies that evidence for the cases it tests.

[note]: ../images/note.png
