# Rewrite instructions

<div id="transpiler"></div>

<div id="patching"></div>

A transpiler is different from the other patch types. A prefix or a postfix runs each time the original method is called. A transpiler does not. Harmony runs it while it builds the replacement method, and the transpiler changes the code of the original before that code is used. You can see it as an extra compiler stage. Except that at this point there is no C# anymore. What you change is IL code, the instructions that the compiler created from the C# source.

Use a transpiler in the advanced case where the other patch types cannot express your change and you want to modify the original in detail. It is commonly used to:

- insert a call to one of your own static methods at a specific place
- remove a part of the original
- change a value, a field or a method call that the original uses

In general, you want to change as little as possible. Other mods can add transpilers to the same method, and a game update can change the method. So do not depend on fixed positions or counts. Search for an instruction that is distinctive and work from there. That keeps your transpiler working next to others and in future versions.

[!include[Build and runtime phases](../includes/transpiler-phases.md)]

The basic API of a transpiler looks like this:

```csharp
static IEnumerable<CodeInstruction> Transpiler(<arguments>)
// or
[HarmonyTranspiler]
static IEnumerable<CodeInstruction> MyTranspiler(<arguments>)

// Arguments are identified by their type and can have any name:
IEnumerable<CodeInstruction> instructions // [REQUIRED]
ILGenerator generator // [OPTIONAL]
MethodBase original // [OPTIONAL]
```

A typical transpiler looks like this:

[!code-csharp[example](../examples/patching-transpiler.cs?name=typical)]

This transpiler looks at each instruction of the original. In front of the instruction that stores a value into `someField`, it adds a call to `MyExtraMethod`. IL instructions pass values to each other on a stack. The store takes the object and the new value from there. `MyExtraMethod` takes no arguments and returns nothing. So the call leaves the stack as it is, and the store still finds its values there. All other instructions pass through unchanged. If it never finds that instruction, it calls `ReportError`. That name stands for your own way to report the problem, for example a log entry or an exception. Without that check, you would not notice that your transpiler stopped working after a game update.

A transpiler runs while Harmony builds the method and not during a call. It is ordinary code, so it can read what exists at that moment, for example a setting of your mod. But the arguments and the local variables of a later call do not exist yet. What a transpiler can do is insert code that reads them later, when the method runs.

Harmony does not run your transpiler only once. Every time the patches of the method change, Harmony builds the replacement again. Then it runs all transpilers of that method again, one after the other. Each transpiler receives the output of the one before it.

<div id="basic-transpiler-tutorial"></div>

## Where to go next

The [transpiler tutorial](patching-transpiler-tutorial.md) goes through a complete example step by step. It reads the IL of a game method, uses a distinctive string to find a block of code and removes a check from the method.

[CodeInstruction](patching-transpiler-codes.md) explains the parts of an instruction, labels and the stack. [CodeMatcher](patching-transpiler-matcher.md) finds and edits a sequence of instructions with less code.
