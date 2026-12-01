# Limits and unusual cases

<div id="infix-odd-cases-and-limits"></div>

An Infix selects compiled operations, not C# expressions. See the [Infix guide](patching-infix.md) for registration and signatures. These fragments need static, non-generic patch classes, target attributes, and imports.

## Adding another patch

Separate `Patch()` calls add registrations, even with the same owner. Both forms install targeted `HarmonyMethod` objects `a` and `b`:

```csharp
harmony.CreateProcessor(outer).AddInnerPrefix(a).Patch();
harmony.CreateProcessor(outer).AddInnerPrefix(b).Patch();
// Or accumulate both before installing:
harmony.CreateProcessor(outer).AddInnerPrefix(a).AddInnerPrefix(b).Patch();
```

All `AddInner...` methods append. Calling `Patch()` again installs the pending lists again. Ordinary `AddPrefix` has one slot, so adding twice before installation keeps only the second.

## A captured result can later be replaced

All void postfixes run before returning postfixes, which chain replacement results.

```csharp
static void RememberPrice(int __result,
    [HarmonyOuter] out int __var_unitPrice)
    => __var_unitPrice = __result;

static int Discount(int price)
    => price / 2;
```

At the same call, the capture keeps the original price while the outer code receives the discounted one. For an object result, the capture saves a reference, not a clone, so later edits to that object remain visible.

Even `Priority.Last` cannot move this capture past returning postfixes. Capture at a later operation or coordinate with the other patch author.

## A field expression may take an address

```csharp
class Counter
{
    public int count;
    public int Read() => count;
    public string Text() => count.ToString();
}
```

`Read` loads the value. `Text` may take its address. `FieldRead` selects `ldfld` and `ldsfld`, not `ldflda` or `ldsflda`.

Struct instance fields are unsupported because their receivers can be values or addresses. Struct static fields and supported method calls work. Property targets select accessor calls, not the fields inside them.

## Be careful with indices

`Positions = new[] { 2 }` selects the second match, not instruction number two. `-1` selects the last match. This applies to every operation kind.

Positions count after ordinary transpilers, before any Infix code. Other Infixes, inlined callbacks and finalizer helpers do not shift them.

```csharp
Total(); // Match 1
Total(); // Match 2: Positions = new[] { 2 } selects this call
Total(); // Match 3
```

The first Infix can skip its call or call `Total` again. The second still selects the original second call. Rebuilds start from the original method and rerun its transpilers.

Source or transpiler updates can change what a position means without causing an error. Review targets after updates. If surrounding instructions identify your match, use a transpiler with `CodeMatcher` and explicit checks.

## Literal positions count instructions

```csharp
for (var i = 0; i < 10; i++)
    Console.WriteLine("marker");
```

This is one load, repeated ten times. Position `1` selects every execution; position `2` is not the second iteration.

