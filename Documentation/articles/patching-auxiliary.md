# Prepare, target, and clean up

<div id="auxiliary-patch-methods"></div>

<div id="patching"></div>

If you patch manually, you are in full control. You decide when to patch and you handle your own state and resources. With annotations, Harmony does the patching for you. So you need another way to take part in that process. For this, a patch class can contain a few helper methods with special names. They let you run code before and after the patching of that class. They also let you choose the methods to patch with code instead of annotations.

Each of these helper methods can take up to three optional arguments. Harmony injects them by type, so you can call them anything you like:

- `MethodBase original` - the current original being patched. It is `null` in `TargetMethod` and `TargetMethods`, because they run before Harmony knows the original
- `Harmony harmony` - the current Harmony instance
- `Exception ex` - only valid in `Cleanup` and receives a possible exception

Here is a simple example that patches a method inside a private type. The patch class has no annotation that names the original. It finds the type and the method with reflection in `TargetMethod`. The names `TheClass`, `Stuff` and `SomeMethod` stand for the class, the private type and the method in your game. `FirstInner` and `FirstMethod` return the first match, so make their conditions specific enough:

[!code-csharp[example](../examples/basics.cs?name=target_method)]

## Prepare

Before the patching, Harmony gives you a chance to prepare your state. For this, Harmony searches for a method called

```csharp
static void Prepare(...)
static void Prepare(MethodBase original, ...)
static bool Prepare(MethodBase original, ...)
// or
[HarmonyPrepare]
static void MyInitializer(...)
static void MyInitializer(MethodBase original, ...)
static bool MyInitializer(MethodBase original, ...)
```

Suppose your mod has a setting that turns its trade price changes on or off. Add `static bool Prepare() => MySettings.changePrices;` to the patch class. If the setting is off, Harmony skips the class and the game keeps its prices.

Harmony can call `Prepare` more than once. That is why it is a good idea to inject `original`. The first call comes before any patching in the class starts, and `original` is `null`. If `Prepare` returns `false` in that call, Harmony skips the whole class. Otherwise, Harmony calls it once for each method it is about to patch, and `original` tells you which one. If it returns `false` for one of the methods, Harmony skips only that method.

A [reverse patch](reverse-patching.md) in the class is different. Harmony applies it after the first call and before the calls for the single methods. So only the first call can prevent it.

## TargetMethod

Most of the time, you define the method you want to patch with `HarmonyPatch` annotations on the class. Sometimes that is not enough and you have to calculate the method with code. Then the class only keeps an empty `[HarmonyPatch]`. Remove the annotations that name the original, also on the patch methods. Harmony searches for a method called

```csharp
static MethodBase TargetMethod(...)
// or
[HarmonyTargetMethod]
static MethodBase CalculateMethod(...)
```

This method returns the `MethodBase` of the method to patch. It must never return `null`. If you want to skip the patching under some condition, use `Prepare()` for that.

## TargetMethods

If you want to apply the same patches to several methods, use `TargetMethods`. It works like `TargetMethod`, except that it returns an enumeration of `MethodBase` instead of a single one:

```csharp
static IEnumerable<MethodBase> TargetMethods(...)
// or
[HarmonyTargetMethods]
static IEnumerable<MethodBase> CalculateMethods(...)
```

A typical implementation would `yield` the results like this. The names in it stand for the methods of your game. Each lookup must find its method, because Harmony rejects a `null` entry:

[!code-csharp[example](../examples/patching-auxiliary.cs?name=yield)]

Do not return an empty enumeration to skip the patching. Harmony then looks for the original in the annotations and fails if there is none. Use the first call of `Prepare()` for that too, the one where `original` is `null`. It happens before Harmony asks for the targets.

## Cleanup

After the patching, Harmony gives you a chance to clean up your state. For this, Harmony searches for a method called

```csharp
static void Cleanup(...)
static void Cleanup(MethodBase original, ...)
static Exception Cleanup(MethodBase original, ...)
// or
[HarmonyCleanup]
static void MyCleanup(...)
static void MyCleanup(MethodBase original, ...)
static Exception MyCleanup(MethodBase original, ...)
```

`Cleanup` is the mirror image of `Prepare`. Harmony calls it after each original that the patch class tries to patch, with `original` set to that method. It also does so for an original that `Prepare` has skipped. A reverse patch gets no call of its own. Then it calls `Cleanup` one last time for the whole class, with `original` set to `null`. If the first `Prepare` call skipped the whole class, only this last call happens. An exception in `Prepare` changes this. If the first `Prepare` call throws, Harmony reports the error and calls no `Cleanup`. If a `Prepare` call for one method throws, Harmony only makes the last call for the whole class.

`Cleanup` is also the place to deal with an error that happens during patching. Inject an `Exception` to learn what went wrong. For example, `static void Cleanup(MethodBase original, Exception ex)` can write the name of the method and `ex.Message` to your log when both are not `null`. If you can cast it to `HarmonyException`, you may get more details. Finally, you can give `Cleanup` the return type `Exception`. Then you return an exception to replace the error, or `null` to suppress it. A `Cleanup` that returns `void` leaves the error as it is. Keep in mind that Harmony calls `Cleanup` after it has patched the method. If your `Cleanup` returns an exception for a method that was patched without an error, Harmony reports that exception, but the patches of that method stay.
