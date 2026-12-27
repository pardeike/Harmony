- In rc.12, recompiling a mod could silently change which `GetPropertyInfo` overload it called. Already compiled mods keep working. If you get CS0619 when you recompile, use `GetPropertyInfoFor(selector)` for a lambda with an instance parameter. To keep the call that worked before rc.12, use `GetPropertyInfo((LambdaExpression)selector)`.
- You can now write `[HarmonyInfix("Namespace.Type", "SomeMethod")]` when you cannot use `typeof`. Harmony looks up the full type name when it applies the patch. A single string still selects a string literal. If you pass an untyped `null` as the declaring type, the compiler now reports an ambiguous call (CS0121).

### Known issues

- In the Unity Editor, loading separate copies of the Fat DLL with `Assembly.Load(byte[])` can fail during initialization. The same test passed with Thin copies sharing MonoMod. See [#741](https://github.com/pardeike/Harmony/issues/741).
- On 32-bit Mono, patching a very short method can still crash the process. See [MonoMod #377](https://github.com/MonoMod/MonoMod/issues/377).
