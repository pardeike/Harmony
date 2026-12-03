# Patch an operation

<div id="infix"></div>

A prefix or a postfix works on a whole method. Sometimes that is too much. You only want to change one thing that happens **inside** a method: one call that it makes, one field that it reads or one object that it creates. In Harmony 2, that was a job for a transpiler.

An Infix is a prefix, postfix or finalizer that you apply to such an operation instead of to a whole method. You write it like the patches you already know, and Harmony places it around the operation you select. It is commonly used to:

- change the arguments or the result of one call inside a method
- skip one call without skipping the rest of the method
- replace a value that a method reads from a field, a property or a constant
- handle an exception from one call and let the method continue

An Infix applies only inside the method you patch. Other methods that use the same member are not affected. That is the difference to a patch on the called method itself, which changes it for every caller.

These pages use two terms. The method that contains the operation is the **outer method**. For a call, the method that is called is the **inner method**.

[!include[Infix operation scope](../includes/infix-scope.md)]

## A working example

Here is a method `Outer.Run` that calls `Helper.Decide`. The patch class `DecidePatch` changes that one call:

[!code-csharp[example](../examples/patching-infix.cs?name=example)]

A few things are new here:

- `[HarmonyPatch]` on the class names the outer method, as it does for an ordinary patch class.
- `[HarmonyInfix]` on each patch method names the operation inside the outer method. Here it is the call to `Helper.Decide(string)`.
- `[HarmonyPrefix]` and `[HarmonyPostfix]` say what kind of patch each method is.
- `value` and `__result` belong to the call to `Decide`. `[HarmonyOuter] int mode` reads the argument `mode` of the outer method `Run`.

You apply the patch class with your Harmony instance:

[!code-csharp[install](../examples/patching-infix.cs?name=install)]

After that, `Outer.Run("hello", 1)` adds these lines to `Events`:

```text
high priority
low priority: True
call: hello.
postfix: True, True
```

The prefix `Before` runs first because it has the higher priority. It adds a dot to the argument. Then the prefix `Observe` runs. After that, `Decide` runs and receives `"hello."`. The postfix `After` runs last and sees the result.

For `Outer.Run("hello", 0)`, the prefix `Before` sets the result itself and returns `false`. That skips the call to `Decide`, but not the rest of `Run`. The prefix `Observe` still runs, because it returns nothing and only takes a `bool` by value. The postfix `After` runs too, because postfixes also run after a skip:

```text
high priority
low priority: False
postfix: False, False
```

## Selecting calls

An Infix needs two targets. The first target is the outer method. You select it on the patch class as you do for any other patch, with `[HarmonyPatch]`, `TargetMethod` or `TargetMethods`. The second target is the operation inside the outer method. You select it with `[HarmonyInfix]` on each patch method. Harmony also has to know whether that method is a prefix, a postfix or a finalizer. As always, you tell it with the name of the method or with an attribute such as `[HarmonyPrefix]`. Do not put `[HarmonyPatch]` on that patch method too.

For a call, `[HarmonyInfix]` takes the declaring type and the name of the inner method. Add the argument types that are needed to identify an overload. For `ref`, `out` and pointer parameters, use the usual `ArgumentType[]` variations.

An Infix patch method must be static and non-generic, and its class must be non-generic too. Dynamic patch methods and patch factories are not supported.

<div id="exact-targets-and-generic-families"></div>

