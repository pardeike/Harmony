# Reverse patch

<div id="patching"></div>

All other patch types change a foreign method. A reverse patch goes the other way. You write an empty stub method in your own code, and Harmony fills it with the code of the original, or with a part of it. From then on, you call the stub like any other method of yours. Typical use cases are:

- call a private method through a stub that has a known signature
- call the unmodified original implementation
- extract a part of a method with a transpiler

![note] A reverse patch is a frozen copy. It keeps the implementation from the moment you reverse patch. If you want your calls to follow patches that are applied later, use a delegate or reflection instead.

## Defining a reverse patch

To create a reverse patch, add the `[HarmonyReversePatch]` attribute to your stub. Harmony still needs to know which original you mean. So you add the usual patch annotations too.

The signature of the stub must fit the code that Harmony copies into it. Without a transpiler, that means the arguments and the return type of the original. For an instance method, there is a useful fact to remember. An instance method receives its instance as a hidden first argument. So a static stub for an instance method takes that instance as its first parameter, as in the example below. If the original is a method of a struct, declare that first parameter with `ref`.

![note] It is tempting to define the stub as an instance method. Be very careful with that. The copied IL code expects `this` to have the type it was written for. An instance of your unrelated patch class will not work.

[!code-csharp[example](../examples/reverse-patching.cs?name=example)]

Harmony replaces the body of the stub. In this example, the stub throws until you apply the reverse patch. Mark the stub with `MethodImplOptions.NoInlining` so that callers still call it after Harmony replaces its body.

The reverse patch is applied like every other annotated patch, with `harmony.PatchAll(assembly)` for your whole assembly or with `harmony.CreateClassProcessor(typeof(Patch)).Patch()` for this class. If you call `MyTest` before that, you get the `NotImplementedException` of the stub. After that, the call runs the code of `OriginalCode.Test` on the instance that you pass as the first argument. In the example, `originalInstance` stands for an object of `OriginalCode` that you already have, for example from a field of the game. The class is private, so the stub declares it as `object`.

## Types of reverse patches

A reverse patch has one of two types. You choose the type with the argument of the attribute. The default is `Original`, so `[HarmonyReversePatch]` is enough for it.

**Original** copies the unpatched body of the original method into your stub.

**Snapshot** copies the body and applies the ordinary transpilers that are on the original at that moment. It leaves the original's prefixes, postfixes, finalizers and Infixes on the original. Later patches to the original leave your stub unchanged.

Suppose another mod has already changed `Shop.Price` with a transpiler. The original returns `5`, and the transpiler changes that value to `8`. With a snapshot, you copy that change into your stub.

[!code-csharp[example](../examples/reverse-patching.cs?name=snapshot)]

Apply the patch class as usual, for example with `harmony.CreateClassProcessor(typeof(Snapshot)).Patch()`. Now `Snapshot.PriceSnapshot()` returns `8`. With `[HarmonyReversePatch]` alone, the stub returns `5`. If no transpiler is on the original at that moment, a snapshot is the same as the original.

![note] The attribute selects the type only when Harmony applies your patch class. If you create a reverse patcher yourself with `harmony.CreateReversePatcher(original, stub)`, pass the type to its `Patch` method, for example `Patch(HarmonyReversePatchType.Snapshot)`. Without an argument, `Patch()` uses `Original`.

## Changing the content of the original

The real power of a reverse patch shows when you add a **reverse patch transpiler**. It changes the IL code that Harmony copies into your stub. With it, you can cut out just the part of a foreign method that you need.

**Example**
Let's say the original is a long method and somewhere in it, it calculates a checksum. You want that calculation and nothing else. Instead of copying decompiled code into your mod, you reverse patch the method into a stub called `Checksum(...)`. A transpiler removes everything that has nothing to do with the checksum.

To do this, you need to know how IL works, because the code that remains must fit your stub. The [transpiler tutorial](patching-transpiler-tutorial.md) explains IL and its stack. Look at which arguments the remaining code loads and what it leaves on the stack when it returns. That defines your signature. If it loads a string argument and leaves an integer, your stub could be `static int Checksum(string txt)`. If an argument has another position in your stub than in the original, change the instructions that load it.

To define a reverse patch transpiler, you put a transpiler **into** your stub:

[!code-csharp[example](../examples/reverse-patching.cs?name=transpiler)]

In this example, the original first joins the parts of a string and then appends more to it. The transpiler in the stub keeps the code up to the `Join()` and removes the rest. It also changes `ldarg.1` into `ldarg.0`. The original is an instance method, so its string is argument 1. The stub is static, so there the string is argument 0. After the reverse patch is applied, `Patch.StringOperation("ab-cd")` returns `"abcd"`.

[note]: ../images/note.png
