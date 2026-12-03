# Prefix

<div id="patching"></div>

A prefix is a method that is executed before the original method. It is commonly used to:

- access and edit the arguments of the original method
- set the result of the original method
- skip the original method and later prefixes that could alter its input/result
- set custom state that can be recalled in the postfix

See the [runtime flow](patching.md#runtime-flow) for how prefixes, postfixes, and finalizers fit together.

## Reading and changing arguments

To read an argument of the original, repeat it in your prefix with the same name. If you also want to change it, add the `ref` keyword:

[!code-csharp[example](../examples/patching-prefix.cs?name=args)]

With this patch, every call to `Test` logs its `counter`. The original then receives `"test"` as its `name`, whatever the caller passed.

Arguments are not the only thing you can get this way. The page [Injected values](patching-injections.md) lists everything Harmony can hand to your patch.

## Changing the result and skipping the original

When a prefix runs, the original has not set a result. Your prefix can supply one. Add a parameter named `__result` with `ref` and give it the return type of the original. If the original returns `string`, declare that parameter as `ref string __result`. Assign your value to it.

Setting the result is only half of the work. If the original still runs, it overwrites your value. So you have to skip the original too. To do that, give your prefix the return type `bool`. If it returns `false`, Harmony skips the original. If it returns `true`, the prefixes after yours decide whether the original runs.

![note] Skip the original only if you really want to replace what it does. For a small change or a side effect, a postfix or a transpiler is the better choice. They let several mods change the same original without a fight over how it should behave.

[!code-csharp[example](../examples/patching-prefix.cs?name=skip)]

With this patch, `GetName()` always returns `"test"`, and the code of the original never runs.

In the next example, it is easy to confuse two booleans. The original returns a `bool` and so does the prefix, but they mean different things. The return value of the prefix only decides whether the original runs. The result of the original travels through `__result`:

[!code-csharp[example](../examples/patching-prefix.cs?name=skip_maybe)]

As a result, `IsFullAfterTakingIn(7)` returns `true` right away, without the expensive calculation. `IsFullAfterTakingIn(3)` runs the original as before.

## What a skip does to other patches

Your prefix is usually not the only one on a method. So what happens to the others when a prefix returns `false`?

Harmony skips the original. It also skips those later prefixes that could affect the original. The other prefixes can still run, and so can the postfixes and finalizers. An exception in one of these patches changes that, as it does in every call. See the [runtime flow](patching.md#runtime-flow).

Harmony cannot know what your code does, so it only looks at the signature of each prefix. This is a signature check, not an analysis of your code. A prefix counts as able to affect the original if

- it returns `bool`, or
- it has a parameter with `ref`, `out` or `in`, or
- it has a parameter of a reference type, like a class or `string`, or of a pointer type

The injections `__instance`, `__originalMethod` and `__state` are exceptions. They never count in this check. For an [Infix](patching-infix.md), the same is true for `__originalMember`.

For example, `static void Prefix(int counter)` can still run after a skip. It returns nothing and only receives a copy of a number. `static void Prefix(string name)` does not run after a skip, because `string` is a reference type.

This gives you a simple way to run code at the start of a method even when another mod skips the original. Write a prefix that returns `void` and only takes value types by value.

## Passing state between prefix and postfix

Sometimes your postfix needs something that only your prefix knows, for example the moment when the method started. For this, Harmony gives you `__state`. Declare it with `ref` or `out` in the prefix and assign your value. Then declare it in the postfix to read the value again. You choose the type. If you need more than one value, create a type of your own and pass that.

![note] This only works if the prefix and the postfix are in the same class. Harmony uses that class to find the state they share.

The following example measures the time between your prefix and your postfix:

[!code-csharp[example](../examples/patching-prefix.cs?name=state)]

The prefix creates a `Stopwatch` and starts it. The postfix receives the same `Stopwatch`, stops it and writes the elapsed time to the log.

[note]: ../images/note.png
