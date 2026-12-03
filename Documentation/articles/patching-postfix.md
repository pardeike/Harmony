# Postfix

<div id="patching"></div>

A postfix is a method that is executed after the original method. It also runs when a prefix has skipped the original. It is commonly used to:

- read or change the result of the original method
- access the arguments of the original method
- run code even when a prefix skips the original
- read custom state from the prefix

See the [runtime flow](patching.md#runtime-flow) for how prefixes, postfixes, and finalizers fit together.

## Reading or changing the result

When a postfix runs, the result already exists. It comes from the original. If a prefix skipped the original, it comes from the prefixes. If a prefix skips the original and no prefix sets a result, you get the default value of the return type. A postfix that ran before yours can already have changed the result. To read the result, add a parameter called `__result` to your postfix and give it the return type of the original. To change it, declare that parameter with `ref`. If the original returns `string`, that is `string __result` to read and `ref string __result` to change.

[!code-csharp[example](../examples/patching-postfix.cs?name=result)]

With this patch, `GetName()` returns `"bar"` whenever the original result is `"foo"`. All other results stay as they are.

## Pass-through postfixes

There is a second way to change the result. It is called a **pass-through** postfix. Such a postfix does not return `void`. Its first parameter and its return value both have the return type of the original. For an original that returns `string`, that is `static string Postfix(string result)`. Harmony passes the current result into that first parameter. Whatever the postfix returns becomes the new result. All other parameters follow the normal injection rules. Harmony runs the postfixes that return `void` first and the pass-through postfixes after them.

Why are there two ways? Because `ref` is not always possible. A C# iterator method, which is a method that uses `yield`, cannot have `ref` parameters. With a pass-through postfix, you can still take an `IEnumerable<T>` and change it with `yield`:

[!code-csharp[example](../examples/patching-postfix.cs?name=passthrough)]

With these two patches, `GetName()` returns `"Hello David"`. `GetNumbers()` returns 0, 20, 30 and 99 where the original returns 1, 2 and 3.

One thing is different for a postfix that uses `yield`. Its body does not run when Harmony calls it. It runs later, when the caller goes through the result.

## Reading original arguments

A postfix can access the arguments of the original, and even its private fields. You do this by naming convention or with attributes. You can read all about it in [Injected values](patching-injections.md). Here is a simple example:

[!code-csharp[example](../examples/patching-postfix.cs?name=args)]

After each call to `Test`, this postfix writes the value of `counter` to the log.

<div id="postfixes-always-run"></div>

## Postfixes and skipped originals

Harmony does not skip a postfix when a prefix skips the original. That makes a postfix a good place for code that should run in both cases. It is good style to use postfixes wherever you can, because they lead to patches that work well together with other mods.

But don't mistake this for a guarantee. An exception does stop a postfix from running. It does not matter whether a prefix, the original or an earlier postfix throws it. If you have cleanup code that must also run on failure, use a [finalizer](patching-finalizer.md).

## Passing state between prefix and postfix

A postfix can read the `__state` that the prefix in the same class has set. See [Passing state between prefix and postfix](patching-prefix.md#passing-state-between-prefix-and-postfix).
