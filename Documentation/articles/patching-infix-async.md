# Iterators and async methods

An iterator method with `yield` or an async method with `await` looks like one method in C#. For the runtime, it usually is not. The compiler moves your code into a hidden type, called a state machine, and its method `MoveNext`. The method you see only creates that state machine. An async method also starts it right away. After that, `MoveNext` is called once for each step. A step runs up to the next `yield`, or up to the next `await` that has to wait.

For an [Infix](patching-infix.md), this changes three things:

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

One more thing matters when you inspect or unpatch. If `Auto` selected `MoveNext`, the patches are on that generated method and not on the method you see. A processor and an unpatch by owner find the generated method automatically. If you inspect or unpatch a method directly, pass the generated method. See [automatic body selection](patching-infix-limits.md#automatic-body-selection-is-opt-in).

## Read and change captured variables

In a state machine, an argument like `limit` is no longer an argument. The compiler stores it in a field so that it survives from step to step. With `ArgumentMode.Captured`, you get that live variable by the name it has in the source code:

[!code-csharp[generated](../examples/patching-infix.cs?name=generated)]

Without the patch, `Sequence.Count(5)` yields `5, 4, 3, 2, 1`. With the patch, it yields `5, 1`. When the prefix runs for the first time, the argument of the first `Visit` call is already evaluated, so the first value stays `5`. But the prefix also sets the live `limit` to `1`, and that changes the next iteration.

A few rules apply:

- Captured lookup works only in an Infix, and only when you ask for it with `ArgumentMode.Captured`. The name is case-sensitive.
- With `[HarmonyOuter]`, Harmony looks for the variable in the generated outer body, as in the example. Without it, Harmony uses the generated receiver or the closure arguments of the inner call.
- If a variable is missing or ambiguous, or if the compiler optimized it away, Harmony cannot recover it.
- A captured variable survives a `yield`. Harmony's ordinary `__state` and `__var_name` locals do not. They start again with each call of `MoveNext`.

## Keep your own values across await and yield

That last rule is the third problem. Sometimes you want a value of your own that belongs to the whole async call or the whole enumeration, for example a counter. An ordinary `__var_name` local forgets it at the next step.

For this, use `[HarmonyOuter, HarmonyArgument("name", ArgumentMode.Persistent)]`. Think of it as a local variable of the whole execution. It starts with its default value and survives each suspension. Each call and each enumerator has its own value, also when several of them run at the same time.

[!include[State across suspensions](../includes/persistent-state.md)]

The following patch numbers the visits. Apply it alone, without the patch from the section above, because both change the same method. It then makes `Sequence.Count(3)` yield `1, 2, 3` instead of `3, 2, 1`. If you enumerate again, the numbers start at `1` again:

[!code-csharp[persistent](../examples/patching-infix.cs?name=persistent)]

Here is how you use it:

- The name belongs to your patch class. Prefixes, postfixes and finalizers in that class can share the value. All of them must agree on its type and its lifetime.
- Use a value parameter to read the value. Use `ref` or `out` to replace it.
- Use several names for several values.
- It works the same way in an async method that you select with `OuterBody = InfixOuterBody.Auto`, also for calls on both sides of an `await`.
- In an ordinary synchronous method, the value lives for one call.

Harmony releases the values that it stored when the execution completes, when it fails, when its cancellation has finished or when the iterator is disposed. It also releases them when you remove the last persistent patch from that body. Harmony does not call `Dispose` on the objects that you store.

Persistent values have a cost and some limits. Harmony supports specific compiler protocols, and changing patches while an execution is suspended has its own rules. See [persistent-state limits](patching-infix-limits.md#persistent-state-follows-one-generated-execution).

[note]: ../images/note.png
