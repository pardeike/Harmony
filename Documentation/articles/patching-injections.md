# Injected values

<div id="patching"></div>
<div id="common-injected-values"></div>

A prefix, postfix or finalizer can do more than just run. It can receive values from the original method: its arguments, its instance and its result. Harmony calls this injection. You ask for a value by adding a parameter with a special name to your patch method. Harmony fills it in when it calls your patch.

You only need to define the parameters you want to access.

## __instance

To access the object that the original method runs on, add a parameter called **`__instance`**. It is the same as the C# keyword `this` inside the original.

What if the original is static? Then there is no instance. A normal reference type parameter receives `null`. If you ask for a value type or use `ref`, Harmony rejects the patch.

If the original belongs to a value type, including a primitive such as `int` or `double`, you choose how you receive the instance:

| Parameter | What you get |
| --- | --- |
| `T __instance` | A copy of the instance |
| `ref T __instance` | The storage of the caller, so your changes reach the real instance |
| `object __instance` | A boxed copy |
| `ref object __instance` | A boxed copy that Harmony copies back after your patch returns |

## __result

To read the return value of the original, add a parameter called **`__result`**. Start with the return type of the original. If the original returns a reference type, you can also use a type it can be assigned to. For a value type such as `int`, you can read it as `object __result`. Harmony rejects an interface parameter for that value.

To **change** the result, add `ref` and use the original's return type. For example, if the original returns a `string`, use `ref string __result`. If you use a wider reference type with `ref`, only write values that the original can return. For example, if the original returns a `string` and you use `ref object __result`, you can assign a string or `null` to it.

Before the prefixes run, there is no result yet. `__result` then holds the default value of its type, which is `null` for a reference type.

