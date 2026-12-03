# Finalizer

<div id="patching"></div>

A finalizer is a method that makes Harmony wrap the prefixes, the original and the postfixes in a try/catch block. It can receive an exception that one of them throws, and it can even suppress it or return a different one.

This is what sets it apart from a postfix. A postfix does not run after an exception. A finalizer always runs, also when a prefix, the original or a postfix throws. That makes it a very good candidate for code that has to run regardless of what happens.

Finalizers are commonly used to:

- suppress exceptions
- remap exceptions
- run cleanup code on success and on failure

See the [runtime flow](patching.md#runtime-flow) for how prefixes, postfixes, and finalizers fit together.

Two things decide what your finalizer does. The first is the special parameter `Exception __exception`. It gives you the current exception. For the first finalizer, that is the exception that was thrown, or `null` if everything went well. A later finalizer sees what the finalizers before it left. The second is the return type. A `void` finalizer leaves the exception as it is. A finalizer that returns `Exception` tells Harmony which exception to throw instead. The following sections show each combination.

## Suppressing any exceptions

To suppress an exception, give your finalizer the return type `Exception` and return `null`. If no other finalizer supplies an exception of its own, Harmony throws nothing, and the caller never learns that something went wrong.

[!code-csharp[example](../examples/patching-finalizer.cs?name=suppress)]

With this patch, a call to `MightFail()` returns normally, although the original throws.

## Observing exceptions

If you only want to know about an exception without altering it, write a `void` finalizer with the parameter `Exception __exception`. That parameter is `null` if there is no exception. Your finalizer returns nothing, so it does not change the exception.

[!code-csharp[example](../examples/patching-finalizer.cs?name=observe)]

With this patch, the exception is written to the log, and the caller of `MightFail()` still gets it.

## Changing and rethrowing exceptions

To remap an exception, return a new exception from your finalizer. It replaces the original one. The example wraps the original exception, so its information is not lost:

[!code-csharp[example](../examples/patching-finalizer.cs?name=rethrow)]

With this patch, the caller of `MightFail()` gets a `MyException`. Its `InnerException` is the `InvalidOperationException` from the original.

## Running cleanup code

A finalizer is the right place for cleanup that must run on success and on failure. Think of it as the `finally` block that the original method does not have.

[!code-csharp[example](../examples/patching-finalizer.cs?name=cleanup)]

The example assumes that the game has opened `sharedWriter` before. The finalizer flushes the writer after each call to `WriteData`, whether the call failed or not. It returns `__exception` unchanged, so a failure still reaches the caller.

There is one limit for an `async` method that returns `Task`, `Task<T>`, `ValueTask` or `ValueTask<T>`. An ordinary finalizer covers the call that returns the task, and it handles an exception that leaves that call. If the task itself carries the exception, the code that awaits the task receives it. See [runtime async](patching-edgecases.md#runtime-async-in-net-11) for more.

![note] Your finalizer can run twice for the same call. That happens when the call had no exception so far, also after a skipped original, and one of the finalizers then throws. Harmony starts the list of finalizers again from the beginning, this time with that exception. Every finalizer that already ran now runs a second time. So code that releases a resource has to cope with a second call. See [finalizer execution](execution.md#with-finalizer-patches) for the reason.

Besides `__exception`, a finalizer can receive the same injected values as a postfix.

[note]: ../images/note.png
