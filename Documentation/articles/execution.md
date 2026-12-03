# Execution flow

When you patch a method, you do not override the patches that other users of Harmony applied to it. Harmony keeps all of them. It sorts them with its [ordering rules](priorities.md) and builds one replacement method that contains the original code and the calls to all prefixes, postfixes and finalizers. Each time someone adds or removes a patch, Harmony builds that replacement again.

The patch type decides when your patch runs:

**Prefixes** run before the original. A prefix can return `false`. That skips the original, and it also skips the later prefixes that Harmony considers able to affect the original.

**Postfixes** run after the original. They also run after a skip, but they do not run after an exception.

**Transpilers** do not run when the method is called. They change the IL code of the original, one after the other, while Harmony builds the replacement.

If you need cleanup code that runs on success and on failure, or if you want to observe, replace or suppress exceptions, use a **finalizer**.

So there are two different moments, and it helps to keep them apart:

[!include[Build and runtime phases](../includes/transpiler-phases.md)]

## Anatomy of a patched method

The structure of the replacement method is best explained with pseudo code.

### Without finalizer patches

The basic logic is simple. Harmony calls all prefixes first, then the original (which transpilers might have changed), and then all postfixes.

A prefix that returns `false` skips the original. It also skips the prefixes that come after it, with one exception. Harmony looks at the return type and the parameters of each later prefix, not at its code. For example, `static void Prefix(int count)` still runs, but `static void Prefix(string name)` does not. See [What a skip does to other patches](patching-prefix.md#what-a-skip-does-to-other-patches) for the details. Postfixes run after a skip too.

An exception stops this sequence and reaches the caller of the original, unless a finalizer handles it.

In the following pseudo code, the prefixes that always run are called "SimplePrefix". The word `arguments` stands for whatever each patch asks for. It is not an `object[]` parameter. The postfixes show one more rule. Harmony calls the postfixes that return `void` first. After them, it calls the [pass-through postfixes](patching-postfix.md#pass-through-postfixes). Each of them receives the current result and returns the new one:

[!code-csharp[example](../examples/execution_without.cs?name=example)]

### With finalizer patches

[!include[Patch execution](../includes/patch-flow.md)]

As soon as a method has a finalizer, Harmony adds try/catch handling around the prefixes, the original and the postfixes. That makes the logic more complicated. To keep the pseudo code short, `Original` stands for that whole sequence here:

[!code-csharp[example](../examples/execution_with.cs?name=example)]

Look at the `catch` block. Harmony calls the finalizers there if an exception arrives before all of them have finished. That is how it guarantees that they run, also when the original throws. In the `catch` block, Harmony ignores an exception that a finalizer throws and continues with the next finalizer.

This has one side effect. If no exception occurred so far and a finalizer then throws, the `catch` block starts the list of finalizers again from the beginning. Those that already ran now run a second time. So write your finalizer in a way that tolerates this.
