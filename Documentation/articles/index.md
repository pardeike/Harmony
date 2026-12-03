# Guides

If you are new to Harmony, read the first three pages in order. After that, pick the page for the patch type or the topic you need.

## Start here

- [Introduction](intro.md): what Harmony does and what your runtime must support.
- [Install and apply patches](basics.md): add the library, apply your patches and remove them again.
- [Choose a patch type](patching.md): find the patch type that fits the change you want to make.
- [What's new in v3](new.md): Infix, iterators and async methods, .NET 11 and runtime hosts.

## Patch methods

- [Prefix](patching-prefix.md): run code before the original, change its arguments or skip it.
- [Postfix](patching-postfix.md): run code after the original and read or change its result.
- [Finalizer](patching-finalizer.md): run cleanup code after success or failure and handle exceptions.
- [Reverse patch](reverse-patching.md): call a copy of an original method through your own stub.

## Infix

- [Patch an operation](patching-infix.md): apply a prefix, postfix or finalizer to one operation inside a method.
- [Arguments and state](patching-infix-arguments.md): choose between the values of the operation and the values of the outer method, and keep a value for a later operation.
- [Iterators and async methods](patching-infix-async.md): patch code that the compiler moved, and keep values across `yield` and `await`.
- [Recipes and instruction edits](patching-infix-authoring.md): insert, replace or remove instructions and manage groups of patches.
- [Limits and unusual cases](patching-infix-limits.md): what an Infix cannot select and where it can surprise you.

## Transpilers

- [Rewrite instructions](patching-transpiler.md): change the IL code of a method.
- [Transpiler tutorial](patching-transpiler-tutorial.md): a complete transpiler, step by step.
- [CodeInstruction](patching-transpiler-codes.md): work with operands, labels and exception boundaries.
- [CodeMatcher](patching-transpiler-matcher.md): find a sequence of instructions and edit it.

## Coordinate your patches

- [Annotations and targets](annotations.md): tell Harmony which methods you patch and organize your patch classes.
- [Injected values](patching-injections.md): get arguments, results, instances and state into your patch methods.
- [Injection checks](patching-injection-checks.md): what Harmony checks when you patch, and how you turn a check off.
- [Ordering and priorities](priorities.md): control the order of your patches and the patches of other mods.
- [Execution flow](execution.md): see how Harmony combines all patches of a method.
- [Prepare, target, and clean up](patching-auxiliary.md): take part in the patching with helper methods.

## Extend Harmony

- [Host Harmony in a runtime](hosting.md): for runtimes that replace method bodies themselves and want to install the patches without the detour.
- [Import tokens](hosting-tokens.md): for host authors. What the token importer receives and what happens when it refuses a value.
- [Generics under a host](hosting-generics.md): one body for all instantiations of a generic method, and the rules for generic patch methods.
- [Locking, failures and reference hosts](hosting-rules.md): for host authors. The rules during an installation and the two hosts that the tests use.

## Reference guides

- [Reflection and logging](utilities.md): find members, read private values and write a log file.
- [Runtime edge cases](patching-edgecases.md): inlining, generics, native methods and other things that can get in your way.

For types, signatures and parameters, use the [API reference](../api/index.md).
