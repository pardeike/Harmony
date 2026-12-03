# Introduction

_Harmony - a library for patching, replacing and decorating .NET methods during runtime._

If you want to change how an existing application or game works and you don't have its source code, Harmony is made for you. It lets you run your own code before or after a method. It lets you change the instructions inside a method. It can even patch one single operation in the middle of a method. All of this happens in memory while the application runs. The files on disk stay untouched.

<div class="guide-links">
  <a href="basics.md"><strong>Install and apply patches</strong><span>Set up the library and apply your first patch class.</span></a>
  <a href="patching.md"><strong>Choose a patch type</strong><span>Find the kind of patch that fits the change you want to make.</span></a>
</div>

## Prerequisites

Harmony works with all languages that compile to [CIL](https://wikipedia.org/wiki/Common_Intermediate_Language), the intermediate byte code of .NET and [Mono](<https://wikipedia.org/wiki/Mono_(software)>). Most people write their patches in C#, but you don't have to.

Harmony 3 supports .NET 11 in addition to the runtimes it supported before.

There is one hard requirement. Harmony builds new methods on the fly, so the runtime must allow it to generate and execute code. For a Unity game, this depends on the scripting backend and the target platform. A game that uses IL2CPP is compiled ahead of time and has no `System.Reflection.Emit`. The patching that this documentation describes needs a compatible managed runtime. See [Unity's scripting restrictions](https://docs.unity3d.com/6000.0/Documentation/Manual/scripting-restrictions.html) for details.

### Bootstrapping and injection

Harmony does not bring your code into an application. If the application is not designed to run foreign code, you need a way to execute at least the few lines that start the patching. This is usually done with a loader. Here are some common loaders (the list is incomplete):

- [Unity Doorstop](https://github.com/NeighTools/UnityDoorstop)
- [BepInEx](https://github.com/BepInEx/BepInEx)
- [UnityAssemblyInjector](https://github.com/avail/UnityAssemblyInjector)
- [MonoJunkie](https://github.com/wledfor2/MonoJunkie)
- [MInjector](https://github.com/EquiFox/MInjector)
- [net-core-injector](https://github.com/StackOverflowExcept1on/net-core-injector)
- and more...

Some games support user dlls directly. They usually call them mods. [RimWorld](https://rimworldwiki.com/wiki/Modding_Tutorials) is such a game. It loads your assembly for you, so you need no loader.

### Dependencies

Harmony needs a few other libraries to do its work. The standard `Lib.Harmony` package merges them into one single dll, so you have only one file to care about. The `Lib.Harmony.Thin` package keeps them separate, in case you want to supply them yourself. In both cases, choose a target framework that your application supports. See [Getting Started](../index.md#getting-started).

## Altering functionality (patching)

In general, if you want to change an application that you have no source code for, you have two principles to choose from:

1. Alter dll files on disk
2. Re-point method implementations (hooking)

Altering dll files is not always a good solution. For example

- an anti-cheat system might block it
- two separate edits of the same file overwrite each other
- it has to be done before and outside the original application

Harmony uses a variation of hooking. It focuses only on runtime changes that don't affect files on disk. That gives you some nice properties:

- patches from multiple mods can share the same method
- it works with existing mod loaders
- you can make changes dynamically or conditionally
- the order of patches is flexible
- you can patch other mods too

## How Harmony works

Many patch libraries only let you replace the original method with your own. Harmony goes one step further and lets you:

- keep the code of the original method
- execute your code before and/or after it
- modify its IL instructions
- combine patches from multiple authors on the same method without conflicts

If you want to see how these pieces fit together, read [how a patched method runs](patching.md#runtime-flow) before you choose a patch type.

## Hello world example

Let's look at a complete example. This is the original code of some game. `DoSomething` counts up while the game is running and returns ten times the counter:

[!code-csharp[example](../examples/intro_somegame.cs?name=example)]

Now you patch it with Harmony annotations. The prefix runs before `DoSomething` and sets `isRunning` to true. If `counter` is above 100, the prefix returns false and that skips the original. Otherwise it sets `counter` back to zero. The postfix runs after `DoSomething` and doubles the result.

The patch methods get what they need through parameters with special names. `__instance` is the object that `DoSomething` was called on. `___counter`, with three underscores, is the field `counter` of that object. `__result` is the return value. The `ref` keyword lets a patch change the value. For `isRunning`, the prefix shows another way. `AccessTools.FieldRefAccess` gives you access to a field by its name, also when the field is private:

[!code-csharp[example](../examples/intro_annotations.cs?name=example)]

With this patch, a call to `DoSomething` with a `counter` of 5 returns 20. The prefix sets `counter` to zero, the original counts up to 1 and returns 10, and the postfix doubles that. If `counter` is above 100, the original does not run and nobody sets a result. The postfix then doubles the default value, which is 0.

If you prefer to write the reflection code yourself, you can patch manually instead. You look up the original and your patch methods and hand them to `Patch()`:

[!code-csharp[example](../examples/intro_manual.cs?name=example)]

Both ways apply a prefix and a postfix to `DoSomething`. The manual example only shows how you apply them, so its two patch methods are still empty. The next page, [Install and apply patches](basics.md), explains each step.

## Limits of runtime patching

![note] Harmony can't do everything. Make sure you understand the following:

- Harmony changes **method bodies**. This includes constructors and the getters and setters of properties.

- Most patches need a method that has an IL body. A [native method](patching-edgecases.md#native-external-methods) has none, so you have to give it a replacement implementation.

- Methods that are too small might get [inlined](https://wikipedia.org/wiki/Inline_expansion) and your patches will not run.

- You cannot add fields to classes and you cannot extend enums (they get compiled into numbers).

- Patching generic methods or methods in generic classes is tricky and might not work as expected.

- .NET 11 has a new kind of async method. See [runtime async](patching-edgecases.md#runtime-async-in-net-11) to learn which of those methods you can patch and when your patches run.

[note]: ../images/note.png
