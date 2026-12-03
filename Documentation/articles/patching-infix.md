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

For `Outer.Run("hello", 0)`, the prefix `Before` sets the result itself and returns `false`. That skips the call to `Decide`, but not the rest of `Run`. `Observe` and `After` still run, because they only observe:

```text
high priority
low priority: False
postfix: False, False
```

## Selecting calls

An Infix needs two targets. The first target is the outer method. You select it on the patch class as you do for any other patch, with `[HarmonyPatch]`, `TargetMethod` or `TargetMethods`. The second target is the operation inside the outer method. You select it with `[HarmonyInfix]` on each patch method. Harmony also has to know whether that method is a prefix, a postfix or a finalizer. As always, you tell it with the name of the method or with an attribute such as `[HarmonyPrefix]`. Do not put `[HarmonyPatch]` on that patch method too.

For a call, `[HarmonyInfix]` takes the declaring type and the name of the inner method. Add the argument types that are needed to identify an overload. For `ref`, `out` and pointer parameters, use the usual `ArgumentType[]` variations.

An Infix patch method must be static and non-generic, and its class must be non-generic too. Dynamic patch methods and patch factories are not supported.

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

An operation has its own arguments, its own instance and its own result. So does the outer method. An Infix can inject from both. Without an attribute, an injection belongs to the operation. With `[HarmonyOuter]`, it belongs to the outer method. In the example above, `ref string value` is the argument of `Decide` and `[HarmonyOuter] int mode` is the argument of `Run`.

Harmony evaluates the arguments of the operation once, before the first Infix prefix runs. All patches at that operation share those values. This has a consequence that is easy to miss:

- If the call takes `int value`, a `ref int value` in your patch changes what the call receives. It does not change the variable that the value came from.
- If the call itself takes `ref int value`, your write reaches that original storage.
- To change an argument of the outer method, say so with `[HarmonyOuter] ref int value`.

Here is what each injection means in both scopes:

| Injection | Default inner scope | `[HarmonyOuter]` scope |
| --- | --- | --- |
| Named argument, `__N`, `HarmonyArgument` | Call argument | Outer argument |
| `__instance` | Call receiver | Outer receiver |
| `___field` | Field on the call receiver's type | Field on the outer type |
| `__originalMethod` | Called method or constructor, including generic arguments; unavailable for fields and literals | Outer method |
| `__originalMember` | Called method, constructor, or field; unavailable for literals | Outer method |
| `__args` | Mutable call arguments | Mutable outer arguments |
| `__result`, `__resultRef` | Result or ref-return replacement | Unavailable |
| `__runOriginal` | Whether the operation runs | Unavailable |
| `__state` | The state of this patch class for this execution of the operation | Shared with the `__state` of the ordinary patches in this patch class |
| `__var_N` | Unavailable | Original outer local N |
| `__var_name` | Unavailable | A named local of this patch class for this call of the outer method |
| Harmony delegate | Resolve against the call receiver | Resolve against the outer receiver |
| `__exception` | By-value exception in an inner finalizer | Unavailable |

`[HarmonyOuter]` works only in an Infix. Harmony never falls back to the other scope when it does not find a name in the scope you selected.

The inner `__state` starts fresh each time the operation executes, also in each iteration of a loop. The prefixes, postfixes and finalizers of the same patch class share it at that operation. State and named locals that are shared must have the same type everywhere.

Sometimes a real argument has the name of an injection, for example `__result`. To inject that argument, use `[HarmonyArgument("__result", ArgumentMode.Original)]`. Harmony then looks for an argument with exactly that name in the selected scope. The lookup is case-sensitive and ignores all special names.

### Capture at one operation, use at another

Often a value appears early in a method and you need it later, at a place where it is no longer available. With `[HarmonyOuter] __var_name`, one Infix saves a value and another Infix in the same patch class reads it. Think of it as a local variable that you add to the outer method. You choose the name after `__var_`, and you do not need to know the local variables of the original.

In the following example, `Receipt.Line` looks up a unit price and passes only the total on to `Format`. The patch remembers the unit price when `Lookup` returns. Later, it adds that price to the formatted line:

[!code-csharp[capture](../examples/patching-infix.cs?name=capture)]

