- With `AccessTools.ConstructorDelegate`, you can create a delegate once and call it each time you need a new instance. Thanks to @JWJUN233233 for [#799](https://github.com/pardeike/Harmony/pull/799).
- `SymbolExtensions` lets you select constructors, properties, indexers and their accessors with lambda expressions. Harmony reads the expression without running your code.
- Use `FileLog.Subscribe` to send Harmony messages to your own logger. For patch errors, you also get the exception, the patch owner and the original method when available.
- If you enable nullable reference types, the compiler can now warn you about unchecked reflection lookups and patch results that can be null.
- `AccessTools.MethodDelegate` could mistake the return type of a delegate for an extra parameter. This broke some open delegates for struct methods. Harmony now reads the parameters from the delegate's `Invoke` method.

### Known issues

- In the Unity Editor, loading separate copies of the Fat DLL with `Assembly.Load(byte[])` can fail during initialization. The same test passed with Thin copies sharing MonoMod. See [#741](https://github.com/pardeike/Harmony/issues/741).
- On 32-bit Mono, patching a very short method can still crash the process. See [MonoMod #377](https://github.com/MonoMod/MonoMod/issues/377).
