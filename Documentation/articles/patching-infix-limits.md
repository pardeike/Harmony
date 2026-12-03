# Limits and unusual cases

<div id="infix-odd-cases-and-limits"></div>

An [Infix](patching-infix.md) selects an operation in the compiled IL code of a method. It does not select a C# expression. Most surprises on this page come from that difference. The compiler decides how an expression becomes instructions, and it does not always decide what you expect.

This is a reference page, so read the [Infix guide](patching-infix.md) first. The code fragments here are shortened. A complete patch also needs a non-generic patch class, the target attributes and the imports. Each patch method must be static and non-generic.

## Adding another patch

Each call to `Patch()` adds patches, also when you use the same owner. Both of the following forms install `a` and `b`. These are two `HarmonyMethod` objects that already contain their targets:

```csharp
harmony.CreateProcessor(outer).AddInnerPrefix(a).Patch();
harmony.CreateProcessor(outer).AddInnerPrefix(b).Patch();
// Or accumulate both before installing:
harmony.CreateProcessor(outer).AddInnerPrefix(a).AddInnerPrefix(b).Patch();
```

All `AddInner...` methods append to a list. If you call `Patch()` on the same processor again, it installs the pending lists again. The ordinary `AddPrefix` is different. It has only one slot, so if you add twice before you patch, it keeps only the second one.

## A captured result can later be replaced

At one operation, all void postfixes run before the postfixes that return a value. The returning postfixes then pass the result from one to the next.

```csharp
static void RememberPrice(int __result,
    [HarmonyOuter] out int __var_unitPrice)
    => __var_unitPrice = __result;

static int Discount(int price)
    => price / 2;
```

Let's say both postfixes are on the same call. `RememberPrice` is a void postfix, so it runs first and captures the original price. `Discount` runs after it. The outer code receives the discounted price, but your capture still holds the original one. If the result is an object, the capture holds a reference and not a clone. Later changes to that object stay visible through it.

Even `Priority.Last` cannot move a void postfix behind the returning postfixes. If you need the final value, capture it at a later operation or coordinate with the author of the other patch.

## A field expression may take an address

```csharp
class Counter
{
    public int count;
    public int Read() => count;
    public string Text() => count.ToString();
}
```

Both methods use `count`, but the compiler can create different instructions for them. `Read` loads the value of the field. `Text` may load the address of the field instead. `FieldRead` selects the instructions that load the value (`ldfld` and `ldsfld`). It does not select the instructions that load the address (`ldflda` and `ldsflda`).

Instance fields of structs are not supported, because their receiver can be a value or an address. Static fields of structs work, and so do the supported method calls. A property target selects the calls to the accessors. It does not select the fields inside them.

## Be careful with indices

`Positions = new[] { 2 }` selects the second match. It does not select instruction number two. `-1` selects the last match. This is the same for every kind of operation.

Harmony counts positions after the ordinary transpilers and before any Infix code. Other Infixes, inlined patch methods and the helpers of finalizers do not shift them.

```csharp
Total(); // Match 1
Total(); // Match 2: Positions = new[] { 2 } selects this call
Total(); // Match 3
```

Let's say one Infix is on the first call and another one is on the second call. The first Infix can skip its call, or it can call `Total` again itself. The second Infix still selects the original second call. When Harmony rebuilds the method, it starts from the original method and runs its transpilers again.

A game update or a transpiler is a different matter. They can change what a position means, and you get no error. So review your targets after an update. If the instructions around your match identify it, a transpiler with `CodeMatcher` and explicit checks is the safer tool.

## Literal positions count instructions

```csharp
for (var i = 0; i < 10; i++)
    Console.WriteLine("marker");
```

This is one instruction that loads the string, and it executes ten times. Position `1` selects every one of those executions. Position `2` is not the second iteration.

