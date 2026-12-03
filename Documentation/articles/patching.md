# Choose a patch type

<div id="patching"></div>

To change a method, you write methods of your own and hand them to Harmony. These methods are called patches. Harmony has several types of patches and each type can do different things. So the first step is to pick the right one.

A good rule is to choose the smallest patch that does the job. If you only want to adjust a return value, a postfix is often enough. If you only care about one call inside a long method, an Infix patches just that call and you don't have to rewrite the instructions around it. Small patches are easier to write, and they get along better with the patches of other mods.

| I want to… | Start with | Where it applies |
| --- | --- | --- |
| Change arguments or skip a method | [Prefix](patching-prefix.md) | Before each call of the method |
| Read or change a result | [Postfix](patching-postfix.md) | After the original returns, also when a prefix skipped it |
| Clean up on failure or handle an exception | [Finalizer](patching-finalizer.md) | When a call of the method finishes or throws |
| Change a selected call, field access, or other operation | [Infix](patching-infix.md) | Only the operations you select inside a method |
| Rewrite instructions directly | [Transpiler](patching-transpiler.md) | The instructions of the method, when Harmony builds it |
| Call a copy of an original implementation | [Reverse patch](reverse-patching.md) | A stub method in your own code |

## Runtime flow

This is how the patch types work together each time someone calls a patched method:

[!include[Patch execution](../includes/patch-flow.md)]

## Concept

A patch is a method that you define and hand to Harmony. Most patches run in the context of the original method. The type of a patch decides when your code runs and what it can change.

#### Types of patches

The **prefix** and the **postfix** are the easiest to understand. You write them as simple static methods. A prefix runs before the original. A postfix runs after the original has completed, and also after a prefix has skipped it.

A **transpiler** is different. It does not run together with the original. Harmony calls it at an earlier stage, when it builds the replacement method. The compiler has turned the C# code of the original into simple instructions, called IL. The transpiler receives these instructions and returns a changed list of them. So it runs when you patch, not each time someone calls the method. Each later call then runs the changed instructions.

A **finalizer** deals with exceptions. It receives an exception that a prefix, the original or a postfix has thrown. It can observe that exception, replace it or suppress it. This matters because the other patch types have no such protection. Without a finalizer, an exception skips the remaining patches and reaches the caller.

An [Infix](patching-infix.md) is new in Harmony 3. It takes the prefixes, postfixes and finalizers you already know and applies them to an operation _inside_ a method instead of the whole method. Such an operation can be a call to a method or property, a field read or write, the construction of an object or the load of a literal value. Only the operations you select change. Other callers of the same member stay as they are, and so do the operations you did not select.

Finally, there is the **reverse patch**. It works in the opposite direction. It does not change a foreign method. It copies the original into a stub method of yours, so you can call it from your own code. You can even transpile that copy.

#### Patches need to be static

Patch methods must be static. The stub of a [reverse patch](reverse-patching.md) is the only exception. The reason is that many mods can patch the same original. Whenever someone adds or removes a patch, Harmony builds the method again with the patches of everybody. To do that, it stores a reference to each static patch method. It does not create instances of your patch class and it does not keep any.

So where do you keep your data? If a value belongs to one call of the patched method and has to travel between patches in the same class, use `__state`. A static field is shared by all calls. Use a static field when you want exactly that, not for a value that each call needs on its own.

See [Commonly unsupported use cases](#commonly-unsupported-use-cases) if you are unsure whether Harmony can patch your method.

## Patch class

With manual patching, your patch methods can live in any class you like, because you point Harmony to them yourself. With annotations, you group them in a patch class and Harmony finds them for you.

**Layout**
The class can be static or not, public or private. It doesn't matter. To make Harmony find it, mark it with `[HarmonyPatch]`. You use annotations to describe the target as well, which is the original method you want to patch. Inside the class, you define your patches as static methods. Harmony recognizes them by a special name such as `Prefix`, or by an attribute such as `[HarmonyPrefix]`. It is common to have fields and helper methods in the class too.

**Combining attributes**
Harmony combines the target annotations on the class with those on each patch method. For example, you can put the declaring type on the class and the method name on a patch method. See [combining annotations](annotations.md#combining-annotations).

## Patch methods

Harmony identifies your patch methods and their helper methods **by name**. If you prefer to name your methods differently, use attributes to tell Harmony what they are:

```csharp
[HarmonyPatch(typeof(SomeGameClass), "SomeMethod")]
class Patch
{
	static void Prefix()
	{
		// this method uses the name "Prefix", no annotation necessary
	}

	[HarmonyPostfix]
	static void MyOwnName()
	{
		// this method is a Postfix as defined by the attribute
	}
}
```

If you patch manually, the names of your methods don't matter at all. You get the `MethodInfo` of each patch method yourself, wrap it in a `HarmonyMethod` and pass it to `Patch()`.

![note] Patch methods _must_ be static but you can define them public or private. They cannot be dynamic methods but you can write static patch factory methods that return dynamic methods. Harmony calls the factory each time it builds the replacement and uses the method that the factory returns:

```csharp
[HarmonyPatch(typeof(SomeGameClass), "SomeMethod")]
class Patch
{
	// a factory is static, takes the original as its only argument
	// and returns either a MethodInfo or a DynamicMethod
	[HarmonyPrefix]
	static MethodInfo PrefixFactory(MethodBase originalMethod)
	{
		// choose or create the prefix for this original
		return AccessTools.Method(typeof(Patch), nameof(MyPrefix));
	}

	static void MyPrefix()
	{
		// the prefix that the factory returns
	}
}
```

### Method names

The names of the patch types are **Prefix**, **Postfix**, **Transpiler** and **Finalizer**. A [reverse patch](reverse-patching.md) and an [Infix](patching-infix.md) are marked with their own annotations. Harmony also knows the method name `ReversePatch`. If you patch with annotations, you can also use the [helper methods](patching-auxiliary.md) **Prepare**, **TargetMethod**, **TargetMethods** and **Cleanup**.

Each of those names has a matching attribute that starts with `[Harmony...]`. So you don't have to call one of your methods "Prepare". You can call it anything and decorate it with `[HarmonyPrepare]`.

## Patch method types

Each patch type has its own rules. Prefixes, postfixes and finalizers have one thing in common. They can receive [injected values](patching-injections.md) as parameters, for example the arguments of the original.

### Prefix

A prefix is a method that is executed before the original method. It is commonly used to:

- access and edit the arguments of the original method
- set the result of the original method
- skip the original method
- set custom state that can be recalled in the postfix
- run code before the original

### Postfix

A postfix is a method that is executed after the original method. It also runs after a prefix has skipped the original, but it does not run after an exception. It is commonly used to:

- read or change the result of the original method
- access the arguments of the original method
- read custom state from the prefix

### Transpiler

A transpiler changes the IL instructions of the original method. Use it in the advanced case where the other patch types cannot express your change.

### Finalizer

A finalizer is a method that executes when the prefixes, the original and the postfixes have finished, or when one of them throws. Harmony wraps the original method, all prefixes and all postfixes in try/catch logic. It then calls the finalizer either with `null` (no exception) or with the exception that occurred. It is commonly used to:

- run cleanup code on success and on failure
- handle exceptions and suppress them
- handle exceptions and alter them

## Commonly unsupported use cases

Harmony only patches within the current AppDomain.

Currently, support for generic types and methods is experimental and can give unexpected results. See [runtime edge cases](patching-edgecases.md#generics) for more information.

If the runtime has already inlined a call into another method, that call can bypass your patch. See [Inlining](patching-edgecases.md#inlining).

[note]: ../images/note.png