For an async method, `__result` is not the awaited value. It is the awaitable that the method declares, for example a `Task<int>`. A postfix runs as soon as the call returns, even if the task is still pending. It can replace the task with `ref Task<int> __result`. See [Runtime async in .NET 11](patching-edgecases.md#runtime-async-in-net-11).

## __resultRef

Some methods return a reference, for example `ref string`. This is called a **ref return**. With **`__resultRef`** you change the reference itself, not only the value behind it. Declare it as `ref RefResult<T> __resultRef`, where `T` is the type that the reference points to. For a method that returns `ref string`, use `ref RefResult<string> __resultRef`.

`RefResult<T>` is a delegate that returns a reference. Assign one that returns the storage you want the caller to get. If your patch class has a static field `string fallbackName`, a postfix can write `__resultRef = () => ref fallbackName;`. The caller then reads and writes `fallbackName` through the reference it receives.

## __state

To pass a value from your prefix to your postfix or finalizer, use **`__state`**. Think of it as a local variable that lives for one call of the original. It can be of any type. You set it in the prefix with `ref` or `out`. It only works if the patches that share it are in the same class.

For example, a prefix with `out Stopwatch __state` starts a stopwatch. The postfix of the same class asks for `Stopwatch __state`, gets that same stopwatch and logs the elapsed time. The prefix page has the [complete example](patching-prefix.md#passing-state-between-prefix-and-postfix).

## ___fields

A parameter name that starts with **three** underscores gives you a field of the class that the original belongs to. `___someField` reads the field `someField`, even if it is private. For an instance field, Harmony reads it from the instance. A static field works too and needs no instance. To write to the field, use the `ref` keyword, like `ref string ___name`.

For a static original, Harmony uses the first argument as the instance when you ask for an instance field. The same rule applies to an injected [delegate](xref:HarmonyLib.HarmonyDelegate) to an instance method. The first argument can be passed by value or by `ref`.

If the declaring type or the first argument's type is a value type, the two types must match. If both are reference types, the argument must hold an instance that the field or delegate can use when the patch runs. For example, an argument declared as `object` can hold that instance.

Harmony rejects the patch if there is no first argument. With the default checks, it also rejects a definite mismatch between reference types. Harmony 2 used the first argument without checking its type.

## __args

To access all arguments at once, add **`object[] __args`**. The array contains all arguments in the order of their declaration. The instance is not part of it. If you change an element of the array, Harmony updates the argument that belongs to it after your patch returns. You don't need `ref` for that.

For example, suppose the original is `Move(int steps, string direction)`. Then `__args[0]` is `steps` and `__args[1]` is `direction`. If your prefix sets `__args[0] = 2`, a call of `Move(5, "north")` moves two steps north.

**Note:** This way of working with arguments has some overhead. If possible, use normal argument injection.

A few more things are good to know:

- Each patch that receives `__args` sees the current values. That includes the changes that earlier patches and the original made.
- During one ordinary call, Harmony reuses the same array instance for all patches.
- `ref object[] __args` is invalid.
- Some arguments cannot go into an object array, for example pointers and byref-like values. For a method with such arguments, use typed argument injection.
- An ordinary patch can also declare the array with a wider type by value, such as `object __args`.

![note] When you replace an element, use a value that the original argument can hold. For the `int` argument in the example, `2` works. `2L` is a `long` and fails when Harmony writes it back.

![note] If you use `__args`, avoid a `ref` parameter for the same argument in that patch. Harmony copies every element back after the patch returns. This can overwrite a value that you set through `ref`.

## Method arguments

To access an argument of the original, repeat it in your patch with a matching parameter. To change it, add `ref`. Two rules apply:

- Start with the original argument's type. To read the argument, you can also use a type it can be assigned to, such as `object`. Harmony 3 also accepts reference types that might fit at runtime. If you use a wider reference type with `ref`, only write values that the original argument can hold. See [the checks below](#harmony-checks-injections-when-you-patch).
- The name must be the name of the original argument, or have the form **`__n`**, where `n` is the zero-based index of the argument. With argument annotations, you can also map an argument to a name of your choice.

Sometimes an original argument has a name that Harmony uses for something else, like `__result`. In that case, use `ArgumentMode.Original`. It matches the exact, case-sensitive name of the argument and does not interpret it:

```csharp
static void Prefix([HarmonyArgument("__result", ArgumentMode.Original)] ref bool result)
```

## __originalMethod

If you apply one patch to several methods, it helps to know which one is running. Add **`MethodBase __originalMethod`** and Harmony gives you the method that is being patched.

![note] **You cannot call the original method with that.** If you invoke it, you call the **patched** method, not the unmodified original. If you need a callable copy of the original, use a [reverse patch](reverse-patching.md).

## __runOriginal

To learn if the original is or was skipped, add **`bool __runOriginal`**. It is read-only. In a prefix, it tells you whether the original is still going to run. A later prefix can still skip it. In a postfix, it tells you whether the original ran.

## Transpilers

In transpilers, arguments are only matched by their type so you can choose any argument name you like.

- An argument of type **`IEnumerable<CodeInstruction>`** is required. It receives the instructions that the transpiler changes.
- An argument of type **`ILGenerator`** is optional. It receives the current IL code generator.
- An argument of type **`MethodBase`** is optional. It receives the original method that is being patched.

<div id="patch-time-checks-in-harmony-3"></div>

## Harmony checks injections when you patch

Harmony 3 looks at the parameters of your patch at the moment you apply it. If it can prove that a parameter cannot work with the value or the storage it would get, it rejects the patch right away. In most cases, the error tells you the original method, the patch method, the parameter, where its value comes from, the type Harmony supplies, the type you asked for and the reason. For an Infix, it also names the selected operation and the scope.

These checks only catch definite mistakes. A patch that passes them is not proven to work with every value at runtime. Here are some examples:

| What the patch asks for | What happens |
| --- | --- |
| The instance as a class that is unrelated to the original's class | Rejected by default, even if the patch would never use it |
| A `string` argument as `object` | Accepted |
| An `object` argument as `string` | Accepted. The actual value must be suitable when the patch runs |
| A `string` state through `ref object __state` | Accepted under the existing rules for state. If you write an object of another type, that is still your responsibility |
| `ref MethodBase __originalMethod` or `ref object[] __args` | Rejected. These injections supply values, not addresses |

If Harmony rejects a patch, nothing changes for that method. The checks run while you patch, so they add no work to the calls of the patched method.

The page [Injection checks](patching-injection-checks.md) explains what Harmony accepts, what it rejects and why.

### Unchecked reference binding

Sometimes you know more than the declared types tell. Then a check that is right in general stands in your way. For this case, you can turn off the reference type checks for one patch method with `[HarmonyUncheckedReferenceBinding]`. Read [what this option does and what it does not do](patching-injection-checks.md#unchecked-reference-binding) before you use it.

[note]: ../images/note.png