Literals match compiled values after transpilers. `2 * 3` can become one `6` load, and common values like `0` may occur elsewhere. Prefer distinctive values; the [position caveats](#be-careful-with-indices) still apply.

## Generic observation and replacement differ

`Container<int>.Use` selects that exact construction. The member on `Container<>` selects all constructions. Your patch signature must fit every match.

```csharp
static void Observe(object __result) => Console.WriteLine(__result);
static int Transform(int result) => result + 1;
```

The observer accepts integer and string results; the transformer requires integers. Returning `object` is not universal. A returning postfix's return type and first parameter must exactly match the result type. Values that cannot be boxed, such as `Span<int>`, need typed observations.

## Inner arguments are already evaluated

For `Inner(value)`, an Infix's `ref int value` changes the captured argument, not the outer variable. If `Inner` itself takes `ref int value`, the patch and callee write the original storage.

`[HarmonyOuter]` selects the containing method's scope, with no fallback for missing names. To bind a real argument named `__result`:

```csharp
static void Before(
    [HarmonyArgument("__result", ArgumentMode.Original)] int innerValue,
    [HarmonyOuter, HarmonyArgument("__result", ArgumentMode.Original)] int outerValue)
    => Console.WriteLine(innerValue + outerValue);
```

Names are case-sensitive. Without `ArgumentMode.Original`, Harmony's special injection names still apply.

## An argument array is writable without `ref`

```csharp
static void Edit(object[] __args) => __args[0] = 7;
static void Observe(int value, bool __runOriginal)
    => Console.WriteLine($"{value}: {__runOriginal}");
```

`Edit` writes back the first argument. Use typed values to observe arguments, though passing a mutable object by value still allows mutation.

After a prefix returns false, Harmony skips later prefixes according to their signatures. `Observe` is exempt. A void return alone is not enough; argument arrays and writable parameters affect that classification.

## Outer captures keep the last value in that invocation

An outer local such as `__var_unitPrice` starts at its default each invocation. Each write replaces it. A loop iteration that skips the writer can leave the previous iteration's value, so reset or check captures as needed.

Inner `__state` resets on each operation. Recursive and concurrent invocations have separate locals. In iterator/async `MoveNext`, outer locals last one invocation, not across suspension.

## Persistent state follows one generated execution

`[HarmonyOuter, HarmonyArgument("name", ArgumentMode.Persistent)]` explicitly extends a named slot across `await` and `yield`. It requires an Infix and a heap-storable value: ordinary objects and structs work; pointers, byref-like structs such as `Span<T>`, and open generic storage do not. `ref int` is supported because it refers to the stored `int`, rather than storing a managed reference.

In a .NET 11 runtime-async body, one invocation continues across awaits. Its outer locals and persistent slots survive suspension. An invocation already in progress finishes with the patch generation it entered. [Runtime async in .NET 11](patching-edgecases.md#runtime-async-in-net-11)

In a classic state machine, persistence follows the recognized generated `MoveNext` body. It does not automatically follow calls into lambdas, local functions, or separate iterator cleanup helpers. For an ordinary method, its lifetime is one invocation. Installing a patch after an execution has started begins with default state at its next patched body entry; removing and reinstalling persistence starts fresh. A compatible rebuild preserves suspended state. If a replacement patch changes a slot's type, that slot starts at the new type's default on its next binding; an already executing wrapper can finish with its original typed storage.

Classic async persistence adapts the public `AwaitOnCompleted` / `AwaitUnsafeOnCompleted` and awaiter completion interfaces. It preserves the original builder, state-machine type, task, and awaiter's result handling. Standard Task, ValueTask, async void, pooled ValueTask builders, and notification-only awaiters have focused coverage. A custom builder must honor those public contracts without depending on a specific concrete awaiter type. Extra generic constraints are rejected during installation; arbitrary custom behavior or a future compiler using a different protocol is outside this guarantee. Infixes on the builder's suspension or completion bookkeeping cannot be combined with persistent state; select the work surrounding those operations instead.

Iterators must be reference types. Synchronous iterator disposal gets an ordinary Harmony finalizer, visible under the internal owner `Harmony.Infix.PersistentState`; the finalizer is removed with the body's last persistent patch. Do not remove that cleanup owner independently. Async iterators must expose recognizable `AsyncIteratorMethodBuilder.Complete` calls, including their disposal path; an unrecognized completion layout is rejected.

Completion releases Harmony's references; stored objects are not automatically disposed. A still-suspended execution keeps its values. Cancellation only releases them when the method actually observes it and completes. An abandoned enumerator can be collected, even if a slot refers back to it, but a retained, undisposed enumerator intentionally keeps its state. This feature adds allocations and continuation indirection, so keep ordinary `__var_name` locals for values that need only one body invocation.

On the original CLR 2.0 used by .NET 3.5, the weak-table backport cannot collect a cycle from a saved value back to its enumerator. Complete or explicitly dispose those enumerators, or remove their persistent patch. A .NET 3.5 Harmony binary hosted by CLR 4 or modern Mono uses that runtime's native weak table and has the normal collection behavior. Use the corresponding CoreCLR asset on .NET Core / .NET 5 and later; this feature does not make the net35 DLL a substitute for it.

Persistent state requires envelope version 4 or later. A runtime-async target requires version 6. Earlier Infix readers reject it before rebuilding; older engines also reject the declaration marker. This explicit binding mode avoids a new attribute property that an older reader could silently ignore. Existing loader restrictions still apply. Apply updates from different Harmony assemblies one at a time.

## Automatic body selection is opt-in

`[HarmonyInfix(typeof(Helper), "Decide", OuterBody = InfixOuterBody.Auto)]` searches the generated `MoveNext` of a supported iterator or classic async method. Runtime-async and ordinary methods use their declared bodies. Manual registration uses `HarmonyMethod.infixOuterBody`. The default is `Declared`.

Ordinary patches still target the supplied method. Use separate processors if the bodies differ. Resolve `MoveNext` with `AccessTools.StateMachineMoveNext(source)` for `GetPatchInfo` or direct unpatching. These calls do not redirect from the source factory. The installing processor remembers its target; `UnpatchAll(owner)` includes generated bodies.

## Construction has a result, not an incoming object

In `new Widget(NextId())`, `NextId()` runs before the Infix. Skipping prevents allocation and constructor effects, not argument evaluation. The new object is `__result`; there is no incoming `__instance`. Supply a replacement if later code needs one. Base-constructor initialization through `call` is not a `newobj` target.

## Virtual dispatch and exceptions still matter

If the instruction names `Base.Draw`, select that method even when the receiver is a `Derived`. The call still dispatches to its runtime override and runs that method's Harmony patches.

Postfixes run after normal or skipped operations. An exception stops remaining postfixes. Finalizers cover the prefix/operation/postfix pipeline and can preserve, replace, or suppress `__exception`. They also run on success, with a null exception. Suppression does not resume postfixes; supply `__result` if the operation produced none.

Receiver and argument evaluation happen before this protection. Outer handlers and finalizers still apply, but do not receive exceptions already caught or suppressed.

### Finalizers can run again and see an earlier result

This throws on success, then runs again with the unsuppressed exception:

```csharp
static void Finish(Exception __exception)
{
    if (__exception is null) throw new InvalidOperationException();
}
```

Returning postfixes commit only when their whole phase succeeds. If the operation returns `1`, postfix A returns `2`, and B throws, a suppressing finalizer sees `__result == 1`. Execution resumes with `1` unless the finalizer changes it.

## Indirect-call signatures use a historical convention mapping

`InlineSignature` describes a `calli` function-pointer call. `PopCount` includes the pointer and any implicit receiver. `PushCount` is zero for void, otherwise one.

Its historical encoding uses `CallingConvention.Winapi` for the default **managed** convention, not the platform's default unmanaged convention. Preserve a parsed operand's convention. For new unmanaged calls, specify the actual convention, such as `Cdecl` or `StdCall`; do not copy `Winapi` from native interop.

This does not make `calli` an Infix target or remove function-pointer import restrictions.

## Assemblies that look identical to the loader

Two different `Patch.dll` files can advertise the same name and version. Direct generated calls can retain exact method objects, but generated assemblies may need names to resolve dependencies. Exception-handling wrappers can use that path.

If a wrapper would bind the wrong copy, or needs both indistinguishable identities, installation fails and the previous patch stays active. Framework/Mono rejects competing loaded identities for these wrappers. Give independently loaded builds distinct names or versions.

Loading the same target/patch binary twice, or losing its assembly, can make a saved Infix record unrebuildable. You can still inspect and remove its owner through the normal APIs. Harmony validates surviving records instead of guessing. Malformed stored data remains an error.
