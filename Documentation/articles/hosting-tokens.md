# Import tokens

This page belongs to [Host Harmony in a runtime](hosting.md) and uses its terms. The **host** is the runtime that installs method bodies itself. This page describes the token importer that a host passes to the body writer, what Harmony does when the importer refuses a value, and which access checks remain.

## What the importer receives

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

Check all dependencies that a value references, including the types in its signature and the arguments of constructed generics. It is not enough to check the assembly of the member itself. In the [registration example](hosting.md#register-a-host), `MyHost.Import` rejects members of a collectible assembly before it asks the runtime for a token. Your implementation of `TokenFor` must also reject the dependencies that its module cannot reference.

## Refused calls and stand-ins

Your importer refuses a value by returning `0`. For a refused call, Harmony tries to help. If the called method is static and has no open generic parameters, Harmony offers a **stand-in**. That is another method with the same signature that forwards the call through a delegate. This includes calls to patch methods that are a `DynamicMethod`.

Harmony offers a stand-in in two steps:

1. The first stand-in is collectible, if the runtime supports a collectible `AssemblyLoadContext`. It stays alive as long as its patch method is alive. If your host imports a patch method directly, the host owns the lifetime of that patch method.
2. If your module cannot reference a collectible assembly, return `0` for that stand-in too. Harmony then offers a permanent stand-in that stays for the lifetime of the process.

Permanent stand-ins are reused where that is possible:

- The permanent stand-ins for generated closed helpers reuse one delegate field for each combination of original, helper site and signature. A successful installation updates that field after your installer has returned. If the new body can already run before that, it still sees the previous delegate for a moment. A failed installation keeps the previous delegate. Older bodies that call the same stand-in also see the delegate of the latest successful installation.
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

## Access checks

The runtime still checks access for the calls in an installed body. A host that uses hot reload or ReJIT must account for two things: private patch methods, and Harmony's internal `GenericFamily` helpers for guards and conversions. Public patch methods alone do not solve the access to those internal helpers.

The module host in the tests emits `IgnoresAccessChecksTo` attributes for its references. The hot reload tests run in an assembly that is a friend of Harmony, and most of them use patch methods that their originals can access. One test installs a call to a private patch method of another assembly. The runtime accepts the installation, and the call then throws a `MethodAccessException`. So do not expect that an arbitrary application module can call private patch methods or internal helpers. For your own host, check that the target method can access every member that the installed body calls. Where the normal access rules forbid the call to a static patch method, your importer can return `0` for it. Harmony can then offer a public [stand-in](#refused-calls-and-stand-ins). For every other call that the access rules forbid, the host runtime or the target module needs a mechanism to ignore those access checks.
