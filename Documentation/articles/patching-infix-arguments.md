# Infix arguments and state

An [Infix](patching-infix.md) can receive values from two places: from the operation it patches and from the outer method around it. This page explains how you choose between them, what each injection means in both places, and how you keep a value from one operation for a later one.

## Arguments and scope

An operation can have arguments and an instance. So can the outer method. An Infix can inject from both. Without an attribute, an injection belongs to the operation. With `[HarmonyOuter]`, it belongs to the outer method. In the [working example](patching-infix.md#a-working-example) of the guide, `ref string value` is the argument of `Decide` and `[HarmonyOuter] int mode` is the argument of `Run`. The result is different. `__result` is always the result of the operation.

The arguments of the operation are evaluated once, before the first Infix prefix runs. All patches at that operation share those values. This has a consequence that is easy to miss:

- If the call takes `int value`, a `ref int value` in your patch changes what the call receives. It does not change the variable that the value came from.
- If the call itself takes `ref int value`, your write reaches that original storage.
- To change an argument of the outer method, say so with `[HarmonyOuter] ref int value`.

Here is what each injection means in both scopes:

| Injection | Default inner scope | `[HarmonyOuter]` scope |
| --- | --- | --- |
| Named argument, `__N`, `HarmonyArgument` | Argument of the operation. A field write has one, named `value` | Outer argument |
| `__instance` | Call receiver | Outer receiver |
| `___field` | Field of the type that declares the selected member, or of the type that a `constrained.` prefix names | Field of the type that declares the outer method |
| `__originalMethod` | Called method or constructor, including generic arguments; unavailable for fields and literals | Outer method |
| `__originalMember` | Called method, constructor, or field; unavailable for literals | Outer method |
| `__args` | Mutable arguments of the operation | Mutable outer arguments |
| `__result`, `__resultRef` | Result or ref-return replacement | Unavailable |
| `__runOriginal` | Whether the operation runs | Unavailable |
| `__state` | The state of this patch class for this execution of the operation | Outer state for this patch class. See [sharing state](#capture-at-one-operation-use-at-another) |
| `__var_N` | Unavailable | Original outer local N |
| `__var_name` | Unavailable | A named local of this patch class for this call of the outer method |
| Harmony delegate | Resolve against the call receiver | Resolve against the outer receiver |
| `__exception` | By-value exception in an inner finalizer | Unavailable |

One detail about `___field`: it can be a static field. An instance field needs a receiver in the scope that you chose. If the call instruction has a `constrained.` prefix, Harmony looks for the inner field on the type that the prefix names. For a call to an interface method on a struct, that is the struct.

`[HarmonyOuter]` works only in an Infix. Harmony never falls back to the other scope when it does not find a name in the scope you selected.

The inner `__state` starts fresh each time the operation executes, also in each iteration of a loop. The prefixes, postfixes and finalizers of the same patch class share it at that operation. State and named locals that are shared must have the same type everywhere.

Sometimes a real argument has the name of an injection, for example `__result`. To inject that argument, use `[HarmonyArgument("__result", ArgumentMode.Original)]`. Harmony then looks for an argument with exactly that name in the selected scope. The lookup is case-sensitive and ignores all special names.

## Capture at one operation, use at another

Often a value appears early in a method and you need it later, at a place where it is no longer available. With `[HarmonyOuter] __var_name`, one Infix saves a value and another Infix in the same patch class reads it. Think of it as a local variable that you add to the outer method. You choose the name after `__var_`, and you do not need to know the local variables of the original.

In the following example, `Receipt.Line` looks up a unit price and passes only the total on to `Format`. The patch remembers the unit price when `Lookup` returns. Later, it adds that price to the formatted line:

[!code-csharp[capture](../examples/patching-infix.cs?name=capture)]

Apply the patch with `harmony.CreateClassProcessor(typeof(UnitPricePatch)).Patch()`. After that, `Receipt.Line("apple", 3)` returns `apple: 6 (3 x 2)`. `Receipt.Line("pear", 1)` still returns `pear: 5`, because the patch only changes lines with a quantity above one.

Each call of the outer method gets its own named locals, and they start with their default value. If the reading patch can run without the writing patch, handle that default. For more values, use more names.

A postfix that runs later can replace a result that you captured. See [captured results](patching-infix-limits.md#a-captured-result-can-later-be-replaced).

An ordinary patch cannot use these named locals. To share state with an ordinary patch, use its `__state` and inject `[HarmonyOuter] __state` in the Infix. Both patches must run in the same method body and belong to the same patch class.

A [runtime-async method](patching-edgecases.md#runtime-async-in-net-11) in .NET 11 keeps the state of the call and the state of the body apart. If a [host installs a closed generic instantiation through its definition](hosting-generics.md), the ordinary patches on that instantiation use a separate `__state`, even when they run in the same body as the Infix.

## Mutable argument arrays

`object[] __args` gives you all arguments at once. In an Infix, Harmony copies the elements back to the arguments after your patch returns, **even without `ref`**. You cannot replace the whole array with `ref object[]`. The receiver of the call is not part of the array.

You can inject the inner array and the outer array together in two cases: the inner call has no `ref`, `out` or `in` parameters, or the outer method has no arguments. Two parameters cannot both be called `__args`, so give the outer one another name: `object[] __args, [HarmonyOuter, HarmonyArgument("__args")] object[] outerArgs`. In all other cases, the two write-backs could disagree about the same storage, so Harmony rejects the combination. An array together with a typed writer, or with a boxed value that Harmony copies back, can cause the same conflict.

If you only want to observe one scope, use typed parameters by value. If you want to edit both scopes, use typed `ref` parameters. Injections that only observe, or that write to different storage, stay valid. Do not keep `__args` for later calls. Values that cannot be boxed, such as pointers and `Span<T>`, need typed parameters.
