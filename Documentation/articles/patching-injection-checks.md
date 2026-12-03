# Injection checks

When you apply a patch, Harmony 3 checks the [injected values](patching-injections.md) that your patch methods ask for. A patch with a definite mistake is rejected right away. The error says what is wrong, in most cases with the name of the parameter.

Most patches never run into the rules on this page. Read it when Harmony rejects one of your patches and you want to understand why, or when you need to turn a check off.

## What Harmony checks

These checks only catch definite mistakes. A patch that passes them is not proven to work with every value at runtime. Here are some examples:

| What the patch asks for | What happens |
| --- | --- |
| The instance as a class that is unrelated to the original's class | Rejected by default, even if the patch would never use it |
| A `string` argument as `object` | Accepted |
| An `object` argument as `string` | Accepted. The actual value must be suitable when the patch runs |
| A `string` state through `ref object __state` | Accepted under the existing rules for state. If you write an object of another type, that is still your responsibility |
| `ref MethodBase __originalMethod` or `ref object[] __args` | Rejected. These injections supply values, not addresses |

The checks follow what Harmony really does when it hands a value to your patch. It can box an argument, which means that it wraps a value type in an object. It does not box fields or state for an ordinary patch. And when it accepts a reference type that only might fit, it passes the reference as it is. It adds no cast and no check at runtime.

Where Harmony cannot be sure, it accepts. This is the case for most relationships that involve interfaces, arrays, generic variance and proxies. An object behind one interface can implement another one too, so Harmony cannot rule that out. It only rejects what is certain. A `string` argument can never be an `IDisposable`, because `string` is sealed and does not implement that interface. The checks also bring no new rules for conversions between numbers, enums, pointers or struct layouts.

A nullable value type is boxed like any other value type. A boxed `int?` is either a boxed `int` or `null`. So you can read an `int?` argument as `object` or as `IComparable`. The other direction does not work. If the original has a reference type argument and you declare it as `int?`, Harmony rejects the patch, because it has no conversion that unboxes.

The existing restrictions on results, state and Infix still apply. Besides your parameters, Harmony also checks a few other things for definite mistakes: the instance and the signature of injected delegates, the return type of finalizers and the results of pass-through postfixes.

If Harmony rejects a patch, nothing changes for that method. Its installed replacement and its list of patches stay as they were. This is also true when a removal fails. Other mods can still add and remove patches on that method, next to older patches whose injections did not change. Keep in mind that this guarantee is per method, and that `Prepare` methods, patch factories and transpilers may already have run at that point.

The checks run while you patch. They add no work to the calls of the patched method.

## Unchecked reference binding

Sometimes you know more than the declared types tell. Then a check that is right in general stands in your way. For this case, you can turn off the reference type checks for one patch method with `[HarmonyUncheckedReferenceBinding]`. Here, **reference** means an object reference. So the option covers ordinary parameters and `ref` parameters.

A typical case is one patch method for two originals with different signatures. This patch is applied to `First(A first, Other second)` and to `Second(Other first, B second)`. It only uses the argument that fits:

```csharp
[HarmonyPrefix]
[HarmonyUncheckedReferenceBinding]
static void Prefix(A first, B second, MethodBase __originalMethod)
{
    if (__originalMethod.Name == nameof(Targets.First))
        first.Use();
    else
        second.Use();
}
```

If you patch manually, set the nullable field with the same meaning on your `HarmonyMethod`:

```csharp
harmony.Patch(original, prefix: new HarmonyMethod(patchMethod)
{
    uncheckedReferenceBinding = true
});
```

The option skips the compatibility checks between reference types. It also covers object references that come from boxing that Harmony does anyway. An example is an unused `int` argument that is handed to an unrelated reference type parameter. The option works for ordinary prefixes, postfixes and finalizers, including injected delegates and pass-through results of a reference type. So a `ref` pass-through postfix with a sibling type can use it too. Infix patches carry the same option, but they keep their own stricter rules.

The option does **not** make Harmony convert anything. It adds no cast, no boxing and no unboxing. These requirements stay:

- Named arguments and fields must exist. An injection that needs storage or an address must have it. `__result` still needs a result and `ref __instance` still needs an instance. Injections that only supply a value, such as `__originalMethod` and `__args`, still cannot be requested with `ref`.
- Between value types and reference types, only the conversions that Harmony already supports work. An `object` argument requested as `Guid` still fails.
- The existing rules for `__result`, for the exact `RefResult<T>` type of `__resultRef`, for state, for Infix storage and scope, and for pass-through postfixes still apply. Harmony still checks how many parameters a delegate has and whether each one is a value or an address.