A literal matches the compiled value, after the transpilers. The compiler can turn `2 * 3` into one load of `6`, and a common value like `0` can occur in other places. Prefer distinctive values. The [position caveats](#be-careful-with-indices) apply here too.

## Generic observation and replacement differ

`Container<int>.Use` selects exactly that construction. The member on `Container<>` selects all constructions. In that case, the signature of your patch must fit every match.

```csharp
static void Observe(object __result) => Console.WriteLine(__result);
static int Transform(int result) => result + 1;
```

`Observe` takes the result as `object`, so it works for an integer result and for a string result. `Transform` requires integers. You cannot make a returning postfix universal by returning `object`. Its return type and its first parameter must exactly match the result type. Values that cannot be boxed, such as `Span<int>`, need a typed parameter if you want to observe them.

## Inner arguments are already evaluated

For a call `Inner(value)`, Harmony has already evaluated the argument when your Infix runs. A `ref int value` in your patch changes that evaluated argument. It does not change the variable of the outer method. If `Inner` itself takes `ref int value`, your patch and the called method both write to the original storage.

`[HarmonyOuter]` selects the scope of the outer method. If a name is missing there, Harmony does not fall back to the other scope. A real argument can have the name of an injection, such as `__result`. This is how you inject it in both scopes:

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

`Edit` changes the first argument, and Harmony writes it back although the array has no `ref`. If you only want to observe arguments, use typed value parameters as `Observe` does. Keep in mind that a mutable object stays mutable when you receive it by value.

This matters for skipping too. After a prefix returns `false`, Harmony skips later prefixes according to their signatures. `Observe` still runs, because it returns `void` and only takes value types by value. A void return type alone is not enough for that. An argument array or a writable parameter makes a prefix count as one that can affect the operation, so `Edit` is skipped. Harmony decides this from the signature alone. It does not look at what the code of the prefix does.

## Outer captures keep the last value in that invocation

An outer local such as `__var_unitPrice` starts with its default value in each call of the outer method. Each write replaces the value. In a loop, this can surprise you. If one iteration skips the patch that writes, the local still holds the value from the previous iteration. Reset or check your captures where that matters.

Other state behaves differently. The inner `__state` starts fresh at each execution of the operation. Recursive calls and concurrent calls have separate locals. In the `MoveNext` of an iterator or an async method, outer locals last for one call of `MoveNext` and do not survive a suspension.

## Persistent state follows one generated execution

`[HarmonyOuter, HarmonyArgument("name", ArgumentMode.Persistent)]` makes a named value survive `await` and `yield`. The page about [iterators and async methods](patching-infix-async.md#keep-your-own-values-across-await-and-yield) shows how to use it. This section lists its limits.

**What you can store.** Persistent state needs an Infix and a value that can be stored on the heap. Ordinary objects and structs work. Pointers, byref-like structs such as `Span<T>` and open generic storage do not. `ref int` is supported, because it refers to the stored `int`. It does not store a managed reference.

**How long a value lives.** That depends on the kind of method:

- In a .NET 11 runtime-async body, one call continues across awaits. Its outer locals and its persistent values survive a suspension. A call that is already in progress finishes with the patches it started with. See [Runtime async in .NET 11](patching-edgecases.md#runtime-async-in-net-11).
- In a classic state machine, the value follows the generated `MoveNext` body that Harmony recognized. It does not automatically follow calls into lambdas, local functions or the separate cleanup helpers of an iterator.
- In an ordinary method, the value lives for one call.

**Changing patches while an execution is suspended.**

- If you install a patch after an execution has started, that execution begins with default values the next time it enters the patched body.
- If you remove persistent patches and install them again, the values start fresh.
- A compatible rebuild keeps the values of suspended executions.
- If a replacement patch changes the type of a value, that value starts with the default of the new type the next time it is injected. A patched method that is executing at that moment can finish with its original typed storage.

**Classic async methods.** Harmony adapts the public `AwaitOnCompleted` / `AwaitUnsafeOnCompleted` methods and the completion interfaces of awaiters. It keeps the original builder, the type of the state machine, the task and the way the awaiter handles its result. `Task`, `ValueTask`, async void, pooled `ValueTask` builders and awaiters that only notify have focused test coverage. A custom builder must honor those public contracts, and it must not depend on a specific concrete awaiter type. Harmony rejects extra generic constraints when you patch. Arbitrary custom behavior, or a future compiler that uses a different protocol, is outside of this guarantee. You cannot combine persistent state with an Infix on the suspension or completion bookkeeping of the builder. Select the work around those operations instead.

**Iterators.** An iterator must be a reference type. For the disposal of a synchronous iterator, Harmony adds an ordinary finalizer. You can see it under the internal owner `Harmony.Infix.PersistentState`. Harmony removes it together with the last persistent patch of that body, so do not remove that owner yourself. An async iterator must have `AsyncIteratorMethodBuilder.Complete` calls that Harmony can recognize, also on its disposal path. Harmony rejects a completion layout that it does not recognize.

**Cleanup and memory.** When an execution completes, Harmony releases its references. It does not dispose the objects you stored. An execution that is still suspended keeps its values. A cancellation releases them only when the method actually observes the cancellation and completes. An abandoned enumerator can be collected, even if one of your values refers back to it. But an enumerator that someone keeps and never disposes keeps its values too, and that is intended. Persistent state also adds allocations and an indirection for continuations. So for a value that only needs one call of the body, keep using an ordinary `__var_name` local.

**.NET 3.5.** On the original CLR 2.0 that .NET 3.5 uses, the weak table is a backport. It cannot collect a cycle from a stored value back to its enumerator. Complete those enumerators or dispose them explicitly, or remove their persistent patch. A .NET 3.5 Harmony binary that is hosted by CLR 4 or by a modern Mono uses the native weak table of that runtime and collects normally. On .NET Core and on .NET 5 or later, use the matching CoreCLR build of Harmony. This feature does not make the net35 DLL a substitute for it.

**Older Harmony versions.** Persistent state needs version 4 or later of the format in which Harmony stores its patch information. A runtime-async target needs version 6. An earlier Harmony with Infix support rejects such information before it rebuilds, and older versions also reject the marker on the declaration. This is why the feature is an explicit `ArgumentMode` and not a new attribute property. An older reader could silently ignore a property. The existing loader restrictions still apply. Apply updates from different Harmony assemblies one at a time.

## Automatic body selection is opt-in

`[HarmonyInfix(typeof(Helper), "Decide", OuterBody = InfixOuterBody.Auto)]` searches the generated `MoveNext` of a supported iterator or classic async method. For a runtime-async method and for an ordinary method, it searches the declared body. If you patch manually, use `HarmonyMethod.infixOuterBody`. The default is `Declared`.

This choice affects the Infix only. Ordinary patches still target the method that you supply. If the two bodies differ, use separate processors.

Inspection and direct unpatching do not redirect either. `GetPatchInfo` or a direct unpatch on the method you see does not reach the generated method. Resolve `MoveNext` with `AccessTools.StateMachineMoveNext(source)` and use that. The processor that installed the patch remembers its target, and `UnpatchAll(owner)` includes generated bodies.

## Construction has a result, not an incoming object

In `new Widget(NextId())`, `NextId()` runs before your Infix. If you skip the construction, you prevent the allocation and the effects of the constructor. You do not prevent the evaluation of the arguments.

The new object is the `__result` of the operation, and there is no incoming `__instance`. If the code that follows needs an object, supply a replacement. The initialization of a base constructor is a `call` and not a `newobj`, so you cannot select it as a construction.

## Virtual dispatch and exceptions still matter

Select the method that the instruction names. If the instruction names `Base.Draw`, select `Base.Draw`, also when the receiver is a `Derived` at runtime. The call still dispatches to the override of the runtime type, and the Harmony patches of that method still run.

Postfixes run after an operation that completed or was skipped. An exception stops the remaining postfixes. A finalizer covers the prefixes, the operation and the postfixes. It can keep, replace or suppress `__exception`. It also runs on success, and then the exception is `null`. If you suppress an exception, the postfixes that it stopped do not run afterwards. And if the operation produced no result, supply one in `__result`.

The evaluation of the receiver and of the arguments happens before this protection starts. The exception handlers and the finalizers of the outer method still apply. They do not receive an exception that was already caught or suppressed.

### Finalizers can run again and see an earlier result

The following finalizer throws when the operation succeeded. It then runs again, this time with the exception that nobody suppressed:

```csharp
static void Finish(Exception __exception)
{
    if (__exception is null) throw new InvalidOperationException();
}
```

Postfixes that return a value only take effect when all of them succeed. Let's say the operation returns `1`, postfix A returns `2` and postfix B throws. A finalizer that suppresses the exception then sees `__result == 1`. Execution continues with `1`, unless the finalizer changes it.

## Indirect-call signatures use a historical convention mapping

An `InlineSignature` describes a `calli` instruction, which is a call through a function pointer. Its `PopCount` includes the pointer and an implicit receiver, if there is one. Its `PushCount` is zero for void and one otherwise.

For historical reasons, it encodes the default **managed** calling convention as `CallingConvention.Winapi`. Here, that value does not mean the default unmanaged convention of the platform. So keep the convention of an operand that Harmony parsed. For a new unmanaged call, specify the actual convention, such as `Cdecl` or `StdCall`. Do not copy `Winapi` from native interop code.

This does not make `calli` a target for an Infix, and it does not remove the import restrictions for function pointers.

## Assemblies that look identical to the loader

Two different `Patch.dll` files can have the same name and the same version. Often that is not a problem, because generated code can keep the exact method objects when it calls them directly. But generated assemblies may need names to resolve their dependencies. The wrappers for exception handling can use that path.

If such a wrapper would bind to the wrong copy, or if it needs both copies and cannot tell them apart, patching fails and the previous patches stay active. On .NET Framework and Mono, Harmony rejects competing loaded identities for these wrappers. So give builds that are loaded independently distinct names or versions.

A related problem: if the same target or patch binary is loaded twice, or if its assembly is lost, Harmony may not be able to rebuild a saved Infix patch. You can still inspect it and remove its owner through the normal APIs. Harmony validates the patches that remain and does not guess. Stored data that is malformed remains an error.
