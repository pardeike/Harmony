# Harmony API

This reference is generated from the source code of Harmony. Use the navigation to find a type. A type page with several members has a member index to jump within the class. The search covers the guides and this reference.

The reference tells you what exists. If you want to learn how a feature works, start with its guide:

| Task | API | Guide |
| --- | --- | --- |
| Apply or remove patches | [Harmony](xref:HarmonyLib.Harmony), [PatchProcessor](xref:HarmonyLib.PatchProcessor) | [Install and apply patches](../articles/basics.md) |
| Tell Harmony which method to patch | [HarmonyPatch](xref:HarmonyLib.HarmonyPatch), [HarmonyMethod](xref:HarmonyLib.HarmonyMethod) | [Annotations and targets](../articles/annotations.md) |
| Patch an operation inside a method | [HarmonyInfix](xref:HarmonyLib.HarmonyInfix), [InnerTarget](xref:HarmonyLib.InnerTarget) | [Patch an operation](../articles/patching-infix.md) |
| Find a member with reflection | [AccessTools](xref:HarmonyLib.AccessTools), [Traverse](xref:HarmonyLib.Traverse) | [Reflection and logging](../articles/utilities.md) |
| Find and change IL instructions | [CodeMatcher](xref:HarmonyLib.CodeMatcher), [CodeInstruction](xref:HarmonyLib.CodeInstruction) | [Rewrite instructions](../articles/patching-transpiler.md) |

## Browse by purpose

The following lists group the types that you need most often. Use the navigation to browse the whole reference.

### Basics

- [Harmony](xref:HarmonyLib.Harmony)
- [PatchClassProcessor](xref:HarmonyLib.PatchClassProcessor)
- [PatchProcessor](xref:HarmonyLib.PatchProcessor)
- [HarmonyPatch](xref:HarmonyLib.HarmonyPatch)
- [PatchInfo](xref:HarmonyLib.PatchInfo)
- [Patches](xref:HarmonyLib.Patches)
- [Patch](xref:HarmonyLib.Patch)

### Targeting

- [HarmonyMethod](xref:HarmonyLib.HarmonyMethod)
- [HarmonyMethodExtensions](xref:HarmonyLib.HarmonyMethodExtensions)
- [MethodType](xref:HarmonyLib.MethodType)

### Attributes

- [HarmonyAttribute](xref:HarmonyLib.HarmonyAttribute)
- [HarmonyPrefix](xref:HarmonyLib.HarmonyPrefix)
- [HarmonyPostfix](xref:HarmonyLib.HarmonyPostfix)
- [HarmonyTranspiler](xref:HarmonyLib.HarmonyTranspiler)
- [HarmonyFinalizer](xref:HarmonyLib.HarmonyFinalizer)
- [HarmonyDebug](xref:HarmonyLib.HarmonyDebug)

### Infix

- [HarmonyInfix](xref:HarmonyLib.HarmonyInfix)
- [HarmonyOuter](xref:HarmonyLib.HarmonyOuter)
- [InnerMethod](xref:HarmonyLib.InnerMethod)
- [InnerTarget](xref:HarmonyLib.InnerTarget)
- [InnerTargetKind](xref:HarmonyLib.InnerTargetKind)
- [InfixOuterBody](xref:HarmonyLib.InfixOuterBody)
- [HarmonyInline](xref:HarmonyLib.HarmonyInline)

### Additional patch class annotations

- [HarmonyTargetMethod](xref:HarmonyLib.HarmonyTargetMethod)
- [HarmonyTargetMethods](xref:HarmonyLib.HarmonyTargetMethods)
- [HarmonyPrepare](xref:HarmonyLib.HarmonyPrepare)
- [HarmonyCleanup](xref:HarmonyLib.HarmonyCleanup)
- [HarmonyArgument](xref:HarmonyLib.HarmonyArgument)
- [ArgumentMode](xref:HarmonyLib.ArgumentMode)

### Transpiling

- [Transpilers](xref:HarmonyLib.Transpilers)
- [CodeInstruction](xref:HarmonyLib.CodeInstruction)
- [CodeInstructionExtensions](xref:HarmonyLib.CodeInstructionExtensions)
- [CodeInstructionsExtensions](xref:HarmonyLib.CodeInstructionsExtensions)
- [CodeMatcher](xref:HarmonyLib.CodeMatcher)
- [CodeMatch](xref:HarmonyLib.CodeMatch)
- [Code](xref:HarmonyLib.Code)
- [InlineSignature](xref:HarmonyLib.InlineSignature)


### Helper classes

- [AccessTools](xref:HarmonyLib.AccessTools)
- [AccessToolsExtensions](xref:HarmonyLib.AccessToolsExtensions)
- [SymbolExtensions](xref:HarmonyLib.SymbolExtensions)
- [FastAccess](xref:HarmonyLib.FastAccess)
- [FileLog](xref:HarmonyLib.FileLog)
- [Traverse](xref:HarmonyLib.Traverse)
- [GeneralExtensions](xref:HarmonyLib.GeneralExtensions)
- [HarmonyDelegate](xref:HarmonyLib.HarmonyDelegate)
