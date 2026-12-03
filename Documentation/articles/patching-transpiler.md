# Rewrite instructions

<div id="transpiler"></div>

<div id="patching"></div>

A transpiler is different from the other patch types. A prefix or a postfix runs each time the original method is called. A transpiler does not. Harmony runs it while it builds the replacement method, and the transpiler changes the code of the original before that code is used. You can see it as an extra compiler stage. Except that at this point there is no C# anymore. What you change is IL code, the instructions that the compiler created from the C# source.

Use a transpiler in the advanced case where the other patch types cannot express your change and you want to modify the original in detail. It is commonly used to:

- insert a call to one of your own static methods at a specific place
- remove a part of the original
- change a value, a field or a method call that the original uses

In general, you want to change as little as possible. Other mods can add transpilers to the same method, and a game update can change the method. So do not depend on fixed positions or counts. Search for an instruction that is distinctive and work from there. That keeps your transpiler working next to others and in future versions.

[!include[Build and runtime phases](../includes/transpiler-phases.md)]

The basic API of a transpiler looks like this:

```csharp
static IEnumerable<CodeInstruction> Transpiler(<arguments>)
// or
[HarmonyTranspiler]
static IEnumerable<CodeInstruction> MyTranspiler(<arguments>)

// Arguments are identified by their type and can have any name:
IEnumerable<CodeInstruction> instructions // [REQUIRED]
ILGenerator generator // [OPTIONAL]
MethodBase original // [OPTIONAL]
```

A typical transpiler looks like this:

[!code-csharp[example](../examples/patching-transpiler.cs?name=typical)]

This transpiler looks at each instruction of the original. In front of the instruction that stores a value into `someField`, it adds a call to `MyExtraMethod`. IL instructions pass values to each other on a stack. The store takes the object and the new value from there. `MyExtraMethod` takes no arguments and returns nothing. So the call leaves the stack as it is, and the store still finds its values there. All other instructions pass through unchanged. If it never finds that instruction, it calls `ReportError`. That name stands for your own way to report the problem, for example a log entry or an exception. Without that check, you would not notice that your transpiler stopped working after a game update.

A transpiler runs while Harmony builds the method and not during a call. It is ordinary code, so it can read what exists at that moment, for example a setting of your mod. But the arguments and the local variables of a later call do not exist yet. What a transpiler can do is insert code that reads them later, when the method runs.

Harmony does not run your transpiler only once. Every time the patches of the method change, Harmony builds the replacement again. Then it runs all transpilers of that method again, one after the other. Each transpiler receives the output of the one before it.

## Basic Transpiler Tutorial

_Note: this tutorial uses a method from an older version of the game RimWorld. The techniques apply to any other game and to other .NET applications. The code and the paths of a current game version may differ._

Writing a transpiler is harder than writing a prefix or a postfix. With a prefix, you write a method. With a transpiler, you write rules that rewrite the code of someone else. For that you need a good understanding of C#, and you need to know IL and its stack well enough to keep the result valid.

In this tutorial, you first learn how to get to the IL code of an existing method and how to read the basics of it. After that, you write a transpiler that removes a section of that method. Chapter 6 lists references for the IL instructions. Take the time to read them. Without that knowledge, transpilers stay confusing.

**Tutorial**

RimWorld has a method called `Dialog_FormCaravan.CheckForErrors()`. It contains a few lines of code that refuse a caravan when it exceeds its mass capacity. The goal of this tutorial is to remove those lines.

**1) Choose a decompiler**

You need a .NET decompiler that can show a method as C# and as IL, such as [ILSpy](https://github.com/icsharpcode/ILSpy) or [dnSpyEx](https://github.com/dnSpyEx/dnSpy). The original version of this tutorial used [Zhentar's ILSpy build](https://github.com/Zhentar/ILSpy/releases).

**2) Decompile**

Start the decompiler and open the `Assembly-CSharp.dll` of the game. In the Windows installation that this example uses, it was located in
`C:\Program Files (x86)\Steam\steamapps\common\RimWorld\RimWorldWin_Data\Managed\Assembly-CSharp.dll`

**3) The original method**

Search for `CheckForErrors` and select the one from `RimWorld.Dialog_FormCaravan`. The decompiler shows you its C# source.

**4) Viewing IL Code**

So far, this is nothing new. Now switch the language of the decompiler from `C#` to `IL`. You should see something like this:

```
.method private hidebysig
	instance bool CheckForErrors (
		class [mscorlib]System.Collections.Generic.List`1<class Verse.Pawn> pawns
	) cil managed
{
	// Method begins at RVA 0xbb290
	// Code size 617 (0x269)
	.maxstack 64
	.locals init (
		[0] class Verse.Pawn,
		[1] int32,
		[2] int32,
		[3] int32,
		[4] int32,
		[5] class RimWorld.Dialog_FormCaravan/'<CheckForErrors>c__AnonStorey3F6',
		[6] class RimWorld.Dialog_FormCaravan/'<CheckForErrors>c__AnonStorey3F8'
	)

	IL_0000: newobj instance void RimWorld.Dialog_FormCaravan/'<CheckForErrors>c__AnonStorey3F6'::.ctor()
	IL_0005: stloc.s 5
	...
```

Switch between IL and C# a few times to get a feeling for how the two compare. Most of the time, the structure is similar. But sometimes the compiler moves things around. It can reverse the condition of an `if` statement, or place a block at the end of the method and jump to it. So the order of the source code is not always the order of the instructions.

**5) IL Code Basics**

This looks scary, but it is actually simple. Ignore the header at the beginning. Each row that starts with `IL_` is one instruction, and an instruction has one or two parts. The first part is the **opcode**, which is the operation. The optional second part is the **operand**, which is the value that the operation works with. An operand can be many things: a number, a type, a field, a method, a label and more.

The important thing to know is that IL works with a stack. Think of a deck of cards where you only deal with the top. You put a card on top, or you take one away from the top. Almost everything in IL happens this way, whether the code adds two numbers or calls a method. An instruction takes its inputs from the stack and puts its result back onto it.

You don't need to know all the opcodes yet. Just look at this section of the method. It contains the words `reform`, `MassUsage` and `Message`, and that is how you can find it:

```
IL_0078: ldarg.0
IL_0079: ldfld bool RimWorld.Dialog_FormCaravan::reform
IL_007e: brtrue IL_00ac
IL_0083: ldarg.0
IL_0084: call instance float32 RimWorld.Dialog_FormCaravan::get_MassUsage()
IL_0089: ldarg.0
IL_008a: call instance float32 RimWorld.Dialog_FormCaravan::get_MassCapacity()
IL_008f: ble.un IL_00ac
IL_0094: ldarg.0
IL_0095: call instance void RimWorld.Dialog_FormCaravan::FlashMass()
IL_009a: ldstr "TooBigCaravanMassUsage"
IL_009f: call string Verse.Translator::Translate(string)
IL_00a4: ldc.i4.2
IL_00a5: call void Verse.Messages::Message(string, valuetype Verse.MessageSound)
IL_00aa: ldc.i4.0
IL_00ab: ret
```

That corresponds to this C# code:

```csharp
if (!this.reform && this.MassUsage > this.MassCapacity)
{
	this.FlashMass();
	Messages.Message("TooBigCaravanMassUsage".Translate(), MessageSound.RejectInput);
	return false;
}
```

Let's analyze the condition step by step:

- `this.reform`: The code needs the field `reform` of `this`. So `ldarg.0` puts `this` onto the stack. Then `ldfld` takes that element from the stack again, reads the field `reform` from it and puts the value of the field onto the stack. Now the topmost element is the value of `reform`.

- The `!` in front of it: The compiler does not negate the value. Instead, it tests the value and jumps away if it is true. So `brtrue` jumps to the much later line **IL_00ac** and skips the block. It is easy to overlook that `brtrue` takes the value from the stack to test it. After this instruction, the stack is empty again.

- `this.MassUsage > this.MassCapacity`: This is the same drill again:
  - `this` onto the stack
  - `MassUsage` call consumes one element and leaves result on stack
  - `this` onto the stack again
  - `MassCapacity` call consumes one element and leaves result on stack

  Now there are two elements on the stack. The comparison `ble.un` consumes both of them. The compiler reversed the logic here too. It tests for "less than or equal" and jumps to the same line as before (**IL_00ac**) when the condition of the `if` does not hold.

That completes the `if` statement. The body of the block follows the same pattern. Instructions put values onto the stack, and calls and other operations consume them.

At this point, you probably have two questions. Where can you look up all the IL opcodes and how they work? And how exactly does IL call a method?

**6) IL Code reference**

Overview on Wikipedia:
[Common Intermediate Language](https://en.wikipedia.org/wiki/Common_Intermediate_Language) and [List of CIL instructions](https://en.wikipedia.org/wiki/List_of_CIL_instructions)

Microsoft's [OpCodes reference](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.emit.opcodes) describes each instruction and what it does with the stack. Harmony's `CodeInstruction` uses these opcodes.

For the full specification, see [ECMA-335: Common Language Infrastructure](https://ecma-international.org/publications-and-standards/standards/ecma-335/). Partition III describes the instructions.

**7) Method calling**

Start with the difference between static methods and instance methods. Since all you have is the stack and your opcodes, that difference is small. Remember extension methods, where you write `this` in front of the first parameter? That is a hint. An instance method has an invisible first argument that holds `this`.

So to call an instance method, you first put the object that you call the method on onto the stack. Then you put all the arguments of the method onto the stack. Then you call the method. A static method needs only its declared arguments.

Back to the beginning of the example:

```
IL_0078: ldarg.0
IL_0079: ldfld bool RimWorld.Dialog_FormCaravan::reform
IL_007e: brtrue IL_00ac
```

`ldarg.0` loads argument number 0 onto the stack. The example is an instance method, so argument 0 is `this`, an object of type `Dialog_FormCaravan`.

The same happens when the code reads `MassUsage`:

```
IL_0083: ldarg.0
IL_0084: call instance float32 RimWorld.Dialog_FormCaravan::get_MassUsage()
```

`MassUsage` is a property, and the accessors of a property are methods named `get_...` and `set_...`. This getter takes no extra arguments, but it still needs the object instance on the stack. It consumes the instance and puts its result onto the stack. Here the instance is `this`, but other instructions can provide the instance too. That allows chains of calls. A fake example:

```
ldsfld Foo SomeStaticClass::theFoo
ldfld Bar Foo::theBar
call instance void Bar::Cool()
```

which would be this line in C#:

```csharp
SomeStaticClass.theFoo.theBar.Cool()
```

`ldsfld` loads a static field, so it needs nothing from the stack. It puts `theFoo` onto the stack. `ldfld` takes that element and puts `theBar` there instead. The call then consumes `theBar` to call `Cool` on it, and it returns nothing. This leaves the stack in the same state as before.

That leads to **the single most important rule** of IL code: keep the stack balanced. Each instruction needs the right number of elements on the stack, and they must have the right types. Never leave an element behind that nobody consumes. Never consume an element that is not there. And when two branches meet at the same instruction, both must arrive with compatible stacks. If you break this rule, you produce invalid IL.

Now you can switch to Harmony. It looks complicated, but in essence it is simple data processing: instructions in, do something, instructions out. That is what Harmony calls a transpiler.

**8) Harmony Transpiler**

The patch class for the example starts like this:

```csharp
[HarmonyPatch(typeof(Dialog_FormCaravan))]
[HarmonyPatch("CheckForErrors")]
public static class Dialog_FormCaravan_CheckForErrors_Patch
{
	static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
	{
		// do something
	}
}
```

The method is called `Transpiler`, so Harmony knows that it is a transpiler. It must return `IEnumerable<CodeInstruction>`, and it must have an argument of type `IEnumerable<CodeInstruction>`. Optionally, you can inject the code generator with an `ILGenerator` argument and the original method with a `MethodBase` argument.

There are two ways to write the body. You can [use `yield`](https://www.kenneth-truyers.net/2016/05/12/yield-return-in-c/) and return the instructions one at a time, as the typical example above does. Or you can convert the instructions to a list, edit that list and return it at the end.

**9) The patch**

The change in this tutorial is rather simple. You remove the unwanted block, or you make the code jump over it. Have another look at the code. This time it has some extra rows before and after, and it only shows the instructions that change the execution flow:

```
IL_0077: ret

IL_0078: ...codes...
IL_007e: brtrue IL_00ac
IL_0083: ...codes...
IL_008f: ble.un IL_00ac
IL_0094: ...codes...
IL_00ab: ret

IL_00ac: ...codes...
```

`IL_0077` is the end of the code just above the `if` statement. The block itself jumps twice to `IL_00ac` and ends with the `ret` at `IL_00ab`.

It is tempting to use these numbers. Do not hard-code them. They are byte positions in the method, not instruction counts, and a game update can change them. Instead, look for a pattern that is likely to stay. This method has one. If you look only at the `ret` instructions, you see that they divide the method into sections. And the section you want to remove contains a distinctive string: `"TooBigCaravanMassUsage"`.

**10) Apply the edit**

The strategy: _Search for a `ret`. From there, search until the next `ret` and look for the string "TooBigCaravanMassUsage". If you find it, remove everything from right after the first `ret` up to and including the second `ret`_:

[!code-csharp[example](../examples/patching-transpiler.cs?name=caravan)]

Look at the end of the transpiler. It does not remove the first instruction of the range, because a jump in the method targets that instruction. Instead of repairing that jump, the code turns the instruction into a `nop`, which is an instruction that does nothing.

There it is. Apply this patch class with your Harmony instance, as shown in [Install and apply patches](basics.md#patching-using-annotations), and you have written your first transpiler. In the version of the game that this tutorial uses, a caravan that exceeds its mass capacity now gets no warning and is no longer refused for that reason. The other checks in `CheckForErrors` still apply.