If the inner method is generic, you can select one construction of it or the whole family. See [exact targets and generic families](patching-infix-limits.md#exact-targets-and-generic-families).

### Choosing between several matches

A method can contain the same call several times. Each of them is a match. Without `Positions`, your patch applies to all matches. With `Positions`, you choose:

- Omitted or empty: all matches.
- `Positions = new[] { 2 }`: the second match.
- `Positions = new[] { -1 }`: the last match.
- A position that you repeat still selects its match only once.

Positions start at one, so `0` is invalid. Setting `Positions = null` explicitly is invalid too. Patching fails if a position is outside the matches, or if the outer method contains no match at all.

Harmony counts the matches in the instructions that the ordinary transpilers have produced, before it inserts any Infix. All Infixes count in those same instructions, so another Infix cannot shift your positions. A game update or a transpiler can. See [Be careful with indices](patching-infix-limits.md#be-careful-with-indices).

### Properties, fields, constructors, and literals

So far, the operation was a call. An Infix can also select a property access, a field read, a field write, the creation of an object and the loading of a constant. Use one of these forms of `[HarmonyInfix]` on your prefix, postfix or finalizer:

```csharp
[HarmonyInfix(typeof(Thing), "Value", InnerTargetKind.Getter)]
[HarmonyInfix(typeof(Thing), "Value", InnerTargetKind.Setter)]
[HarmonyInfix(typeof(Thing), "count", InnerTargetKind.FieldRead)]
[HarmonyInfix(typeof(Thing), "count", InnerTargetKind.FieldWrite)]
[HarmonyInfix(typeof(Thing), InnerTargetKind.Constructor)]
[HarmonyInfix("Missing value", Positions = new[] { -1 })]
```

For an indexer, the argument types describe the index parameters and not the value of the setter. For a constructor, no argument types mean the parameterless constructor.

Each kind of operation has different things that you can inject:

| Operation | Arguments | Result and instance |
| --- | --- | --- |
| Property access | Accessor arguments | Same as calling the accessor |
| Field read | None | Field value; instance for instance fields |
| Field write | `value` or `__0` | No result; instance for instance fields |
| Construction (`newobj`) | Constructor arguments | New object or struct; no incoming `__instance` |
| Literal load | None | Loaded value; no instance |

For example, `ref int value` changes the value of a field write, and `ref int __result` changes the value of a field read. A postfix on a construction receives the new object through `__result`. If you skip a construction, the object is never allocated. Its arguments have already been evaluated at that point.

A literal selector accepts a non-null `string`, `int`, `long`, `float` or `double`. The type must match, and floating-point values match by their exact bits. Choose a value that is distinctive. A `0` can occur in many unrelated expressions. Also, the compiler can fold a constant from the source code into another value, and then it does not exist in the IL.

## Arguments and scope

An operation can have arguments and an instance. So can the outer method. An Infix can inject from both. Without an attribute, an injection belongs to the operation. With `[HarmonyOuter]`, it belongs to the outer method. In the example above, `ref string value` is the argument of `Decide` and `[HarmonyOuter] int mode` is the argument of `Run`. The result is different. `__result` is always the result of the operation.

There is more to know about this. The page [Infix arguments and state](patching-infix-arguments.md) explains what each injection means in both scopes.

<div id="capture-at-one-operation-use-at-another"></div>

If you need a value from one operation at a later operation, see [capture at one operation, use at another](patching-infix-arguments.md#capture-at-one-operation-use-at-another).

<div id="mutable-argument-arrays"></div>

If you want all arguments at once through `__args`, see [mutable argument arrays](patching-infix-arguments.md#mutable-argument-arrays).

## Ordering, skipping, and exceptions

At an operation, several Infix patches can come together, from your mod and from others. Harmony orders them like ordinary patches, with priorities and with before/after. It orders prefixes and postfixes independently. So the order of the postfixes is not automatically the reverse of the order of the prefixes.

Without before/after rules, prefixes and void postfixes with a high and a low priority run like this:

```text
high prefix → low prefix → call → high postfix → low postfix
```

Postfixes that return a value run after the void postfixes. As with ordinary [pass-through postfixes](patching-postfix.md#pass-through-postfixes), their first parameter receives the previous result. For an Infix, that parameter and the return type must exactly match the result type of the operation. A result type such as `MethodInfo` is valid too.

Skipping works like it does for a whole method. If a prefix returns `false`, Harmony skips the operation and the later prefixes that can affect it. Harmony decides that from the signature of each prefix, following the [ordinary prefix rules](patching-prefix.md#what-a-skip-does-to-other-patches). In the example above, `Observe` still runs. A prefix that takes `string value` would not, also when it only reads it. Postfixes run after the operation, whether it ran or was skipped. An exception stops the remaining prefixes and postfixes.

If you inject `bool __runOriginal` by value, it tells you about this operation. In a prefix, it is `true` as long as no earlier prefix returned `false`, and a later prefix can still skip the operation. In a postfix, it tells you whether the operation ran. It does not tell you whether a patch on the called method skips the body of that method.

### Inner finalizers

A finalizer on an operation runs after the operation, whether it succeeded or failed. If you only want to observe, write a void finalizer that takes `__exception`. A finalizer that returns an `Exception` decides what happens next. Return the same exception to keep it, another one to replace it, or `null` to suppress it.

[!code-csharp[finalizer](../examples/patching-infix.cs?name=finalizer)]

Apply `RecoverPatch` with `CreateClassProcessor(...).Patch()`. After that, `Total("3")` returns `8` as before. `Total("invalid")` returns `5`, because the finalizer suppresses the `FormatException` and sets the result of `Parse` to `0`.

The finalizer covers the prefixes, the call and the postfixes of this one operation. It does not cover the evaluation of the arguments before it, and it does not cover the code of the outer method after it. An exception that is still there after the finalizer reaches the exception handlers of the outer method.

The fine print of ordinary finalizers applies here too. A finalizer can run again when a finalizer throws. See [finalizers can run again and see an earlier result](patching-infix-limits.md#finalizers-can-run-again-and-see-an-earlier-result). That section has an example, and it shows which result a finalizer sees when a postfix throws.

<div id="manual-registration"></div>

## Manual patching

You can also add an Infix without annotations. Create a processor for the outer method and use `AddInnerPrefix`, `AddInnerPostfix` or `AddInnerFinalizer`. This example adds only `DecidePatch.Before` from the first example:

[!code-csharp[manual](../examples/patching-infix.cs?name=manual)]

There are two ways to tell Harmony the operation. If you pass a `MethodInfo`, Harmony reads the `[HarmonyInfix]` from that patch method. If you pass a `HarmonyMethod`, you can set its `innerMethod` or `innerTarget`. If you describe the operation in more than one of these places, all of them must select the same operation and the same positions. For a property, a field or a constructor, create an `InnerTarget` from it. For a literal, use `InnerTarget.Constant(value)`.

Harmony reads these objects when you call `Patch()`. Until then, a change to them still counts. After that, it has no effect on the patch.

![note] Every `AddInner...` call **adds** a patch, also when you pass the same method again. It does not replace an existing one. A processor keeps its configuration. So if you call `Patch()` on it again, it adds all its patches a second time. Unpatching by method or by owner removes all matching patches.

<div id="special-cases"></div>

## Supported calls and failures

This section says what an Infix can select. For the special cases of selecting and patching an operation, see [Limits and unusual cases](patching-infix-limits.md).

An Infix leaves the call as it is. Normal `call` and `callvirt` instructions keep their dispatch behavior, and patches on the called method still run. Calls on concrete structs work too, including `constrained.` instance calls.

Some operations cannot be selected, for example indirect calls (`calli`), tail calls and the `base(...)` call of a constructor. See the [list of operations that you cannot select](patching-infix-limits.md#operations-that-you-cannot-select).

If patching a method fails, the previous state of that method stays in place. Harmony does not apply a part of its patches. A patch class with several originals patches them one after the other, so the originals that were already done keep their patches. And when you inspect or unpatch a method, that includes all three kinds of Infix patches.

If several copies of Harmony run in one process, see [several copies of Harmony](patching-infix-limits.md#several-copies-of-harmony).

## Iterators and async methods

The code of an iterator or an async method usually does not run in the method you see. The compiler moves it into a generated method. This has its own page: [Infix in iterators and async methods](patching-infix-async.md).

<div id="generated-bodies-and-captured-variables"></div>

An Infix can follow the code into the generated method and read the variables that the compiler captured. See [select the generated body](patching-infix-async.md#select-the-generated-body) and [read and change captured variables](patching-infix-async.md#read-and-change-captured-variables).

<div id="keep-patch-owned-values-across-await-and-yield"></div>

An Infix can also keep its own values across `yield` and `await`. See [keep your own values across await and yield](patching-infix-async.md#keep-your-own-values-across-await-and-yield).

## Optional patch-body inlining and authoring recipes

With `[HarmonyInline]`, you ask Harmony to copy the body of a small patch method into the patched method instead of calling it. If Harmony cannot inline a body, it keeps the normal call. To see the reason, turn on patch debugging or `Harmony.DEBUG`.

Inlining can change stack traces, and it is not a promise of faster code. Measure it. Harmony does not inline a patch method that has Harmony patches itself. If you patch it later, remove your Infix and apply it again. The outer method then calls the patched method.

For groups of patches that you add and remove together, and for `CodeMatcher` examples, see [recipes and instruction edits](patching-infix-authoring.md). The public `InlineSignature` helps a transpiler to inspect a `calli` signature. It does not make function pointers targets for an Infix.

[note]: ../images/note.png
