# Install and apply patches

<div id="basics"></div>

To change the functionality of an application with Harmony, you need to

1. find a way to execute code inside the application or game (a loader or mod support)
2. have the 0Harmony.dll file on disk
3. reference 0Harmony.dll from your project so you can use the API
4. write patches in your code
5. create a Harmony instance early in your code
6. use it to apply the patches you wrote
7. compile your code and make sure Harmony is available at runtime

The rest of this page goes through these steps.

## Runtime dependency

Some games or loaders already supply Harmony. That looks convenient, but it has a consequence. Your code can only use the API that exists in the version they load, so compile against that version.

You might think that you can avoid this by shipping your own 0Harmony.dll. Harmony does support several versions of itself in one process. But you do not decide which dll your code gets. The assembly loading rules of the runtime decide that. So bundling a dll does not guarantee that the runtime loads it.

### Manual dll adding

To add Harmony manually to your Visual Studio project, find your project in the solution explorer. Right-click its `References` node and choose `Add Reference`. A newer project has a `Dependencies` node instead. There, choose `Add Project Reference`. In the Reference Manager, browse for 0Harmony.dll and add it.

### Adding using nuget

To add Harmony with nuget, right-click your project in the solution explorer and choose `Manage NuGet Packages`. Then search for `Lib.Harmony`. If your game or loader supplies Harmony, choose that version, or reference the dll that it ships as described above. Some loaders ship their own variant of Harmony. Then follow the instructions of the loader. If nobody supplies Harmony, choose a 3.x version, because these guides describe Harmony 3. If the list only shows 2.x versions, turn on the option that includes prerelease versions. Then install the version you chose.

### Harmony at runtime

Your mod needs 0Harmony.dll when it runs. If the game or its loader supplies Harmony, you are done. If not, ship the dll together with your mod.

After a build, look into your output folder. Often 0Harmony.dll is already there, next to your own dll. Here are two common reasons why it is missing:

- A project that targets .NET Standard 2.0 or 2.1 only gets a reference assembly from the package. You can compile against it, but it cannot run.
- A class library for .NET Core or for .NET 5 or later does not copy the dlls of its packages by default. To change that, add `<CopyLocalLockFileAssemblies>true</CopyLocalLockFileAssemblies>` to a `<PropertyGroup>` of your project file and build again.

