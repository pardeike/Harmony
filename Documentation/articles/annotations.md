# Annotations and targets

<div id="annotations"></div>

Instead of writing a lot of reflection code, you can describe your patches with annotations. They tell Harmony which original method you want to patch, which of your methods are the patches and which settings apply, for example a priority.

To keep things simple, each original method you want to patch usually gets its own "patch class". Put `[HarmonyPatch]` on that class, so that Harmony looks for your patch methods in it.

When you call harmony.**PatchAll(assembly)**, Harmony searches through all classes in that assembly and applies every patch class it finds.

Suppose the game has a class `Player` and you want to log each call of its method `TakeDamage`:

[!code-csharp[example](../examples/annotations_basic.cs?name=example)]

The annotations on the class tell Harmony to patch `Player.TakeDamage`. Pass the assembly that contains `MyPatches` to `PatchAll`. After that, a call of `TakeDamage(30)` on a new player writes `damage 30, health is now 70` to the log.

Inside the class, you can define **Prefix**, **Postfix**, **Finalizer** or **Transpiler** methods. Harmony finds them by their names. If you want another name, annotate the method with its patch type. For example, `[HarmonyPostfix]` makes a method called `LogResult` a postfix.

### Patch classes

Your patch class can be public or private. You can also make it static. Prefixes, postfixes, finalizers and transpilers can be public or private, and must be static. The patched original has no reference to an instance of your patch class. An ordinary patch can also come from a static [factory method](patching.md#patch-methods) that returns a `DynamicMethod`. Infix patches cannot use a factory.

If you want to apply only some patch classes, mark those classes with `[HarmonyPatchCategory]` and call harmony.**PatchCategory(assembly, category)**. To apply the classes that have no category, call harmony.**PatchAllUncategorized(assembly)**. `PatchAll(assembly)` applies the patch classes regardless of category.

![note] Always pass the assembly yourself. The overloads that guess the assembly are deprecated. Inlining and tail calls can make them select the wrong one. See [deprecated assembly overloads](basics.md#deprecated-assembly-overloads).

##### Limitations

![note] There is one thing to watch out for. Annotations are not ordered, even if they look like it in your source code. At runtime, the order of the methods in a class is undefined, and so is the order of several annotations on the same thing. So do not rely on that order. Also do not expect one annotation to overwrite another one that conflicts with it.

Normally this is not a problem. It becomes one when you put several prefixes into one class and expect them to run in the order of the source code. Use [priorities](priorities.md) in that case.

### Annotation alternatives

How you describe the original is up to you. You can combine several small annotations, or use one annotation that says everything at once.

#### Basic annotations

Each basic annotation defines one aspect of your original method. You combine them until the method is fully defined:

**Empty annotation**

```csharp
// The empty annotation marks the class as a patch class. Harmony will consider the class and its methods.
[HarmonyPatch]
```

**Class/Type annotation**

```csharp
// Use the type annotation to define the class/type that contains your original method/property/constructor
[HarmonyPatch(Type declaringType)]
```

**Name annotation**

```csharp
// Use the string annotation to define the name of the method or property
[HarmonyPatch(string methodName)]

// or for methods with overloads add an optional argument type array:
[HarmonyPatch(string methodName, params Type[] argumentTypes)]
```

**Method Type annotation**

```csharp
// Defines the type (Normal, Getter, Setter, Constructor ...) to be patched
[HarmonyPatch(MethodType methodType)]
```

**Arguments annotation**

```csharp
// For overloads this defines the argument types of the method/constructor
[HarmonyPatch(Type[] argumentTypes)]

// Since annotations cannot contain code and you cannot use .MakeByRefType(), the second
// form allows for an ArgumentType array defining the kind of each argument
// Normal, Ref, Out or Pointer. Both arrays need to have the same number of elements:
[HarmonyPatch(Type[] argumentTypes, ArgumentType[] argumentVariations)]
```

**Category annotation**

```csharp
// Use with Harmony.PatchCategory(assembly, category)
[HarmonyPatchCategory(string category)]
```

#### Combination annotations

Besides combining the basic annotations, you can pick one of the combination annotations to say the same thing in a more compact way:

```csharp
[HarmonyPatch(Type, string)]
[HarmonyPatch(Type declaringType, Type[] argumentTypes)]
[HarmonyPatch(Type declaringType, string methodName)]
[HarmonyPatch(Type declaringType, string methodName, params Type[] argumentTypes)]
[HarmonyPatch(Type declaringType, string methodName, Type[] argumentTypes, ArgumentType[] argumentVariations)]
[HarmonyPatch(Type declaringType, MethodType methodType)]
[HarmonyPatch(Type declaringType, MethodType methodType, params Type[] argumentTypes)]
[HarmonyPatch(Type declaringType, MethodType methodType, Type[] argumentTypes, ArgumentType[] argumentVariations)]
[HarmonyPatch(string methodName, Type[] argumentTypes, ArgumentType[] argumentVariations)]
[HarmonyPatch(string methodName, MethodType methodType)]
[HarmonyPatch(MethodType methodType, params Type[] argumentTypes)]
[HarmonyPatch(MethodType methodType, Type[] argumentTypes, ArgumentType[] argumentVariations)]
```

#### Examples

To patch method **String.ToUpper()**, you have to say which overload you mean, because `ToUpper` has more than one. An empty array of argument types selects the overload without arguments:

```csharp
[HarmonyPatch(typeof(String))]
[HarmonyPatch("ToUpper", new Type[] { })]
```

To patch the setter for a property **Account** in class **MyClass**:

```csharp
[HarmonyPatch(typeof(MyClass))]
[HarmonyPatch("Account", MethodType.Setter)]
```

To patch method **String.IndexOf(char, int)**:

```csharp
[HarmonyPatch(typeof(String))]
[HarmonyPatch("IndexOf")]
[HarmonyPatch(new Type[] { typeof(char), typeof(int) })]

//or

[HarmonyPatch(typeof(String), "IndexOf", new Type[] { typeof(char), typeof(int) })]
```

#### Constructors

To patch constructors, you use the annotations that contain a `MethodType` argument and set it to `MethodType.Constructor`:

```csharp
// default constructor:
[HarmonyPatch(typeof(TestClass), MethodType.Constructor)]
// or with an overload:
[HarmonyPatch(typeof(TestClass), MethodType.Constructor, new Type[] { typeof(int) })]
// same with multiple rows:
[HarmonyPatch(typeof(TestClass))]
[HarmonyPatch(MethodType.Constructor)]
[HarmonyPatch(new Type[] { typeof(int) })]
```

For a static constructor, use `MethodType.StaticConstructor`.

<div id="getterssetters"></div>

#### Getters and setters

To patch a property you use the annotations that contain a `MethodType` argument and set it to `MethodType.Getter` or `MethodType.Setter`:

```csharp
// in one row:
[HarmonyPatch(typeof(TestClass), "GameInstance", MethodType.Getter)]
// in two rows:
[HarmonyPatch(typeof(TestClass))]
[HarmonyPatch("GameInstance", MethodType.Getter)]
```

#### Generic methods

To patch a method with a generic signature, you have to patch a specific version of it. An ordinary patch cannot target the open definition. For example, you cannot patch `TestClass<T>.AddItem`, but you can patch `TestClass<string>.AddItem`. Generics have more surprises, so also read about the [generic sharing limits](patching-edgecases.md#generics).

```csharp
[HarmonyPatch(typeof(TestClass<string>), "AddItem")]
```

#### Patching multiple methods

If you want to apply one patch to many methods and still use annotations, add `TargetMethods()` to your patch class and return the methods that you want to patch. The class then only has an empty `[HarmonyPatch]`, because the originals come from `TargetMethods()`. Remove all annotations that name a single original, on the class and on its patch methods. In the example, `someAssembly` stands for the assembly that you want to search. The following patch class adds a prefix to every method that matches. The second filter keeps the methods that Harmony can patch. They have a body and no open generic parameters. Make sure that your filter finds at least one method. With an empty list, Harmony looks for the original in the annotations, finds none there and throws. The prefix uses `__args` and `__originalMethod` to handle all of them with the same code:

[!code-csharp[example](../examples/annotations_multiple.cs?name=example)]

### Combining annotations

Harmony combines the annotations on the class with the annotations on each patch method to find the original. The class can name the type and each patch method can name its own original. In the example, `SomeType`, `TypeA`, `TypeB` and `TypeC` stand for types in your game. Use the names of methods that those types declare.

[!code-csharp[example](../examples/annotations_combining.cs?name=example)]

If you apply `MyPatches1`, a call to `SomeType.SomeMethod1` runs `Postfix1` after the original returns. A call to `SomeType.SomeMethod2` runs `Postfix2` instead.

If the class already has `[HarmonyPatchCategory]`, you can leave out the `[HarmonyPatch]` on the class. Then give each patch method its own target annotations, or choose the originals in [`TargetMethod` or `TargetMethods`](patching-auxiliary.md#targetmethod).

[note]: ../images/note.png
