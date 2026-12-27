# CodeMatcher

<div id="patching"></div>

One of the most useful tools for writing a transpiler is the [CodeMatcher](../api/HarmonyLib.CodeMatcher.yml).

A `CodeMatcher` is like a cursor that moves through the IL code. First you search for a specific sequence of instructions. Then you insert, remove or replace instructions at the position of the cursor. To describe what you search for, you use [CodeMatch](../api/HarmonyLib.CodeMatch.yml) and [Code](../api/HarmonyLib.Code.yml).

## Use case

Let's say you write an API that provides events to other mods. The game has a base class `DamageHandler` that manages damage and the death animation. Its method `DamageHandler.Apply()` handles the damage, and it calls `DamageHandler.Kill()` when the character dies. You want to raise an `OnDeath` event at exactly that moment.

You cannot simply patch `Kill()`. Other methods call `Kill()` too, and those calls must not trigger your event. So the plan is to find the call to `Kill()` inside `Apply()` and to replace it with a call to your own method `MyDeathHandler()`:

[!code-csharp[example](../examples/patching-transpiler-codematcher.cs?name=replacement)]

`MatchStartForward` moves the cursor to the call. `Set` then turns that instruction into a call to `MyDeathHandler`. The instruction stays where it is, so a branch that jumps to it still arrives at the right place. This works because `MyDeathHandler` takes the same values from the stack as `Kill()` did: the `DamageHandler` instance and the `Player`.

Two methods in the example are left for you to fill in. `TargetMethods()` returns the `Apply` methods that you want to change. To try the patch on one method first, add `AccessTools.DeclaredMethod(typeof(DamageHandler), nameof(DamageHandler.Apply), new[] { typeof(Player) })` to `result`. The argument types make the lookup work when `Apply` has overloads. `MyDeathHandler` contains your own code. Keep in mind that the original no longer calls `Kill()` at this place. So `MyDeathHandler` has to call `handler.Kill(player)` itself and raise the event before or after it.

Apply the class with `harmony.CreateClassProcessor(typeof(DamageHandler_Apply_Patch)).Patch()`, or apply all patch classes of your assembly with `harmony.PatchAll(assembly)`. From then on, each time `Apply` reaches that place, it calls `MyDeathHandler` instead of `Kill()`. Code that calls `Kill()` directly is not affected.

The line in between is just as important. `ThrowIfInvalid()` throws an exception if the search found nothing. A game update can change `Apply()` so that your pattern no longer matches. With this check, you learn right away which patch needs a revision. If you do not want an exception, call `ReportFailure(original, logger)` after the search. It reports the failure to the logger that you pass, and it returns `true` if the search failed. If it returns `true`, return the instructions unchanged before you call `Set`. To get the original, add a `MethodBase original` parameter to your transpiler.

There is also `ThrowIfNotMatchForward()`. From a valid cursor position, it checks whether the pattern matches at that position or somewhere after it. It does not move the cursor. In the following variant, `Start()` sets that position, and `MatchStartForward()` then moves to the match:

[!code-csharp[example](../examples/patching-transpiler-codematcher.cs?name=replacement_alt)]

In this scenario, it is likely that not every method you target calls `Kill()`. Then a missing match is not an error. You can check whether the match succeeded and make the change only in that case. `Start()` puts the cursor back at the start so that you can search for something else:

[!code-csharp[example](../examples/patching-transpiler-codematcher.cs?name=check_matcher)]

`Kill()` could also be called more than once. For this, use `Repeat()`. It runs your action for each match and passes the current matcher to it. After your action, it searches again from the current position. So your action must move past the match or change it, as `SetAndAdvance()` does in the example. Otherwise the search finds the same instruction again and never ends. Optionally, you can give `Repeat()` a second action that is called if nothing matches. That action receives an error message:

[!code-csharp[example](../examples/patching-transpiler-codematcher.cs?name=repeat)]

![note] `Repeat()` repeats `Match...()` searches only, not `Search...()`. If your action needs another `Match...()`, do it on a clone of the matcher (`CodeMatcher.Clone()`). Otherwise you replace the pattern that `Repeat()` is repeating.

## Match fields and properties

A pattern often needs "the instruction that reads this field" or "the call to this property". `CodeMatch` has ready-made matches for that. `CodeMatch.LoadsField` and `CodeMatch.StoresField` match an access to a field. `CodeMatch.GetsProperty` and `CodeMatch.SetsProperty` match a call to the getter or the setter of a property. You pass the member itself, or a lambda that names it:

```csharp
CodeMatch.LoadsField(() => default(Character).health)
CodeMatch.GetsProperty(() => default(Character).Health)
CodeMatch.SetsProperty(typeof(Character).Property("Health"))
```

The lambda only names the member. It never runs, so an expression like `default(Character).health` is safe.

For an ordinary virtual property call, C# uses the accessor of the base declaration in the IL. To match that call, pass the base property or use a lambda. If the code calls an override directly, pass the property that declares the accessor named in the IL. For example, if `C` inherits `B` and `B` overrides `A.Health`, a call to `base.Health` in `C` names the accessor in `B`.

## Match a constructor or an indexer

Suppose you want to find where a game creates a list of item names and then reads an item from it. Use a lambda to select the constructor and another one to select the getter of the indexer.

[!code-csharp[selection](../examples/patching-transpiler-codematcher.cs?name=selection)]

The numbers in the lambdas select the overloads. The match works for any capacity and any index. Harmony reads the expressions without creating a list or looking up an item.

For the property itself, use `GetPropertyInfo` with a lambda that takes no arguments. If your lambda takes the instance as an argument, use `GetPropertyInfoFor<T, TResult>`.

If you used `GetPropertyInfo<T, TResult>` in rc.12, change the name to `GetPropertyInfoFor` when you recompile. The compiler could select the rc.12 overload even if your code previously called `GetPropertyInfo(LambdaExpression)`. To keep that earlier call, use `GetPropertyInfo((LambdaExpression)expression)`. Mods already compiled with rc.12 can still call the original overload.

Both `GetPropertyGetter` and `GetPropertySetter` take a lambda that reads the property. They also work with indexers. If the property has no setter, `GetPropertySetter` throws an `ArgumentException`.

A cast around the expression does not change the selected member. Array access has no indexer property. For a constructor, use a plain `new` expression without an object or collection initializer. A struct's implicit default value has no constructor to select.

[note]: ../images/note.png
