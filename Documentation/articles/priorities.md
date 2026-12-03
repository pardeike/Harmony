# Ordering and priorities

<div id="priorities"></div>

Many mods can patch the same method, so the order of their patches matters. With Harmony, that order is not the order in which the mods were loaded. A mod that comes last can still add a patch that runs first. You control this with annotations on your patch methods:

- **[HarmonyPriority(int)]**
  Sets the priority of this patch. A patch with a higher priority runs earlier. Defaults to `Priority.Normal` (400).

- **[HarmonyBefore(string[])]**
  Runs this patch before the patches that belong to any of the given Harmony ids.

- **[HarmonyAfter(string[])]**
  Runs this patch after the patches that belong to any of the given Harmony ids.

Harmony orders each patch type on its own. So a priority compares a prefix only with other prefixes, a postfix only with other postfixes, and so on. `HarmonyBefore` and `HarmonyAfter` can override the order that the priorities give.

There is one fixed rule for postfixes. Those that return `void` run before all [pass-through postfixes](patching-postfix.md#pass-through-postfixes), whatever their priorities are.

Suppose two plugins patch the same method of a game. Each plugin is its own assembly and passes that assembly to `PatchAll`.

The game calls its private method `Foo.Bar()`. Harmony can patch it by name:

[!code-csharp[example](../examples/priorities.cs?name=foo)]

Plugin 1 adds a postfix that changes the result to "new secret 1":

[!code-csharp[example](../examples/priorities.cs?name=plugin1)]

Plugin 2 adds a postfix that changes the result to "new secret 2":

[!code-csharp[example](../examples/priorities.cs?name=plugin2)]

If Plugin 1 patches first, the game gets "new secret 2". Both postfixes have the same priority. Plugin 2 added its postfix later, so that postfix runs second and replaces the result of the first one.

If you write Plugin 1, you can tell Harmony to run your postfix after Plugin 2's postfix:

[!code-csharp[example](../examples/priorities.cs?name=plugin1b)]

Now your postfix runs after the one from `net.example.plugin2`. For a postfix, running last means that you have the final say about the result. Alternatively, you could annotate your postfix with `[HarmonyPriority(Priority.Low)]`. That also puts it after the postfix of Plugin 2, which has normal priority.

All priority annotations are also valid on the class. They then apply to all patch methods in that class at the same time. A patch method can still have its own. Its `HarmonyBefore` or `HarmonyAfter` list then replaces the list of the class. For the priority, Harmony uses the higher value of the two.

The `HarmonyBefore` and `HarmonyAfter` rules of several mods can form a circle. For example, two mods might each ask to run before the other. When the rules prevent Harmony from sorting the remaining patches, it drops an unresolved rule and tries again. It can also drop a rule for a patch that is waiting on the circle.