With this patch, `Receipt.Line("apple", 3)` returns `apple: 6 (3 x 2)`. `Receipt.Line("pear", 1)` still returns `pear: 5`, because the patch only changes lines with a quantity above one.

Each call of the outer method gets its own named locals, and they start with their default value. If the reading patch can run without the writing patch, handle that default. For more values, use more names.

There are two limits. A postfix that runs later can replace a result that you captured, see [captured results](patching-infix-limits.md#a-captured-result-can-later-be-replaced). And an ordinary patch cannot use these named locals. To share state with an ordinary patch, use its `__state` and inject `[HarmonyOuter] __state` in the Infix. This works when both patches run in the same method body. A [runtime-async method](patching-edgecases.md#runtime-async-in-net-11) in .NET 11 keeps the state of the call and the state of the body apart.

## Ordering, skipping, and exceptions

At an operation, several Infix patches can come together, from your mod and from others. Harmony orders them like ordinary patches, with priorities and with before/after. It orders prefixes and postfixes independently. So the order of the postfixes is not automatically the reverse of the order of the prefixes.

Without before/after rules, prefixes and void postfixes with a high and a low priority run like this:

```text
high prefix → low prefix → call → high postfix → low postfix
```

Postfixes that return a value run after the void postfixes. As with ordinary [pass-through postfixes](patching-postfix.md#pass-through-postfixes), their first parameter receives the previous result. For an Infix, that parameter and the return type must exactly match the result type of the operation. A result type such as `MethodInfo` is valid too.

Skipping works like it does for a whole method. If a prefix returns `false`, Harmony skips the operation and the later prefixes that can affect it. Prefixes that only observe still run, following the [ordinary prefix rules](patching-prefix.md#what-a-skip-does-to-other-patches). Postfixes run after the operation, whether it ran or was skipped. An exception stops the remaining prefixes and postfixes.

If you inject `bool __runOriginal` by value, it tells you whether this operation runs. It does not tell you whether a patch on the called method skips the body of that method.

### Inner finalizers

A finalizer on an operation runs after the operation, whether it succeeded or failed. If you only want to observe, write a void finalizer that takes `__exception`. A finalizer that returns an `Exception` decides what happens next. Return the same exception to keep it, another one to replace it, or `null` to suppress it.

[!code-csharp[finalizer](../examples/patching-infix.cs?name=finalizer)]

Apply `RecoverPatch` with `CreateClassProcessor(...).Patch()`. After that, `Total("3")` returns `8` as before. `Total("invalid")` returns `5`, because the finalizer suppresses the `FormatException` and sets the result of `Parse` to `0`.

The finalizer covers the prefixes, the call and the postfixes of this one operation. It does not cover the evaluation of the arguments before it, and it does not cover the code of the outer method after it. An exception that is still there after the finalizer reaches the exception handlers of the outer method.

The fine print of ordinary finalizers applies here too. A finalizer can run again when a finalizer throws, and a failed postfix decides which result is visible. See [Limits](patching-infix-limits.md#virtual-dispatch-and-exceptions-still-matter).

<div id="manual-registration"></div>

## Manual patching

You can also add an Infix without annotations. Create a processor for the outer method and use `AddInnerPrefix`, `AddInnerPostfix` or `AddInnerFinalizer`:

[!code-csharp[manual](../examples/patching-infix.cs?name=manual)]

There are two ways to tell Harmony the operation. If you pass a `MethodInfo`, Harmony reads the `[HarmonyInfix]` from that patch method. If you pass a `HarmonyMethod`, you can set its `innerMethod` or `innerTarget`. If you describe the operation in more than one of these places, all of them must select the same operation and the same positions. For a property, a field or a constructor, create an `InnerTarget` from it. For a literal, use `InnerTarget.Constant(value)`.

Harmony copies what you pass. If you change these objects later, it has no effect on the patch.

![note] Every `AddInner...` call **adds** a patch, also when you pass the same method again. It does not replace an existing one. A processor keeps its configuration. So if you call `Patch()` on it again, it adds all its patches a second time. Unpatching by method or by owner removes all matching patches.

## Special cases

### Exact targets and generic families

A generic inner method needs a decision. Do you mean one construction of it or all of them?

- `Container<int>.Use` selects only that construction. It does not select `Container<string>.Use`.
- The member from `Container<>` selects every `Container<T>.Use`. In the same way, a generic method definition selects all constructions of that method.

The declaring type and the method are separate here. If you open the declaring type, you do not open the generic arguments of the method, and the other way around. Harmony rejects other partially open targets that have free parameters.

If you select a whole family, your patch must work at every selected call. `object value` can observe an `int` and a `string`. `ref int value` cannot edit both. `Positions` counts all matches of the family together. At each selected call, the patches for the exact construction and the patches for the family are ordered together. And if the attribute cannot identify a generic overload, pass its `MethodInfo` with manual patching.

### Mutable argument arrays

`object[] __args` gives you all arguments at once. In an Infix, Harmony writes changed elements back **even without `ref`**. You cannot replace the whole array with `ref object[]`. The receiver of the call is not part of the array.

You can inject the inner array and the outer array together in two cases: the inner call has no `ref`, `out` or `in` parameters, or the outer method has no arguments. In all other cases, the two write-backs could disagree about the same storage, so Harmony rejects the combination. An array together with a typed writer, or with a boxed value that Harmony copies back, can cause the same conflict.

If you only want to observe one scope, use typed parameters by value. If you want to edit both scopes, use typed `ref` parameters. Injections that only observe, or that write to different storage, stay valid. Do not keep `__args` for later calls. Values that cannot be boxed, such as pointers and `Span<T>`, need typed parameters.

### Supported calls and failures

An Infix leaves the call as it is. Normal `call` and `callvirt` instructions keep their dispatch behavior, and patches on the called method still run. Calls on concrete structs work too, including `constrained.` instance calls.

Some operations cannot be selected:

- indirect calls (`calli`)
- constructor initialization via `call`, such as a `base(...)` call
- tail calls and varargs calls
- loading the address of a field
- writes to a readonly field
- instance fields of structs

Static fields of structs and reads of readonly fields are supported. Typed pointers and byref-like values work without boxing. C# `delegate*` signatures do not work. See [Limits](patching-infix-limits.md) for the details.

If patching fails, the previous state of the method stays in place. Harmony does not apply a part of your patches. And when you inspect or unpatch a method, that includes all three kinds of Infix patches.

Some rules concern several copies of Harmony in one process:

- An older Harmony that cannot read the Infix patches of a method refuses to rebuild that method. When the last Infix is removed, the method only has ordinary patches again. This does not make a mod that needs the new API types run with an old Harmony only.
- If several Harmony assemblies update the same method, apply those updates one at a time. Do not update a method from its own `Prepare` method or its own transpiler.
- For assemblies with the same name and version, see [loader limits](patching-infix-limits.md#assemblies-that-look-identical-to-the-loader).

## Iterators and async methods

The code of an iterator or an async method usually does not run in the method you see. The compiler moves it into a generated method. This has its own page: [Infix in iterators and async methods](patching-infix-async.md).

<div id="generated-bodies-and-captured-variables"></div>

An Infix can follow the code into the generated method and read the variables that the compiler captured. See [select the generated body](patching-infix-async.md#select-the-generated-body) and [read and change captured variables](patching-infix-async.md#read-and-change-captured-variables).

<div id="keep-patch-owned-values-across-await-and-yield"></div>

An Infix can also keep its own values across `yield` and `await`. See [keep your own values across await and yield](patching-infix-async.md#keep-your-own-values-across-await-and-yield).

## Optional patch-body inlining and authoring recipes

With `[HarmonyInline]`, you ask Harmony to copy the body of a small patch method into the patched method instead of calling it. If Harmony cannot inline a body, it keeps the normal call. To see the reason, turn on patch debugging or `Harmony.DEBUG`.

Inlining can change stack traces, and it is not a promise of faster code. Measure it. If you later change the Harmony patches on the patch method itself, rebuild the outer method so that it gets the new body.

For groups of patches that you add and remove together, and for `CodeMatcher` examples, see [recipes and instruction edits](patching-infix-authoring.md). The public `InlineSignature` helps a transpiler to inspect a `calli` signature. It does not make function pointers targets for an Infix.

[note]: ../images/note.png