You can always take the dll from the `Harmony-Fat` archive of your version on the [release page](https://github.com/pardeike/Harmony/releases). It has one folder for each framework, like `net48` or `net8.0`. Use the folder that fits the runtime of the game. For a game that runs on Mono, that is a .NET Framework folder that the game supports, such as `net472` or `net48`.

### Import

Once you reference Harmony correctly, you can import its namespace. That gives you code completion, which is a good way to discover the API:

[!code-csharp[example](../examples/basics.cs?name=import)]

## Creating a Harmony instance

Most patch operations need a Harmony instance. You create one like this:

[!code-csharp[example](../examples/basics.cs?name=create)]

The id must be unique and should be in reverse domain notation. Harmony attaches this id to all patches you apply. That way, everybody can find out who patched a method. It also lets other authors run their patches before or after yours by referring to your id.

### Debug log

If you want to know what Harmony does while it patches, or see the IL code it produces, you can turn on the debug log. Set Harmony's global `DEBUG` flag to true and Harmony logs many details that help you find mistakes in your patches:

[!code-csharp[example](../examples/basics.cs?name=debug)]

Harmony writes the log with a class called `FileLog`. By default, the log file is called "harmony.log.txt" and appears on your Desktop.

You can also use this logger in your own code:

[!code-csharp[example](../examples/basics.cs?name=log)]

If you cannot change the code to turn on logging, or you want the log somewhere else, see [Controlling FileLog with Environment Variables](#controlling-filelog-with-environment-variables).

### Patching using annotations

If you organize your patches with annotations, you tell Harmony to search for them with `PatchAll(assembly)`. The [Hello World example](intro.md#hello-world-example) shows such a patch class:

[!code-csharp[example](../examples/basics.cs?name=patch_annotation)]

Harmony searches the given assembly for all classes that have Harmony annotations and applies every patch it finds. You don't need to do anything else.

Which assembly do you pass? The one that contains your patch classes. `typeof(MyPatchClass).Assembly` selects it by naming one of your patch classes. `Assembly.GetExecutingAssembly()` also works, as long as the code that calls it lives in the same assembly as your patches.

Sometimes you want to apply some patches now and others later. Mark those patch classes with `[HarmonyPatchCategory]` and a category name, for example `[HarmonyPatchCategory("late")]`. Then you have three calls to choose from:

- `PatchCategory(assembly, category)` applies only the classes of that category, like `harmony.PatchCategory(assembly, "late")`
- `PatchAllUncategorized(assembly)` applies only the classes without a category
- `PatchAll(assembly)` ignores categories and applies everything

If you are updating code that calls these methods without an assembly, see [Deprecated assembly overloads](#deprecated-assembly-overloads).

### Manual patching

If you want more control, use `Patch()`. It takes the original method and any combination of prefix, postfix, transpiler and finalizer. Each of them is optional and comes wrapped in a `HarmonyMethod` object. In the example, `TheClass` and `TheMethod` stand for the game code, and the two patch classes with `SomeMethod` stand for your own prefix and postfix:

[!code-csharp[example](../examples/basics.cs?name=patch_manual)]

Why the extra `HarmonyMethod`? It holds your patch method together with settings such as its priority. Manual patching and annotations share this class, so both ways offer the same settings:

[!code-csharp[example](../examples/basics.cs?name=patch_method)]

A common mistake is a failed lookup. If reflection does not find the original or one of your patch methods, you get `null`. `Patch()` throws for an original that is `null`, and `new HarmonyMethod(patchMethod)` throws for a patch method that is `null`. So check what you get back. If you do not need one of the patch types, leave that argument out. The `GetMethod` calls in the example only find public methods. [AccessTools](utilities.md#accesstools) finds private ones too and makes these lookups easier.

### Checking for existing patches

You can look up the patches on original methods in the current AppDomain, including patches from other mods. Harmony installs reverse patches on stubs and leaves them out of these results.

To get all patched methods, call `GetAllPatchedMethods()`. A method stays in this list after you removed its last patch:

[!code-csharp[example](../examples/basics.cs?name=patch_getall)]

If you only care about the methods that have a patch with your Harmony id, use `GetPatchedMethods()`:

[!code-csharp[example](../examples/basics.cs?name=patch_get)]

If you want the details of all patches on one specific original, yours and others, call `GetPatchInfo()`:

[!code-csharp[example](../examples/basics.cs?name=patch_info)]

Sometimes you need to know if another mod is loaded. The best way is to look up one of its types by name. If you instead want to know whether a certain Harmony id has any patches applied right now, use `HasAnyPatches()`:

[!code-csharp[example](../examples/basics.cs?name=patch_has)]

Finally, you can get an overview of the Harmony versions in use. For each Harmony id that has active patches, `VersionInfo()` tells you which Harmony version the assembly of those patches references. If the patches of one id come from several assemblies, it looks at one of them only. An id is missing from the result if that assembly does not reference `0Harmony` directly. The referenced version can differ from the version that the runtime actually loaded. The `out` parameter gives you the version of the Harmony that answers your call:

[!code-csharp[example](../examples/basics.cs?name=version)]

### Unpatching

Once Harmony has patched a method, it rebuilds that method every time its patches change. It always starts from the original IL code and applies the patches that remain. In that sense, you cannot truly _unpatch_ a method. You can only patch it with fewer patches. Even if you remove every patch, the method stays a Harmony replacement. It just behaves like the original again.

You can remove all patches of one Harmony id, or the patches of everybody:

[!code-csharp[example](../examples/basics.cs?name=unpatch)]

![note] Be careful with `UnpatchAll()`. Without an id, it removes the patches of all mods, not only yours. A reverse patch stays in both cases, because it is not a patch on the original.

Besides that, you can remove specific patches too. The first call only removes your own prefixes. The calls in the comments select patches by patch method, by another Harmony id or by patch type for all ids, so use them with care:

[!code-csharp[example](../examples/basics.cs?name=unpatch_one)]

## Controlling FileLog with environment variables

Sometimes you cannot change the code to turn on logging, or you want the log somewhere else. For this, Harmony reads the following environment variables. Set them before you start the application:

| Variable | Effect |
| --- | --- |
| `HARMONY_DEBUG` | Set to `1` or `true` to enable `Harmony.DEBUG`, logging patching details and generated IL. Set to `false` to disable it. Harmony reads this whenever a Harmony instance is created. |
| `HARMONY_NO_LOG` | Any non-empty value disables the default file output, even when `HARMONY_DEBUG` is enabled. Unset it or leave it empty to allow file logging. |
| `HARMONY_LOG_FILE` | Sets the log file path. If unset or empty, the default is `harmony.log.txt` on your Desktop. This does not enable debug logging by itself. |

`FileLog` reads its settings only once, at the moment something first needs the log path. If you set your own `FileLog.LogWriter`, these file settings have no effect.

For example, to enable debug logging and choose a log file in Bash or Zsh, set the variables and then launch the application from the same shell:

```bash
export HARMONY_DEBUG=1
export HARMONY_LOG_FILE=/path/to/harmony.log.txt
```

Or enable debug logging when you launch a game from the Windows Command Prompt:

```cmd
cmd /C "set HARMONY_DEBUG=1 && game.exe"
```

To disable the default file output instead:

```bash
export HARMONY_NO_LOG=1
```

## Deprecated assembly overloads

Older code calls these methods without an assembly and lets Harmony find it. Those overloads are deprecated. They still work, but the compiler gives you a warning that names the replacement:

| Deprecated call | Explicit assembly |
| --- | --- |
| `harmony.PatchAll()` | `harmony.PatchAll(assembly)` |
| `harmony.PatchAllUncategorized()` | `harmony.PatchAllUncategorized(assembly)` |
| `harmony.PatchCategory(category)` | `harmony.PatchCategory(assembly, category)` |
| `harmony.UnpatchCategory(category)` | `harmony.UnpatchCategory(assembly, category)` |

To find your assembly, Harmony asks the runtime which method called it. The runtime can inline methods or use tail calls, both of which can remove the expected caller from the stack. Harmony keeps its own methods from being inlined, but it cannot keep your caller on the stack. If Harmony picks the wrong assembly, it can miss your patches. Pass the assembly yourself so Harmony knows where to look.

[note]: ../images/note.png
