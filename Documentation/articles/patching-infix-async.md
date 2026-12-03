# Iterators and async methods

An iterator method with `yield` or an async method with `await` looks like one method in C#. For the runtime, it usually is not. The compiler moves your code into a hidden type, called a state machine, and its method `MoveNext`. The method you see creates the state machine. An async method without `yield` also starts it right away. An iterator, also an async one, starts when you ask for its first element. After that, `MoveNext` is called once for each step. A step runs up to the next `yield`, up to the next `await` that has to wait, or to the end of the method.

When the compiler creates a state machine, this changes three things for an [Infix](patching-infix.md):

- The operation you want to select is in `MoveNext` and not in the method you see.
- The arguments and local variables of that method can live in fields of the state machine.
- Each step is a new call of `MoveNext`. Values that an Infix keeps for one call are gone at the next step.

This page has an answer for each of them. If you are new to Infix, read the [Infix guide](patching-infix.md) first.

## Select the generated body

By default, an Infix searches the method that you name as the outer method. To let it search the code that the compiler generated, set `OuterBody = InfixOuterBody.Auto` on `[HarmonyInfix]`. If you patch manually, set `infixOuterBody = InfixOuterBody.Auto` on the `HarmonyMethod`.

With `Auto`, Harmony searches the generated `MoveNext` of a supported iterator or async method. For an ordinary method, it searches the declared body. The same is true for a [runtime-async method](patching-edgecases.md#runtime-async-in-net-11) in .NET 11, which has no state machine. There, `Auto` finds the operations after an `await` too.

`Auto` selects one body. It does not select the helper methods of that body, and it does not follow the whole call graph.

![note] A finalizer on a call that returns a task handles an exception that the call throws synchronously. It does not handle a failure that the task reports later.

You can also name a generated method yourself. Use `AccessTools.StateMachineMoveNext`, `AccessTools.LocalFunction` or `AccessTools.Lambdas` for that. Be careful with lambdas, because their order is not a stable identity across builds.

One more thing matters when you inspect or unpatch. If `Auto` selected `MoveNext`, the patches are on that generated method and not on the method you see. If you inspect or unpatch a method directly, pass the generated method. There are easier ways to remove the patch. After manual patching, keep the `PatchProcessor` that applied the patch, because it remembers the generated method. A call like `processor.Unpatch(HarmonyPatchType.InnerPrefix, harmony.Id)` then removes your inner prefixes from it. For a patch class, call `harmony.CreateClassProcessor(typeof(MyPatch)).Unpatch()`. Harmony then selects the targets again from the class. `UnpatchAll` with your Harmony id finds the generated method too. See [automatic body selection](patching-infix-limits.md#automatic-body-selection-is-opt-in).

## Read and change captured variables

In a state machine, an argument like `limit` is no longer an argument. The compiler stores it in a field so that it survives from step to step. With `ArgumentMode.Captured`, you get that live variable by the name it has in the source code:

[!code-csharp[generated](../examples/patching-infix.cs?name=generated)]

Without the patch, `Sequence.Count(5)` yields `5, 4, 3, 2, 1`. Apply the patch with `harmony.CreateClassProcessor(typeof(SequencePatch)).Patch()`. After that, it yields `5, 1`. When the prefix runs for the first time, the argument of the first `Visit` call is already evaluated, so the first value stays `5`. But the prefix also sets the live `limit` to `1`, and that changes the next iteration.

A few rules apply:

- Captured lookup works only in an Infix, and only when you ask for it with `ArgumentMode.Captured`. The name is case-sensitive.
- With `[HarmonyOuter]`, Harmony looks for the variable in the generated outer body, as in the example. Without it, Harmony uses the generated receiver or the closure arguments of the inner call.
- If a variable is missing or ambiguous, or if the compiler optimized it away, Harmony cannot recover it.
- A captured variable survives a `yield`. Harmony's ordinary `__state` and `__var_name` locals do not. They start again with each call of `MoveNext`.

## Keep your own values across await and yield

That last rule is the third problem. Sometimes you want a value of your own that belongs to the whole async call or the whole enumeration, for example a counter. An ordinary `__var_name` local forgets it at the next step.

For this, use `[HarmonyOuter, HarmonyArgument("name", ArgumentMode.Persistent)]`. Think of it as a local variable of the whole execution. It starts with its default value and survives each suspension. Each call and each enumerator has its own value, also when several of them run at the same time.

[!include[State across suspensions](../includes/persistent-state.md)]

The following patch numbers the visits. Both patches on this page change the same method, so try them one at a time. Remove the first patch with `harmony.CreateClassProcessor(typeof(SequencePatch)).Unpatch()` and apply this one with `harmony.CreateClassProcessor(typeof(SequencePersistentPatch)).Patch()`. It then makes `Sequence.Count(3)` yield `1, 2, 3` instead of `3, 2, 1`. If you enumerate again, the numbers start at `1` again:

[!code-csharp[persistent](../examples/patching-infix.cs?name=persistent)]

Here is how you use it:

- The name belongs to your patch class. Prefixes, postfixes and finalizers in that class can share the value. All of them must agree on its type and its lifetime.
- Use a value parameter to read the value. Use `ref` or `out` to replace it.
- Use several names for several values.
- It works the same way in an async method that you select with `OuterBody = InfixOuterBody.Auto`, also for calls on both sides of an `await`.
- In an ordinary synchronous method, the value lives for one call.

Harmony releases the values that it stored when the execution completes, when it fails, when its cancellation has finished or when the iterator is disposed. For a state machine that the compiler generated, it also releases them when you remove the last persistent patch from that body. A runtime-async call in .NET 11 that has already started keeps its values until it finishes. Harmony does not call `Dispose` on the objects that you store.

Persistent values have a cost and some limits. Harmony supports specific compiler protocols, and changing patches while an execution is suspended has its own rules. The next section lists them.

## Rules and limits for persistent values

You do not need this section for a first patch. Come back to it when a persistent value does not behave as you expect.

**What you can store.** Persistent state needs an Infix and a value that can be stored on the heap. Ordinary objects and structs work. Pointers, byref-like structs such as `Span<T>` and open generic storage do not. `ref int` is supported, because it refers to the stored `int`. It does not store a managed reference.

**How long a value lives.** That depends on the kind of method:

- In a .NET 11 runtime-async body, one call continues across awaits. Its outer locals and its persistent values survive a suspension. A call that is already in progress finishes with the patches it started with. See [Runtime async in .NET 11](patching-edgecases.md#runtime-async-in-net-11).
- In a classic state machine, the value follows the generated `MoveNext` body that Harmony recognized. It does not automatically follow calls into lambdas, local functions or the separate cleanup helpers of an iterator.
- In an ordinary method, the value lives for one call.

**Changing patches while an execution is suspended.** A runtime-async call in .NET 11 finishes with the body that it started with, so a patch change only affects later calls. A state machine that the compiler generated is different. Its next step runs the new body, and these rules apply:

- A value that a new patch adds starts with its default.
- A compatible rebuild keeps the values that a suspended execution already has.
- If you remove the last persistent patch from that body, Harmony releases the stored values. If you install a persistent patch again later, its values start fresh.
- If a replacement patch changes the type of a value, that value starts with the default of the new type the next time it is injected. A patched method that is executing at that moment can finish with its original typed storage.

**Classic async methods.** Harmony adapts the public `AwaitOnCompleted` / `AwaitUnsafeOnCompleted` methods and the completion interfaces of awaiters. It keeps the original builder, the type of the state machine, the task and the way the awaiter handles its result. `Task`, `ValueTask`, async void, pooled `ValueTask` builders and awaiters that only notify have focused test coverage. A custom builder must honor those public contracts, and it must not depend on a specific concrete awaiter type. Harmony replaces the awaiter with its own, which is a struct that implements the public completion interfaces. If the generic constraints of the builder ask for more than that, Harmony rejects the patch. Arbitrary custom behavior, or a future compiler that uses a different protocol, is outside of this guarantee. If a body uses persistent state, Harmony rejects an Infix on the builder calls that schedule the next step (`AwaitOnCompleted` and `AwaitUnsafeOnCompleted`). For an async iterator, it also rejects an Infix on the `Complete` call of the builder. Select the work around those operations instead.

**Iterators.** An iterator must be a reference type. For the disposal of a synchronous iterator, Harmony adds an ordinary finalizer. You can see it under the internal owner `Harmony.Infix.PersistentState`. Harmony removes it together with the last persistent patch of that body, so do not remove that owner yourself. An async iterator must have `AsyncIteratorMethodBuilder.Complete` calls that Harmony can recognize, also on its disposal path. Harmony rejects a completion layout that it does not recognize.

**Cleanup and memory.** When an execution completes, Harmony releases its references. It does not dispose the objects you stored. An execution that is still suspended keeps its values. A cancellation releases them only when the method actually observes the cancellation and completes. An abandoned enumerator can be collected, even if one of your values refers back to it. But an enumerator that someone keeps and never disposes keeps its values too, and that is intended. Persistent state also adds allocations and an indirection for continuations. So for a value that only needs one call of the body, keep using an ordinary `__var_name` local.

**.NET 3.5.** On the original CLR 2.0 that .NET 3.5 uses, the weak table is a backport. It cannot collect a cycle from a stored value back to its enumerator. Complete those enumerators or dispose them explicitly, or remove their persistent patch. A .NET 3.5 Harmony binary that is hosted by CLR 4 or by a modern Mono uses the native weak table of that runtime and collects normally. On .NET Core and on .NET 5 or later, use the matching CoreCLR build of Harmony. This feature does not make the net35 DLL a substitute for it.

**Older Harmony versions.** Persistent state needs version 4 or later of the format in which Harmony stores its patch information. A runtime-async target needs version 6. A version of Harmony that cannot read the stored format refuses to rebuild the method. A version with Infix support that is older than `ArgumentMode.Persistent` also rejects that declaration. This is why the feature is an explicit `ArgumentMode` and not a new attribute property. An older reader could silently ignore a property. The existing loader restrictions still apply. Apply updates from different Harmony assemblies one at a time.

[note]: ../images/note.png