![note] With this option you allow Harmony to generate the call as you wrote it. You do not declare that the runtime considers it safe. Harmony does not look into your patch to see whether it touches an argument of the wrong type. Your patch, its callers and the runtime must tolerate the generated code. A patch that installs without an error can still fail later.

## Value type arguments as ref object

If the original has a value type argument and you request it as `ref object`, Harmony gives you a temporary box. After your patch returns normally, Harmony copies the box back into the argument. This works for arguments that the original takes by value and for arguments it takes by reference. If your patch throws, the copy back does not happen.

It gets subtle when several parameters write to the same argument. An ordinary patch first gets its `__args` written back. Then Harmony copies the boxed parameters back, in the order of your parameters. Each box is written back even if you did not change it. So a boxed parameter can overwrite what you wrote to the same argument through a typed `ref` parameter or through `__args`. If several boxed parameters refer to that argument, the last one wins.

A box that is `null` or holds an incompatible value can fail when Harmony unboxes it. At that point, the writes from `__args` have already happened. The simple way to avoid all of this is to use only one writable parameter per argument. Infix patches keep their stricter checks for such overlaps.

## Where the unchecked option applies

- The default is checked.
- The attribute is only valid on methods. It affects every patch that uses this patch method. The field on `HarmonyMethod` affects that one patch only. An explicit `false` in the field overrides the attribute.
- Harmony stores the option when you patch. If you change the `HarmonyMethod` object later, the installed patch does not change.
- For a patch factory, put the option on the factory method or on its `HarmonyMethod`. It then follows the patch method that the factory returns, on every rebuild. Another patch stays checked even if it ends up with the same patch method.
- Harmony rejects a transpiler that turns the option on, because the validation of transpiler instructions is a different matter.
- Earlier unreleased builds of Harmony 3 could store the option on a transpiler. Harmony can still read and remove such patches. Their method keeps state format version 5 until you remove them.

## When Harmony checks again

Harmony rebuilds a method each time its patches change. It does not repeat every check on every rebuild:

- The reference checks apply to patches that are new. They also apply to a new link between a pass-through postfix and the patch that hands it the result.
- A patch method that did not change keeps the reference injections that this or an older Harmony accepted. Structural requirements, such as missing storage, still apply to it.
- Harmony checks the method that a patch factory returns on every rebuild. The factory can return a different method each time. When Harmony rebuilds an ordinary method, it calls the factory once for each patch of that method that uses it.
- Harmony checks the link into a pass-through postfix again if one of the two patches is new or comes from a factory. It also checks again if the postfix follows a different patch after a removal or a change of order. The same happens if it can no longer find the patch methods of the previous link.
- Only the unchecked option on the receiving postfix turns off the check of the result that comes into it.
- A [runtime host](hosting.md) that installs one body for a generic definition is an exception. There, Harmony checks the ordinary patches of that body again on every rebuild.
- `__exception` is checked against `Exception` even before any finalizer exists. So a finalizer that someone adds later cannot make an installed prefix invalid.

## Generics

The checks do not change how Harmony handles generics. For closed types, Harmony uses the type relationships that the runtime reports. It does not expand generic constraints recursively, so a self-referential type such as `Node<T> where T : Node<T>` needs no special treatment.

With the ordinary detour, Harmony accepts a relationship that is open or uncertain. This does not add support for patching open generic methods. The detour still needs a closed original.

Under a host, the check is stricter. If a [runtime host](hosting.md) installs one body for a whole generic definition, an injection on that definition must work for every type that is permitted. For example, a `string value` parameter cannot take a `T value` without constraints. See [generic patch methods](hosting-generics.md#generic-patch-methods).

## Mixed Harmony versions

Several copies of Harmony in one process share the information about all patches. That shared state has a format version:

- A method that has a patch with the unchecked option uses version 5. A runtime-async original uses version 6 instead.
- A second Harmony that knows the option keeps it when it rebuilds the method.
- An older Harmony rejects the state of such a method before it reads or updates its patches. That is intended. It cannot drop the option without anybody noticing.
- To get back to the format that the remaining patches need, remove the patches with the option. Use a Harmony that knows the option for that.
- A runtime-async original needs version 6.
- Other methods without the option keep their previous format.

This protects the state that is already published. A host must still make sure that different Harmony copies update a method one after the other. An older Harmony could already hold a prepared update that it created before the patch with the option was added.

[note]: ../images/note.png
