---
uid: HarmonyLib
summary: *content
---

Harmony changes existing .NET methods at runtime. To start, create a [Harmony](xref:HarmonyLib.Harmony) instance with an id that is unique to your mod. Then apply your patches, either with annotations or with a [PatchProcessor](xref:HarmonyLib.PatchProcessor).

A prefix, a postfix or a finalizer applies to a whole method. With [HarmonyInfix](xref:HarmonyLib.HarmonyInfix), you apply the same patch types to one operation inside a method. [InnerMethod](xref:HarmonyLib.InnerMethod) and [InnerTarget](xref:HarmonyLib.InnerTarget) describe such an operation when you patch manually. A transpiler changes the IL instructions of a method directly. [CodeMatcher](xref:HarmonyLib.CodeMatcher) helps you to find and edit a sequence of instructions, and [InlineSignature](xref:HarmonyLib.InlineSignature) describes an indirect call.

The types below are the API reference. For working examples and explanations, start with [Choose a patch type](../articles/patching.md) or with the [Infix guide](../articles/patching-infix.md).
