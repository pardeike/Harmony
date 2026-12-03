# Generics under a host

Harmony's ordinary detour patches one closed generic method at a time, with the [limits of shared generic code](patching-edgecases.md#generics). A [runtime host](hosting.md) can do more. This page explains what changes for a generic method that a host owns. It uses two terms from the host page. The **host** is the runtime that installs method bodies itself. When Harmony remembers that the host accepted a method, the method is **pinned** to the host. The first part is for host authors. The part about [generic patch methods](#generic-patch-methods) is for patch authors too.

## One body for a generic family

If you have an installer and accept a generic definition, Harmony installs one body for the whole family of that definition. The family is the definition together with all its instantiations.

Take a class `Shelf<T>` with a method `Put(T item)`. A prefix on the definition `Shelf<T>.Put` runs for `Shelf<string>.Put` and for `Shelf<int>.Put`. A prefix that you apply to `Shelf<string>.Put` only runs for a `Shelf<string>`. It lives in the same shared body, behind a check for the exact type arguments. The same is true for a postfix or a finalizer on a closed instantiation.

An instantiation that has a transpiler or an Infix patch needs more. It gets its own closed helper body. Harmony builds that helper from the patches of the definition and the patches of the instantiation. The body of the definition calls the helper behind the check for that instantiation. As a result, the transpilers of the definition also run on closed IL, and they must tolerate types and operands that are already substituted.

The call to the helper adds one stack frame: caller, definition body, helper. Code that inspects the stack or depends on its caller can observe that. For its own stack frame helpers, Harmony maps the helper back to the instantiation. If you apply a prefix, postfix or finalizer to a closed instantiation, `__originalMethod` gives you that instantiation. `__state` stays separate for each patch class and each method that the patch was applied to, also inside a closed helper.

Harmony orders the patches of the definition and of the instantiation together. Within each patch type, the existing sorter for priority and before/after merges both. Their indices can interleave, so the patches of the definition do not always come first. If priority and index are equal, the patch of the definition runs first, unless a before/after rule says otherwise. It does not matter which member started the rebuild. One rule stays above all of this: postfixes that return `void` run before all pass-through postfixes.

Removing works in the other direction. When you remove the last transpiler or Infix patch of an instantiation, that instantiation returns to the guarded body of the family. When you remove persistent Infix state, Harmony also removes the slots it kept and the hook for their disposal. If another original still uses the same disposal method, the hook stays.

`MethodBodyPatching.Instantiations(definition)` lists the closed instantiations that are pinned, including the one that is being installed. A host can compile them after it has written the definition. An instantiation that nobody uses may be compiled only at its first call. So instructions that are invalid for that instantiation can fail after `Patch()` has returned.

Two things fail early. A member operand that uses a generic parameter from outside of the family fails before the installation. And if a sibling instantiation already uses the detour, a new closed method keeps the detour too. A definition that the host accepts cannot join a family that the detour holds, so Harmony reports a conflict.

<div id="generic-callbacks"></div>

## Generic patch methods

This section is for patch authors too.

If your prefix, postfix or finalizer is generic, apply its generic method definition. It must declare exactly as many generic parameters as the original has in total. Harmony assigns the parameters of the declaring type first and then the parameters of the method. On a closed original, it uses the type arguments of that instantiation. `MakeGenericMethod` also enforces the constraints of your patch method.

For an original that is installed through a definition, Harmony rejects two things: a generic patch method that you constructed yourself, and a patch method on a constructed generic patch class. The reason is how Harmony shares its patch information. It stores a patch method by module and token, and that cannot keep fixed type arguments. If you want a fixed instantiation of your patch method on purpose, use a [patch factory](patching.md#patch-methods). Harmony runs the factory again at each rebuild and keeps the concrete method that it returns.

Injections follow the same idea:

- An injection in a patch on the definition must match the open type, or it must accept every type that the constraints guarantee. An injection of type `object` remains supported where the value can be represented as an object. A closed injection such as `string value` cannot take a `T value` without constraints. The [unchecked reference option](patching-injections.md#unchecked-reference-binding) does not bypass this guarantee.
- A patch on an instantiation is checked against the closed types, for its injections and for its pass-through results. `ref` injections keep the original address. Pointers and byref-like values keep their storage.
- If an instantiation needs its own closed body, Harmony rejects the patch before installation if it detects a function pointer in the signature of the original. See the [runtime edge cases for generics](patching-edgecases.md#generics) for what reflection can detect.

Transpilers stay what they are: functions that run when Harmony builds the method. Infix patch methods stay non-generic. The helpers that Harmony generates for an Infix can carry the generic context of the outer method.
