# Runtime edge cases

<div id="patching"></div>
<div id="edge-cases"></div>

Patching at runtime is very flexible, but it has its downsides. This page describes the edge cases that need a workaround, that are hard to solve or that are sometimes impossible.

## Inlining

When the runtime [inlines a method](https://mattwarren.org/2016/03/09/adventures-in-benchmarking-method-inlining), it copies the code of that method into the caller. At that place, there is no call anymore. So if you patch the method, the inlined copy does not notice and your patch does not run there.

The solution depends on your situation. If you have control over the host application, it may help to disable inlining. If you don't, you have to redesign your patch and find a method higher up in the call chain that is not inlined. Sometimes that means patching all the methods that call the inlined method. `TargetMethods()` is your friend here.

## Calling base methods

Sometimes the class you patch overrides a method of its base class, and in your patch you want to call that base implementation. Writing `base.SomeMethod()` in your patch does not do what you expect. It refers to the base of your patch class, not to the base of the class you patch.

The reason is that your compiler resolves `base.SomeMethod()`. It creates IL code that targets one specific method. At runtime, there is no simple way around this either. The solution is a [reverse patch](reverse-patching.md). It copies the base implementation into a stub of your own that you can then call:

[!code-csharp[example](../examples/patching-edgecases.cs?name=example)]

[Apply the patch class](basics.md#patching-using-annotations) and call `Method()` on a `SubClass`. The call prints `base`, because the prefix calls the copy of the base implementation. The override itself still runs and returns its own result.

See this [gist](https://gist.github.com/pardeike/45196a8b8ef331f38b14e1a7e5ee1782) for an example and a comparison.

## Runtime async in .NET 11

Until .NET 11, an async method was the work of the C# compiler. The compiler moved your code into a hidden type, called a state machine, and its method `MoveNext`. In .NET 11, the runtime can do this work itself. Such a method is called a runtime-async method. Its code stays in the method you see, and there is no `MoveNext`.

Harmony can patch a runtime-async method if it is concrete and not generic, and if its declaring type is not generic. The return type can be `Task`, `Task<T>`, `ValueTask` or `ValueTask<T>`. It does not matter how the caller is compiled. Your patch runs for ordinary callers and for runtime-async callers.

Where you patch depends on what you want to change:

| What you want to change | Where to patch |
| --- | --- |
| The task the caller receives | Patch the declared method. For `Task<int>`, a postfix takes `ref Task<int> __result`. It runs once when the call returns, even if the task is still pending. A prefix can skip the original and provide its own task. |
| An operation inside the method | Use an [Infix](patching-infix.md) with `OuterBody = InfixOuterBody.Auto`. A postfix on an operation returning `int` sees `int __result`, including after an await. |
| The implementation's IL | Use a transpiler. A runtime-async body returning `Task<int>` leaves an integer on the stack at `ret`. Nongeneric `Task` and `ValueTask` bodies leave the stack empty. |

The first row is the one that surprises people. A postfix on an async method does not wait for the task. It sees the task object at the moment the call returns.

The same is true for exceptions. A finalizer observes an exception that is thrown through the call. A fault or a cancellation that the returned task carries is something else. It reaches whoever awaits the task, not your finalizer. This includes a fault that the async body produces before it suspends for the first time. If your patch replaces the awaitable, Harmony passes your replacement through unchanged. And if your patch wraps a single-use `ValueTask`, your patch is responsible for consuming its source only once. The [CLR runtime async specification](https://github.com/dotnet/runtime/blob/v11.0.0/docs/design/specs/runtime-async.md) has the details.

A few more things are different for a runtime-async method:

- `MethodType.Async` targets a compiler-generated `MoveNext`. A runtime-async method has no such member and no state machine instance. If you write a manual transpiler that should work for both kinds, use `AccessTools.StateMachineMoveNext(method) ?? method` as the target. Match an operation that exists in that body. A mod that used to read a generated field needs a place where the corresponding value is available.
- The `__state` of a call belongs to the prefix, postfix and finalizer of that call. Infix patches in the body can share an outer local or a persistent slot. Harmony rejects a patch class that tries to share `__state` between an ordinary patch and an outer Infix injection.
- A managed pointer, a ref-like value or a pinned local cannot provide storage across a suspension.
- If you rebuild or remove a patch, this affects new calls. A call that is already suspended resumes in its own body.
- A patch that only changes the body keeps the runtime-async calling convention. If you add an ordinary patch, a runtime-async caller can allocate a task even when the body completes synchronously.

And some things are not supported. Harmony rejects

- a reverse patch of a runtime-async method
- a generic original, including a method on a constructed generic type
- the direct interception of the await intrinsics
- a runtime-async original that is owned by a custom body installer of a [host](hosting.md)

An older Harmony cannot rebuild the patch information of a runtime-async method, even after its last patch is removed.

Nothing of this changes the methods you know. Ordinary methods that return a task, classic async state machines and iterators keep their existing patch behavior.

## Generics

Generics can be difficult to patch. In general, expect generic methods and methods of generic classes to be shared between different types of `T` during runtime. This means that by patching one method, the method will be patched for all types of `T`. Depending on the type of generic and your .NET runtime, this can be worked around in a few ways:

*  If the generic includes a value type, such as `int`, in most (but not all) cases, the method will not be shared. Patching a method which uses a value type parameter will patch only that specific method. Conversely, patching a generic with an object type will _not_ patch the value type method, so both may have to be patched.
*  If the method is a non-generic non-static method of a generic class, you can check the generic type using `__instance` (such as `__instance.GetType().GenericTypeArguments`), and adjust your code's behavior depending on the type. If the instance can be of a subclass, go up through `BaseType` until you reach the generic class.
*  If the method is a generic method of a non-generic class, you may be able to examine the method's arguments, if any argument contains `T`. Also, generic type data will be lost (if `Method<T>` is patched using `Method<string>`, `Method<object>` will become `Method<string>`)
*  If the method is a static non-generic method of a generic class, generic type data will be lost (see above).

These limits come from the way Harmony normally patches, which is a detour. Things are different if your application runs on a [runtime host](hosting.md) that installs method bodies itself. The following rules only apply in that case. [Generics under a host](hosting-generics.md) has the details.

If the host has registered an installer and accepts the fully open generic definition, Harmony installs one body for the whole family of that definition. A patch on the definition then reaches every instantiation. A patch on a closed instantiation runs only for that instantiation. If the host declines the method, or has no installer, you get the detour behavior from above.

An instantiation that has a transpiler or an Infix patch gets its own closed helper body. The patches of the definition apply inside that helper too. So a transpiler on the definition must be able to handle closed IL, where types and operands are already substituted. The call into the helper adds one stack frame. Code that inspects the stack or depends on its caller can see that.

Harmony sorts the patches of the definition and of the instantiation together, by priority and by before/after, separately for each patch type. Their indices can interleave, so the patches of the definition do not always run first. If priority and index are equal, the patch of the definition runs first, unless a before/after rule says otherwise. Postfixes that return `void` still run before all pass-through postfixes. `__state` stays separate for each patch class and each original it was applied to.

For a generic patch method, apply its generic definition. Its generic parameters must come in the required order, first those of the declaring type and then those of the method, and its constraints must be compatible. Harmony rejects a generic patch method that you constructed yourself, for definitions and for instantiations that are installed through a family. If you need a fixed instantiation of your patch method, use a patch factory. An injection on the definition must be valid for every type that is permitted. Injections and pass-through results on an instantiation are checked against the closed types. See the [rules for generic patch methods](hosting-generics.md#generic-patch-methods).

Finally, three things fail. If an instantiation needs its own closed body, Harmony checks the signature of the original for function pointers. If it finds one, it rejects the patch before it installs anything. If reflection reports the type as `IntPtr`, as CoreCLR did before .NET 8, this check cannot detect the function pointer. Harmony also does not support a reverse patch whose stub is a generic method that the host owns. And a partially open original fails if a host with an installer accepts it.

## Changing the type returned by a constructor

It seems easy to make a constructor return a different type. Unfortunately, C# and IL do not work like that. A constructor does not choose the type of an object. It only initializes an object that already exists. In IL, creating an object looks like this:

```
newobj instance void Test::.ctor();
```

And the newobj IL code is described by Microsoft as
> The newobj instruction allocates a new instance of the class associated with ctor and initializes all the fields in the new instance to 0 (of the proper type) or null references as appropriate. It then calls the constructor ctor with the given arguments along with the newly created instance. After the constructor has been called, the now initialized object reference (type O) is pushed on the stack.

So when the constructor runs, the object is already there, and its type with it. You cannot change the type from within the constructor. What you can change is the place where the constructor is called. An [Infix](patching-infix.md#properties-fields-constructors-and-literals) on that construction can replace the new object. Its postfix takes the result with `ref`, for example `ref Test __result`, and assigns another object. The replacement must fit the type of the constructor, so it can be an instance of a subclass. If you need more than that, change the `newobj` instruction and the code around it with a transpiler.

## Static constructors

The static constructor of a class runs as soon as you touch or instantiate that class. Unfortunately, Harmony has to touch the class too. When it prepares the patch, that can trigger the static constructor before the patch happens.

As a result, a patch on a static constructor often comes too late, unless you plan to run it again, which often defeats the purpose. There is a side effect as well. Your patches to other methods in such a class run the static constructor at the wrong moment, and that can cause errors. In that case, you need to time your patching. Patch when it is ok to run the static constructor, or when it has already been triggered.

## Native (external) methods

A method that only has a native implementation, like a native Unity method, has no IL body for Harmony to copy. If Harmony cannot generate a call to the native implementation, a prefix or postfix alone cannot preserve it. You can use a transpiler to supply a complete new body.

![note] If your transpiler supplies a new body, calls to the patched method run that body. The patch itself gives you no way to call the native implementation.

There is a separate case for a module-level `DllImport` method. Harmony can create another import and generate instructions that call it. If the runtime supports the detour, a prefix or postfix can then run around that call.

## Function pointer signatures

Some methods have a function pointer type in their signature. In C#, that is written as `delegate*`. For Harmony's ordinary detours, support depends on the runtime:

- CoreCLR supports function pointer signatures.
- On .NET Framework, you cannot patch a method that takes a function pointer by reference. MonoMod refuses the detour with an `InvalidOperationException`.

![note] On Mono, do not patch a method with a function pointer signature. Mono's reflection cannot describe the type. It recurses while Harmony prepares the patch, and the process ends with a stack overflow.

If a host installs your method through a generic definition, see the [function pointer limit for generics](#generics).

## MarshalByRefObject

Methods on classes that derive from `MarshalByRefObject` are special. Whether you can patch them depends on the runtime, and it may fail. Verify the specific method on the runtime you want to support.

## Special classes

Related to that, some framework classes like [HttpRequest](https://docs.microsoft.com/en-us/dotnet/api/system.web.httprequest) show strange effects when you patch their methods. Sometimes a patch on one method only worked after another method of the same class got an identity patch first. An identity patch is a patch without any patch methods or transpilers. There is no general workaround. The results depend on the runtime, the architecture and the class.

## Methods with dead code

In some environments (like Mono), the runtime has strict rules about dead code in the methods it creates. This becomes a problem when you patch a method that always throws:

```csharp
public SomeType MyMethod()
{
    throw new NotImplementedException();
}
```

That method has no `RET` IL code in its body. Nothing can run after the original, and that decides what you can patch:

- A prefix alone works on every runtime.
- A postfix has no place to run. On Mono, adding it makes Harmony generate illegal IL, and patching fails with an `InvalidProgramException`. Other runtimes accept the patch, but the postfix never runs, because the original always throws.
- If one of the prefixes returns `bool`, the method gets a path that skips the original. Then a postfix is valid on Mono too, and it runs after a skip.

If you need more than that, write a `Transpiler` that turns the method into a correct version with a valid return.

## Patching too early: MissingMethodException in Unity

If you patch too early, for example in the entry point of an injected assembly, Unity can throw `MissingMethodException: Attempted to access a missing method`. This happens when the original method calls an external UnityEngine method, directly or indirectly.

In the following example code, patching either `SomeMethod()` or `SomeOtherMethod()` will cause the exception:

[!code-csharp[example](../examples/patching-edgecases.cs?name=early1)]

`UnityEngine.Object.DontDestroyOnLoad()` is an external UnityEngine method:

```csharp
[MethodImpl(MethodImplOptions.InternalCall)]
[GeneratedByOldBindingsGenerator]
public static extern void DontDestroyOnLoad(Object target);
```

To prevent this, wait until UnityEngine has finished its startup and has linked its external methods. One way is to patch after Unity has loaded the first scene, for example with the `SceneManager.sceneLoaded` event:

[!code-csharp[example](../examples/patching-edgecases.cs?name=early2)]

[note]: ../images/note.png
