# Recipes and instruction edits

<div id="infix-and-instruction-edits"></div>

An Infix puts a prefix, a postfix or a finalizer around an operation. Some changes do not have that shape. If you want to insert, replace or remove instructions that follow a pattern, use a [transpiler](patching-transpiler.md) with a [CodeMatcher](patching-transpiler-matcher.md). This page has a recipe for each of the common edits. After the recipes, it shows how you add an Infix without annotations, how you add and remove a group of Infix patches, and how you inline a small patch method.

You can use both on the same method, so it helps to know the order. The transpilers run first, in their usual order. An Infix selects its operation from their finished output, and only then inserts its own code. Even a transpiler with `Priority.Last` runs before every Infix.

All examples on this page are compiled and tested. The recipes come from [one example file](https://github.com/pardeike/Harmony/blob/v3/Documentation/examples/patching-infix-authoring.cs), which you can add to a project to run them. The examples for manual patching and inlining at the end come from the [example file of the Infix guide](https://github.com/pardeike/Harmony/blob/v3/Documentation/examples/patching-infix.cs). The recipes use a small class `Probe` with a few static methods: `Tick()`, `Before()`, `After()`, `Replacement()`, `Enter()` and `Exit()`. Each of them takes no arguments, returns nothing and records its name. Two helpers keep the recipes short. `Recipes.Method(name)` finds a method of `Probe`, and `Recipes.Call(name)` creates the instruction that calls it.

## Scope of these examples

The recipes are made for simple method bodies. They refuse a body that has exception regions, or that uses instruction prefixes such as `constrained.` and `tail.`:

[!code-csharp[scope](../examples/patching-infix-authoring.cs?name=scope)]

Such bodies need more care. You have to keep the exception regions, the branch destinations and the instruction prefixes correct. It is not enough to move every exception marker onto an instruction that you insert. If Infix supports the operation, use an Infix and let Harmony handle this.

## Insert before and after a match

This recipe surrounds the first call to `Tick` with a call to `Before` and a call to `After`. Take the method `Probe.ThreeCalls`, which calls `Tick` three times. Without the transpiler, a call to it records `tick, tick, tick` in `Probe.Events`. To try the recipe, apply it to that method:

```csharp
harmony.Patch(Recipes.Method(nameof(Probe.ThreeCalls)),
	transpiler: new HarmonyMethod(typeof(Recipes), nameof(Recipes.AroundFirst)));
```

After that, a call records `before, tick, after, tick, tick`. This is the transpiler:

[!code-csharp[around](../examples/patching-infix-authoring.cs?name=around)]

Look at `MoveLabelsFrom`. It moves the labels from the `Tick` call to the `Before` call. So a branch that jumped to `Tick` now arrives at `Before` and runs it too. `After` runs only when `Tick` returns normally. A branch to the instruction after the call still bypasses the pair. `Before` and `After` take no arguments and return nothing, so they leave the values on the stack alone.

## Replace or remove an operation

This recipe replaces the first call with a call that has the same stack behavior:

[!code-csharp[replace](../examples/patching-infix-authoring.cs?name=replace)]

`Set` replaces the opcode and the operand of the instruction but keeps its labels. You remove the call in the same way, with a `nop`:

[!code-csharp[delete](../examples/patching-infix-authoring.cs?name=delete)]

This works because `Tick()` is static, takes no arguments and returns nothing. For any other call, the replacement must account for its arguments and its result. An instance call also takes its object from the stack. The `nop` stays in place, so the old branch destination still exists.

## Require enough matches

This recipe fails if it finds fewer than two calls to `Tick`. If there are enough, it replaces every match:

[!code-csharp[minimum](../examples/patching-infix-authoring.cs?name=minimum)]

Be aware of what this number means. It counts the instructions at the moment when this transpiler runs. It does not count the final matches of an Infix. A call inside a loop counts once. A later transpiler can still change the body. And enough matches do not prove that they still mean the same thing after an update.

## Process at most N matches

This recipe changes the first two matches and leaves the rest alone:

[!code-csharp[first](../examples/patching-infix-authoring.cs?name=first)]

It accepts zero matches and one match too. If you want to *reject* more than two matches, count all matches before you change anything.

## Insert at entry and normal exits

For code at the entry and the exit of a method, an ordinary prefix and postfix are usually the better choice. A transpiler can do it too:

[!code-csharp[entry-exit](../examples/patching-infix-authoring.cs?name=entry-exit)]

The call to `Enter` goes in front of the first instruction, and the labels stay on that original first instruction. So a loop that jumps back to the start does not run the entry code again. At the exit, it is the other way around. The labels of each `ret` move to the call to `Exit`, so a branch to the `ret` runs it. `Exit` returns nothing, so a return value on the stack stays there.

This covers normal returns only. It does not cover exceptions and exception handlers. If you need to act when the method ends with an exception, use an ordinary finalizer.

## Add an Infix without annotations

You can also add an Infix without annotations. Create a processor for the outer method and use `AddInnerPrefix`, `AddInnerPostfix` or `AddInnerFinalizer`. This example adds only `DecidePatch.Before` from the [first example of the Infix guide](patching-infix.md#a-working-example):

[!code-csharp[manual](../examples/patching-infix.cs?name=manual)]

There are two ways to tell Harmony the operation. If you pass a `MethodInfo`, Harmony reads the `[HarmonyInfix]` from that patch method. If you pass a `HarmonyMethod`, you can set its `innerMethod` or `innerTarget`. If you describe the operation in more than one of these places, all of them must select the same operation and the same positions. For a property, a field or a constructor, create an `InnerTarget` from it. For a literal, use `InnerTarget.Constant(value)`.

Harmony reads these objects when you call `Patch()`. Until then, a change to them still counts. After that, it has no effect on the patch.

![note] Every `AddInner...` call **adds** a patch, also when you pass the same method again. It does not replace an existing one. A processor keeps its configuration. So if you call `Patch()` on it again, it adds all its patches a second time. Unpatching by method or by owner removes all matching patches.

## Install and remove a runtime group

Sometimes you want to switch a set of patches on and off at runtime. Give each group that you want to remove on its own a separate Harmony id:

[!code-csharp[group](../examples/patching-infix-authoring.cs?name=group)]

`RemoveGroup` removes every patch with that id, also on other methods. It leaves the patches of other ids alone.

Installing is not a toggle. If you install the group again, you add its patches a second time. It does not replace the group. Harmony also updates one method at a time. If a later method fails, the methods that were already patched stay patched.

## Inline a small patch method

With `[HarmonyInline]`, you ask Harmony to copy the body of a small patch method into the patched method instead of calling it. Here an inner postfix adds one to the value that `Parser.Parse` returns. It uses the method `RecoveringOuter.Total` from the example for [inner finalizers](patching-infix.md#inner-finalizers):

[!code-csharp[inline](../examples/patching-infix.cs?name=inline)]

Apply `AddOnePatch` on its own with `harmony.CreateClassProcessor(typeof(AddOnePatch)).Patch()`. After that, `RecoveringOuter.Total("3")` returns `9`. If Harmony inlines the postfix, the patched method adds one itself and contains no call to `AddOne`. If Harmony cannot inline a body, it keeps the normal call, and the result is the same. To see the reason, turn on patch debugging or `Harmony.DEBUG`.

Inlining can change stack traces, and it is not a promise of faster code. Measure it. Harmony does not inline a patch method that has Harmony patches itself. If you patch it later, remove your Infix and apply it again. The outer method then calls the patched method.

[note]: ../images/note.png
