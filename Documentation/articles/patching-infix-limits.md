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

A game update or a transpiler is a different matter. They can change which operation a position selects. If the position no longer exists, patching fails. But if it still exists and now points to another operation, Harmony cannot know that, and you get no error. So review your targets after an update. If the instructions around your match identify it, a transpiler with `CodeMatcher` and explicit checks is the safer tool.

If you describe the operation in an annotation and again in code, both must use the same position numbers. `1` and `-1` do not count as the same, also when there is only one match.

## Literal positions count instructions

```csharp
for (var i = 0; i < 10; i++)
    Console.WriteLine("marker");
```

This is one instruction that loads the string, and it executes ten times. Position `1` selects every one of those executions. Position `2` is not the second iteration.

A literal matches the compiled value, after the transpilers. The compiler can turn `2 * 3` into one load of `6`, and a common value like `0` can occur in other places. Prefer distinctive values. The [position caveats](#be-careful-with-indices) apply here too.

## Exact targets and generic families

A generic inner method needs a decision. Do you mean one construction of it or all of them?

- `Container<int>.Use` selects only that construction. It does not select `Container<string>.Use`.
- The member from `Container<>` selects every `Container<T>.Use`. In the same way, a generic method definition selects all constructions of that method.

The declaring type and the method are separate here. If you open the declaring type, you do not open the generic arguments of the method, and the other way around. Harmony rejects other partially open targets that have free parameters.

If you select a whole family, your patch must work at every selected call. `object value` can observe an `int` and a `string`. `ref int value` cannot edit both. `Positions` counts all matches of the family together. At each selected call, the patches for the exact construction and the patches for the family are ordered together. And if the attribute cannot identify a generic overload, pass its `MethodInfo` with manual patching.

## Generic observation and replacement differ

`Container<int>.Use` selects exactly that construction. The member on `Container<>` selects all constructions. In that case, the signature of your patch must fit every match.

```csharp
static void Observe(object __result) => Console.WriteLine(__result);
static int Transform(int result) => result + 1;
```

`Observe` takes the result as `object`, so it works for an integer result and for a string result. `Transform` requires integers. You cannot make a returning postfix universal by returning `object`. Its return type and its first parameter must exactly match the result type. Values that cannot be boxed, such as `Span<int>`, need a typed parameter if you want to observe them.

## Inner arguments are already evaluated

For a call `Inner(value)`, the argument is already evaluated when your Infix runs. A `ref int value` in your patch changes that evaluated argument. It does not change the variable of the outer method. If `Inner` itself takes `ref int value`, your patch and the called method both write to the original storage.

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

This matters for skipping too. After a prefix returns `false`, Harmony skips later prefixes according to their signatures. `Observe` still runs, because it returns `void` and only takes value types by value. A void return type alone is not enough for that. An argument array is a reference type, and that makes a prefix count as one that can affect the operation, so `Edit` is skipped. The [rules for a skip](patching-prefix.md#what-a-skip-does-to-other-patches) list the exceptions, such as `__state`. Harmony decides this from the signature alone. It does not look at what the code of the prefix does.

## Outer captures keep the last value in that invocation

An outer local such as `__var_unitPrice` starts with its default value in each call of the outer method. Each write replaces the value. In a loop, this can surprise you. If one iteration skips the patch that writes, the local still holds the value from the previous iteration. Reset or check your captures where that matters.

Other state behaves differently. The inner `__state` starts fresh at each execution of the operation. Recursive calls and concurrent calls have separate locals. In the `MoveNext` of an iterator or an async method, outer locals last for one call of `MoveNext` and do not survive a suspension.

## Persistent state follows one generated execution

`[HarmonyOuter, HarmonyArgument("name", ArgumentMode.Persistent)]` makes a named value survive `await` and `yield`. The page about [iterators and async methods](patching-infix-async.md#keep-your-own-values-across-await-and-yield) shows how to use it. Its limits are on that page too: see [rules and limits for persistent values](patching-infix-async.md#rules-and-limits-for-persistent-values).

## Automatic body selection is opt-in

`[HarmonyInfix(typeof(Helper), "Decide", OuterBody = InfixOuterBody.Auto)]` searches the generated `MoveNext` of a supported iterator or classic async method. For a runtime-async method and for an ordinary method, it searches the declared body. If you patch manually, use `HarmonyMethod.infixOuterBody`. The default is `Declared`.

This choice affects the Infix only. Ordinary patches still target the method that you supply. If you patch manually and the two bodies differ, use a separate `PatchProcessor` for each body. An annotated patch class can contain both kinds of patches. Harmony applies each one to its own body.

Inspection and direct unpatching do not redirect either. `GetPatchInfo` or a direct unpatch on the method you see does not reach the generated method. Resolve `MoveNext` with `AccessTools.StateMachineMoveNext(source)` and use that. A manual `PatchProcessor` remembers where it installed its patches, so you can unpatch with that same processor. For a generic method, pass the closed method with its type arguments. The class processor of a patch class selects the targets again. If your `TargetMethods` returns other methods at that time, a body that was patched before keeps its patches. `UnpatchAll(owner)` includes generated bodies.

## Construction has a result, not an incoming object

In `new Widget(NextId())`, `NextId()` runs before your Infix. If you skip the construction, you prevent the allocation and the effects of the constructor. You do not prevent the evaluation of the arguments.

The new object is the `__result` of the operation, and there is no incoming `__instance`. If the code that follows needs an object, supply a replacement. The initialization of a base constructor is a `call` and not a `newobj`, so you cannot select it as a construction.

## Operations that you cannot select

An Infix cannot select these operations:

- indirect calls (`calli`)
- constructor initialization via `call`, such as a `base(...)` call
- tail calls and varargs calls
- loading the address of a field
- writes to a readonly field
- instance fields of structs
- the await helpers of the runtime in a runtime-async method. Select an operation before or after the `await` instead.

Static fields of structs and reads of readonly fields are supported. Typed pointers and byref-like values work without boxing. C# `delegate*` signatures do not work.

## Virtual dispatch and exceptions still matter

Select the method that the instruction names. If the instruction names `Base.Draw`, select `Base.Draw`, also when the receiver is a `Derived` at runtime. Harmony keeps the call instruction as it is. A virtual call still dispatches to the override of the runtime type. A direct call such as `base.Draw()` still runs the base implementation. The Harmony patches of the method that the call reaches still run.

Postfixes run after an operation that completed or was skipped. An exception stops the remaining postfixes. A finalizer covers the prefixes, the operation and the postfixes. It can keep, replace or suppress `__exception`. It also runs on success, and then the exception is `null`, unless an earlier finalizer of that operation has thrown or returned one. If you suppress an exception, the postfixes that it stopped do not run afterwards. If the operation has a result and threw before it produced one, `__result` still holds what it had before the operation. That is the default value, or the value that a prefix put there. Set it if the code that follows needs another value.

The evaluation of the receiver and of the arguments happens before this protection starts. The exception handlers and the finalizers of the outer method still apply. They do not receive an exception that was already caught or suppressed.

### Finalizers can run again and see an earlier result

The following finalizer throws when the operation succeeded. It then runs again, this time with the exception that nobody suppressed:

```csharp
static void Finish(Exception __exception)
{
    if (__exception is null) throw new InvalidOperationException();
}
```

The value that pass-through postfixes return only becomes the result when all of them succeed. Other effects of a postfix that already ran stay. Let's say the operation returns `1`, postfix A returns `2` and postfix B throws. A finalizer that suppresses the exception then sees `__result == 1`. Execution continues with `1`, unless the finalizer changes it.

## Indirect-call signatures use a historical convention mapping

An `InlineSignature` describes a `calli` instruction, which is a call through a function pointer. Its `PopCount` includes the pointer and an implicit receiver, if there is one. Its `PushCount` is zero for void and one otherwise.

For historical reasons, it encodes the default **managed** calling convention as `CallingConvention.Winapi`. Here, that value does not mean the default unmanaged convention of the platform. So keep the convention of an operand that Harmony parsed. For a new unmanaged call, specify the actual convention, such as `Cdecl` or `StdCall`. Do not copy `Winapi` from native interop code.

This does not make `calli` a target for an Infix, and it does not remove the import restrictions for function pointers.

## Several copies of Harmony

Some rules concern several copies of Harmony in one process:

- An older Harmony that cannot read the Infix patches of a method refuses to rebuild that method. When the last Infix is removed, the method only has ordinary patches again. A runtime-async original, or a remaining patch with [unchecked reference binding](patching-injection-checks.md#unchecked-reference-binding), still needs the newer format. And a mod that uses the new API types still needs a Harmony that has them.
- If several Harmony assemblies update the same method, apply those updates one at a time. Do not update a method from its own `Prepare` method or its own transpiler.
- For assemblies with the same name and version, see the next section.

## Assemblies that look identical to the loader

Two different `Patch.dll` files can have the same name and the same version. Often that is not a problem, because generated code can keep the exact method objects when it calls them directly. But generated assemblies may need names to resolve their dependencies. The wrappers for exception handling can use that path.

If such a wrapper would bind to the wrong copy, or if it needs both copies and cannot tell them apart, patching fails and the previous patches stay active. On .NET Framework and Mono, Harmony rejects competing loaded identities for these wrappers. So give builds that are loaded independently distinct names or versions.

A related problem: if the same target or patch binary is loaded twice, or if its assembly is lost, Harmony may not be able to rebuild a saved Infix patch. You can still inspect it and remove its owner through the normal APIs. Harmony validates the patches that remain and does not guess. Stored data that is malformed remains an error.
