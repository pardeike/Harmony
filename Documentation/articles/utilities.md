# Reflection and logging

<div id="utilities"></div>

Harmony comes with a few helpers that make the daily work of a patch author easier. Two of them simplify reflection and one writes log files.

### AccessTools

To simplify reflection, Harmony has a helper class called `AccessTools`. Suppose you need the private game method `Foo.Bar()` for a patch. `AccessTools.Method(typeof(Foo), "Bar")` gives you the `MethodInfo` to pass to `harmony.Patch`. You can see this kind of lookup in [a patch that chooses its original in code](patching-auxiliary.md#targetmethod).

Here are the most commonly used members:

```csharp
public static readonly BindingFlags all
public static Type TypeByName(string name)
public static FieldInfo Field(Type type, string name)
public static PropertyInfo Property(Type type, string name)
public static MethodInfo Method(Type type, string name, Type[] parameters = null, Type[] generics = null)
public static ConstructorInfo Constructor(Type type, Type[] parameters = null, bool searchForStatic = false)
public static Type Inner(Type type, string name)
public static Type FirstInner(Type type, Func<Type, bool> predicate)
```

You don't have to think about binding flags with these methods. They find a member regardless of whether it is public or private, static or not. There is one exception. `Constructor` searches for instance constructors. If you leave out the parameter types, it looks for a constructor without parameters. To search for a static constructor instead, pass `searchForStatic: true`. `Constructor` also searches the base types. Use `DeclaredConstructor` if you only want the type that you pass.

One more method needs an explanation. `AccessTools.GetOutsideCaller()` returns the first visible method on the call stack that is outside of the current Harmony assembly. It compares assemblies, not namespaces. So it does not skip your code just because you use the `HarmonyLib` namespace. It can also return a method without a declaring type, such as a dynamic method.

Use `GetOutsideCaller()` for diagnostics only. The runtime can inline methods and use tail calls, and then the caller you expect is no longer on the stack. The method cannot bring that caller back. It also cannot reliably tell you which assembly contains your patches. If you need that assembly, select it yourself, for example with `typeof(MyPatchClass).Assembly`.

#### Calling a private constructor

Suppose a game has an `Item` class with a private constructor. You want to create several items, but you cannot write `new Item("Sword")` in your mod. With `AccessTools.ConstructorDelegate` you can look up the constructor once and call it as often as you like.

[!code-csharp[constructor](../examples/utilities.cs?name=constructor)]

Here, `typeof(string)` selects the constructor that takes a name. The static field keeps the delegate. Each call to `CreateItem` returns a new item. If you already have a `ConstructorInfo`, you can pass it to `ConstructorDelegate` instead of the type and parameter types.

The easiest way to declare the delegate is to give it the same parameters as the constructor and return the type you want to create. For a generic type, supply its type arguments, for example `List<Item>`. This also works for structs with a declared constructor. If the constructor takes a `ref` or `out` parameter, declare your own delegate with the same modifier.

### Traverse

Often the thing you want is buried deep inside other objects, like a field of a property of an object that some method returns. With plain reflection, every step costs you several lines of code. For this, Harmony contains a utility called `Traverse`. It lets you chain those steps. Think of it as LINQ for classes. Here are the main methods:

```csharp
// starting from a type or instance
public static Traverse Create(Type type)
public static Traverse Create(object root)
public static Traverse Create<T>()
public static Traverse CreateWithType(string name)

// digging deeper
public Traverse Type(string name)
public Traverse Field(string name)
public Traverse Property(string name, object[] index = null)
public Traverse Method(string name, params object[] arguments)
public Traverse Method(string name, Type[] paramTypes, object[] arguments = null)

// calling getter or method
public object GetValue()
public T GetValue<T>()
public object GetValue(params object[] arguments)
public T GetValue<T>(params object[] arguments)
public override string ToString()

// calling setter
public Traverse SetValue(object value)

// iterating
public static void IterateFields(object source, Action<Traverse> action)
public static void IterateFields(object source, object target, Action<Traverse, Traverse> action)
public static void IterateProperties(object source, Action<Traverse> action)
public static void IterateProperties(object source, object target, Action<Traverse, Traverse> action)
```

In the following example, `Foo` has a private factory method `MakeFoo`. The first line starts at the type and calls that method to get an instance. The second line starts at the instance, follows its private property `MyBar` and writes the static field `secret`. After that, `GetSecret()` returns the new value in uppercase:

[!code-csharp[example](../examples/utilities.cs?name=example)]

Most fields, properties and methods in that class hierarchy are private, but `Traverse` reaches all of them. It works with static members too and it caches its lookups. It also has built-in null protection. If one step in the chain meets `null`, `Traverse` passes `null` on, and `GetValue()` returns `null`. The typed `GetValue<T>()` then returns the default of `T`, for example `0` for an `int`. One more thing concerns structs. If a property returns a struct, `Traverse` works on a copy of it, and a value that you set in that copy does not reach the property.

### FileLog

For quick logging, use `FileLog`. In the [damage logging example](annotations.md#annotations), the postfix calls `FileLog.Log` after the game changes a player's health. With the default log settings, calling `TakeDamage(30)` on a new player adds the line `damage 30, health is now 70` to `harmony.log.txt` on the desktop.

Here are the most commonly used methods:

```csharp
public static void Log(string str)
// Appends str to the log, creating it if needed. The default is harmony.log.txt on the desktop.

public static void Reset()
// Deletes harmony.log.txt on your Desktop, also when you log to another path.

public static unsafe void LogBytes(long ptr, int len)
// Same as Log(string str) but logs a hex dump and MD5 hash.
```

#### Receiving messages in your own logger

If you write a mod loader, you may want patch errors in the same log as the rest of the game. With `FileLog.Subscribe` you get the exception, the Harmony ID and the original method when Harmony knows it. Your code still gets the exception from the patch call.

[!code-csharp[diagnostics](../examples/utilities.cs?name=diagnostics)]

This example listens only while `PatchAll` runs. Keep the subscription for as long as you need it and dispose it when you unload your mod. It receives messages from all users of the same Harmony assembly.

Choose `Info` to include calls to `FileLog.Log`. The default, `Debug`, also includes buffered lines when Harmony adds them and calls to `FileLog.Debug` when `Harmony.DEBUG` is on. The file settings still control the file. A subscription works even if you disable the file with `HARMONY_NO_LOG`.

Harmony calls your logger on the thread that reports the message. Several threads can call it at once. Keep it short and avoid waiting for another patch. If your logger throws, Harmony continues with the next logger. Messages you write inside the callback on that thread still go to the file as usual, but do not trigger another callback.

#### Environment variables

See [Controlling FileLog with Environment Variables](basics.md#controlling-filelog-with-environment-variables) for `HARMONY_DEBUG`, `HARMONY_NO_LOG` and `HARMONY_LOG_FILE`. `HARMONY_VALIDATE_STACK` is explained under [stack depth](patching-transpiler-codes.md#stack-depth).
