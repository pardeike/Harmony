# What's new in v3

<div id="whats-new"></div>

These guides describe Harmony 3 and its new APIs on the `v3` branch. If you use Harmony 2, read the [2.x documentation](https://harmony.pardeike.net/v2/).

Harmony 3 keeps the patch types that you know from Harmony 2. This page lists what is new.

## Patch inside a method with Infix

The biggest addition is the Infix. It is a prefix, postfix or finalizer for one operation inside a method, instead of for the whole method. The operation can be a call, a property access, a field read or write, the creation of an object or the loading of a constant. Other callers of the same member are not affected by your Infix.

[!include[Infix operation scope](../includes/infix-scope.md)]

Start with the [working example](patching-infix.md#a-working-example). After that, have a look at the [recipes and instruction edits](patching-infix-authoring.md) and the [limits](patching-infix-limits.md).

## Work with generated bodies

The code of an iterator or an async method usually runs in a method that the compiler generated. An Infix can follow it there:

- `InfixOuterBody.Auto` makes an Infix search the generated body of a supported iterator or async method.
- `ArgumentMode.Captured` gives you the live variables that the compiler captured.
- `ArgumentMode.Persistent` keeps a value of your patch across suspensions, for one execution.

Read [Iterators and async methods](patching-infix-async.md) to see how this works. The [limits](patching-infix-async.md#rules-and-limits-for-persistent-values) list the supported compiler protocols and the cleanup rules.

## .NET 11 support

In .NET 11, the runtime can run an async method without a state machine from the compiler. Harmony 3 can [patch such runtime-async methods](patching-edgecases.md#runtime-async-in-net-11). An ordinary postfix sees the `Task` or `ValueTask` that the method returns. A transpiler or an Infix can change the work that runs after an `await`.

## Injections are checked when you patch

Harmony 3 looks at the parameters of your patch methods at the moment you apply them. If it can prove that an injection cannot work, it rejects the patch right away, and the error names the parameter and the reason. See [Injected values](patching-injections.md#patch-time-checks-in-harmony-3).

## Host Harmony in a runtime

This one is for you if you maintain a runtime, a game engine or a mod loader. Normally, Harmony redirects each call of an original to the patched copy that it has built. This redirect is called a detour. A runtime that can replace method bodies can now install Harmony's patched body itself and needs no detour. For that, the runtime registers up to three parts with `MethodBodyPatching`: a check that says which methods it accepts, a reader for the unpatched method body and an installer. With an installer, a generic definition that the runtime accepts gets one body for all instantiations. Methods that it declines keep the detour.

Read [how to host Harmony](hosting.md) for the complete contract. If you write patches for a generic method under such a host, read the [rules for generic patch methods](hosting-generics.md#generic-patch-methods).

## Runtime detection

`AccessTools.IsNetCoreRuntime` is now true on .NET Core 3.x and on .NET 5 or later. Before, it was false on all of them. `AccessTools.IsNetFrameworkRuntime` is no longer true on .NET Core 3.x. Both are false on Mono. If your mod uses these properties to choose a code path, check that path again.

## Match property access

`CodeMatch.GetsProperty` and `CodeMatch.SetsProperty` match a call to the getter or the setter of a property. They take a `PropertyInfo` or a lambda such as `() => default(MyClass).MyProperty`. If you need the property itself, `SymbolExtensions.GetPropertyInfo` returns it from such a lambda. See [CodeMatcher](patching-transpiler-matcher.md#match-fields-and-properties).

## Stack validation

A transpiler can produce IL where two paths reach the same instruction with different stack depths. On .NET Core and .NET 5 or later, Harmony normally writes the method body itself. When it does, it now rejects such a patched method. Some runtimes accept such IL. If yours does, set `HARMONY_VALIDATE_STACK=0` before starting the application, or set `Harmony.ValidateStack = false` in your code. If the environment variable sets a value for the check, it takes precedence over the property. See [stack validation](patching-transpiler-codes.md#stack-validation).

## Earlier: Harmony 2

The following is the original overview of changes from 1.2.0.1 to Harmony 2, retained for reference.

#### New

- CI/CD with GitHub Actions
- Switched to `MonoMod.Core` for shared low-level patching with the MonoMod project
- Works with more .NET versions
- Inline prevention for Mono
- 4th patch type: `Finalizer` - for handling and manipulating exceptions
- Reverse Patching (original onto one of your stub methods)
- Convenience extension methods for `CodeInstruction`
- Selective debug log with `[HarmonyDebug]` annotation - works even with future changes of the method
- `Prepare`/`Cleanup` will be called even with exceptions during patching
- Cleanup can now receive and return the current Exception during patching
- Better exception reporting with `HarmonyException`
- Automatic documentation generated to `https://harmony.pardeike.net`
- AccessTools has methods for declared members
- `FastAccess` now deals with generics
- `Manipulator` transpiler helper
- Get IL code from a method
- Support for IL InlineSignature (patching methods with CALLI)

#### Fixed

- Priority field spelling
- `Traverse` can handle static members
- Methods returning struct types are now patchable
- Main API is now properly divided into static/instance methods
- `HarmonyMethod` and other high-level APIs throw on null input
- Patch sorting
- DeepCopy works with nullable types
- Patch annotations API cleaned up
- `FieldRef` covers more cases and is simplified
- `__result` assignability checks
- Handling `__state` without Prefix
- Debug log writes out full type names
- Documentation now uses compiled code snippets for correctness
- `Traverse` works with inherited fields, properties, and methods

#### Changes

- Removed Self-patching
- Renamed `Add()` extension on `IEnumerable<T>` and `T[]` to `AddItem()` to avoid conflicts
- `HarmonyInstance` is now called `Harmony` and `Harmony` namespace is now called `HarmonyLib`
