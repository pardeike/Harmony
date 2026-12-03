# CodeInstruction

<div id="patching"></div>

The workhorse of a transpiler is the type [CodeInstruction](../api/HarmonyLib.CodeInstruction.yml). One `CodeInstruction` represents one IL instruction. It holds the opcode, the operand, the labels that point to the instruction and the exception boundaries that begin or end at it.

`CodeInstruction` is an abstraction around the .NET [Emit API](https://docs.microsoft.com/en-us/dotnet/api/system.reflection.emit). The idea is that several mods can change the same method and still coexist. That is why some things work differently than with plain Emit. For example, you cannot say "jump four instructions forward". Another transpiler could insert instructions in between, and then that number would be wrong. Instead, a jump uses a label.

Every transpiler receives an `IEnumerable<CodeInstruction>` and returns the changed sequence. In addition, you can inject an [ILGenerator](https://docs.microsoft.com/en-us/dotnet/api/system.reflection.emit.ilgenerator) into your transpiler. You use it to define labels and local variables.

Most arguments from [Emit()](https://docs.microsoft.com/en-us/dotnet/api/system.reflection.emit.ilgenerator.emit) are used in the same way:

- Emit takes an [OpCode](https://docs.microsoft.com/en-us/dotnet/api/system.reflection.emit.opcode) and so does CodeInstruction
- Operands are mostly the same:
  - `Type`
  - `FieldInfo`
  - `MethodInfo`
  - `ConstructorInfo`
  - `Int64`, `Int32`, `Int16`, `Single`, `Double`, `String`, or `Byte`

Some things are restricted:

- Operands of jumps cannot be numeric, use `Label` instead
- `SignatureHelper` support is experimental at best
- You should avoid using indices when referring to local variables

Do **not** call `ILGenerator.Emit()`. It does create IL code, but that part is Harmony's job. Harmony takes the instructions that your transpiler returns and emits them itself. Use the generator only to declare local variables and to define labels. You describe [exception boundaries](#trycatch-boundaries) on the instructions themselves.

In general, it is best to reuse existing operands for labels and local variables. Search for a distinctive instruction in the existing code and take its operand from there. That way, you refer to a label or a local variable without a hard-coded index, and your transpiler survives changes to the method.

## Local variables

The instructions that your transpiler receives contain the local variables of the original, and Harmony does not change these operands. So be prepared for two forms. An instruction can refer to a local variable with a number (like "the 2nd local variable") or with a `LocalBuilder` object. Handle both. If you need a new local variable, call [ILGenerator.DeclareLocal](https://docs.microsoft.com/en-us/dotnet/api/system.reflection.emit.ilgenerator.declarelocal). If you want to use an existing one, copy the operand of an instruction that uses it.

## Labels

A jump has a [Label](https://docs.microsoft.com/en-us/dotnet/api/system.reflection.emit.ilgenerator.definelabel) object as its operand. The instruction that the jump goes to holds the same label in its `labels` list. The label connects the two.

To add a jump, call `ILGenerator.DefineLabel()`. Add the new label to the `labels` of the destination instruction, and use it as the operand of your jump.

Every label that a jump uses must be on one of the instructions that you return. If it is not, patching throws an `InvalidProgramException` that names the transpilers. This happens, for example, when the game's IL changed and your transpiler never finds the instruction that should receive the label.

## Stack depth

Every path that reaches an instruction must arrive there with the same number of items on the evaluation stack. On .NET Core and .NET 5 or later, Harmony checks this when it writes the patched method. If the depths differ, or if an instruction takes more from the stack than the stack holds, patching throws an `InvalidProgramException`. The message names the instruction, the depths and the transpilers. A common cause is a jump after a `dup` that leaves the copy on the stack on one path only.

Some runtimes accept such IL. Mono accepts a depth difference at a `leave`, because `leave` empties the stack. If you want to leave the decision to the runtime, set `Harmony.ValidateStack = false` or the environment variable `HARMONY_VALIDATE_STACK=0`. When the environment variable is set, it overrides the property. Harmony then sizes the stack for the deepest path, and a runtime that rejects the IL throws its own `InvalidProgramException`.

## Try/catch boundaries

In IL, a `try` or a `catch` is not an instruction. It is a region of instructions. The `blocks` list of an instruction marks where such a region begins or ends, and that includes filters. Harmony creates the exception metadata from these markers. When you move or insert code, keep the boundaries in their order. Also keep the labels of a handler entry on the handler instruction.

## Convenience methods

To create, find and compare instructions, Harmony defines a number of [extension methods on CodeInstruction](../api/HarmonyLib.CodeInstructionExtensions.yml). An operand has the type `object`. These methods make it easier to compare it with a specific value and to find a specific instruction.

## Pitfalls

A common error is to remove an instruction that carries labels or exception boundaries. The jump that used the label then has no destination. The opposite error is to copy an instruction. The copy carries the same labels and boundaries, so they now exist twice. Both can produce invalid IL.

So keep an eye on the `labels` and `blocks` of the instructions you touch. A typical case is that you insert a new instruction in front of an existing one. Decide whether the jumps to that place should reach your new code or the old instruction, and move the labels accordingly. Treat exception boundaries separately. If you move one, you change which code is inside the protected region or the handler.

In general, it is useful to turn on the Harmony debug log (set `Harmony.DEBUG = true` or use `[HarmonyDebug]`). The log contains the generated instructions, labels and exception boundaries, so you can see what went wrong.

## Indirect calls

Most transpilers never meet a `calli` instruction. It calls a method through a function pointer, and its operand describes the signature of that call. For a `calli` that Harmony reads from a method body, the operand is an [InlineSignature](../api/HarmonyLib.InlineSignature.yml). Your transpiler can inspect its parameter types, return type, calling convention and instance flags.

If you calculate the depth of the evaluation stack, use its `PopCount` and `PushCount` properties:

```csharp
if (instruction.opcode == OpCodes.Calli && instruction.operand is InlineSignature signature)
{
    stackDepth -= signature.PopCount;
    stackDepth += signature.PushCount;
}
```

`PopCount` includes the function pointer, every listed parameter and an implicit instance when `HasThis` is true. When `ExplicitThis` is also true, the first listed parameter already represents that instance, so it is not counted twice. `PushCount` is zero for `void` and one for any returned value. Both count values on the evaluation stack, not bytes and not the registers of a native calling convention. See the [calli stack behavior](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.emit.opcodes.calli) and the [instance-signature flags](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.callingconventions).

Some details:

- A parameter or return entry is a `Type` object, a nested `InlineSignature` object for a function pointer, or an `InlineSignature.ModifierType` object for an optional or required type modifier.
- Modifiers do not change the stack count. A returned function pointer pushes one value, even if that function itself returns `void`.
- The signature is mutable, and the counts follow your changes.
- The calling convention uses `CallingConvention.Winapi` for the default managed convention. Its other named values stand for the corresponding unmanaged conventions. Stack counting does not depend on this encoding.
- The counts describe a valid signature. They do not tell you whether the runtime can emit a signature that your transpiler assembled.
- The public model does not extend what Harmony can read. The reader currently does not support generic type or method parameter entries, varargs sentinels, and pointer, by-reference or array wrappers around a nested function-pointer signature.
