using HarmonyLib;
using HarmonyTests.Tools.Assets;
using NUnit.Framework;
using NUnit.Framework.Internal;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using static HarmonyLib.Code;

namespace HarmonyLibTests.Tools
{
	[TestFixture, NonParallelizable]
	public class Test_CodeMatcher : TestLogger
	{
		static List<CodeInstruction> testInstructions;
		static int testInstructionsCount = 0;
		static MethodInfo mFoo = SymbolExtensions.GetMethodInfo(() => CodeMatcherClass.Foo());
		static MethodInfo mBar = SymbolExtensions.GetMethodInfo(() => CodeMatcherClass.Bar(""));
		static ConstructorInfo cObject = typeof(object).GetConstructor(Type.EmptyTypes);
		static ConstructorInfo cCodeMatcher = typeof(CodeMatcherClass).GetConstructor(Type.EmptyTypes);
		static FieldInfo fStatic = typeof(CodeMatcherClass).GetField(nameof(CodeMatcherClass.StaticField));
		static FieldInfo fOtherStatic = typeof(CodeMatcherClass).GetField(nameof(CodeMatcherClass.OtherStaticField));
		static FieldInfo fInstance = typeof(CodeMatcherClass).GetField(nameof(CodeMatcherClass.InstanceField));
		static PropertyInfo pStatic = typeof(CodeMatcherClass).GetProperty(nameof(CodeMatcherClass.StaticProperty));
		static PropertyInfo pInstance = typeof(CodeMatcherClass).GetProperty(nameof(CodeMatcherClass.InstanceProperty));

		static Test_CodeMatcher()
		{
			// make sure Debug and Release both return the same instructions
			var method = SymbolExtensions.GetMethodInfo(() => CodeMatcherClass.Method());
			testInstructions = [.. PatchProcessor
				.GetOriginalInstructions(method)
				.Where(instr => instr.opcode != OpCodes.Nop)];
			testInstructionsCount = testInstructions.Count;
			// 00: CALL		Foo()
			// 01: LDSTR	"A"
			// 02: CALL		Bar(String)
			// 03: LDSTR	"B"
			// 04: CALL		Bar(String)
			// 05: LDSTR	"C"
			// 06: CALL		Bar(String) -- bar-foo-1
			// 07: CALL		Foo()
			// 08: LDSTR	"D"
			// 09: CALL		Bar(String) -- bar-foo-2
			// 10: CALL		Foo()
			// 11: LDSTR	"E"
			// 12: CALL		Bar(String)
			// 13: LDSTR	"F"
			// 14: CALL		Bar(String)
			// 15: LDSTR	"G"
			// 16: CALL		Bar(String)
			// 17: LDSTR	"H"
			// 18: CALL		Bar(String) -- bar-foo-3
			// 19: CALL		Foo()
			// 20: RET
		}

		static List<CodeInstruction> Instructions => [.. testInstructions];

		static bool Matches(CodeInstruction instruction, CodeMatch match) => new CodeMatcher(new[] { instruction }).MatchStartForward(match).IsValid;

		[Test]
		public void Test_CodeMatch_Setup() => Assert.AreEqual(testInstructionsCount, 21);

		[Test]
		public void Test_CodeMatch()
		{
			var match = new CodeMatch(OpCodes.Call, mBar, "something");
			Assert.AreEqual(match.opcode, OpCodes.Call);
			Assert.AreEqual(match.opcodeSet, new HashSet<OpCode>() { OpCodes.Call });
			Assert.AreEqual(match.operand, mBar);
			Assert.AreEqual(match.operands, new[] { mBar });
			Assert.AreEqual(match.name, "something");
		}

		[Test]
		public void Test_CodeMatch_Calls_MethodInfo_Null_Preserves_Call_And_Callvirt_Matching()
		{
			var match = CodeMatch.Calls((MethodInfo)null);

			Assert.True(Matches(new CodeInstruction(OpCodes.Call, mFoo), match));
			Assert.True(Matches(new CodeInstruction(OpCodes.Callvirt, mFoo), match));
			Assert.True(Matches(new CodeInstruction(OpCodes.Call, cObject), match));
			Assert.False(Matches(new CodeInstruction(OpCodes.Newobj, cObject), match));
		}

		[Test]
		public void Test_CodeInstruction_Calls_MethodInfo_Null_Still_Throws()
		{
			_ = Assert.Throws<ArgumentNullException>(() => new CodeInstruction(OpCodes.Call, mFoo).Calls((MethodInfo)null));
		}

		[Test]
		public void Test_CodeMatch_Calls_ConstructorInfo()
		{
			var match = CodeMatch.Calls(cObject);

			Assert.True(Matches(new CodeInstruction(OpCodes.Newobj, cObject), match));
			Assert.True(Matches(new CodeInstruction(OpCodes.Call, cObject), match));
			Assert.False(Matches(new CodeInstruction(OpCodes.Callvirt, cObject), match));
			Assert.False(Matches(new CodeInstruction(OpCodes.Newobj, cCodeMatcher), match));
			Assert.False(Matches(new CodeInstruction(OpCodes.Call, mFoo), match));
			Assert.False(Matches(new CodeInstruction(OpCodes.Newobj), match));
		}

		[Test]
		public void Test_CodeMatch_Calls_ConstructorInfo_Null_Matches_Any_Constructor()
		{
			var match = CodeMatch.Calls((ConstructorInfo)null);

			Assert.True(Matches(new CodeInstruction(OpCodes.Newobj, cObject), match));
			Assert.True(Matches(new CodeInstruction(OpCodes.Call, cObject), match));
			Assert.True(Matches(new CodeInstruction(OpCodes.Newobj, cCodeMatcher), match));
			Assert.False(Matches(new CodeInstruction(OpCodes.Callvirt, cObject), match));
			Assert.False(Matches(new CodeInstruction(OpCodes.Call, mFoo), match));
			Assert.False(Matches(new CodeInstruction(OpCodes.Newobj, mFoo), match));
			Assert.False(Matches(new CodeInstruction(OpCodes.Newobj), match));
		}

		[Test]
		public void Test_SymbolExtensions_GetFieldInfo()
		{
			var instance = new CodeMatcherClass();
			Expression<Func<object>> boxedStaticField = () => CodeMatcherClass.StaticField;

			Assert.AreEqual(fStatic, SymbolExtensions.GetFieldInfo(() => CodeMatcherClass.StaticField));
			Assert.AreEqual(fInstance, SymbolExtensions.GetFieldInfo(() => default(CodeMatcherClass).InstanceField));
			Assert.AreEqual(fInstance, SymbolExtensions.GetFieldInfo(() => instance.InstanceField));
			Assert.AreEqual(fStatic, SymbolExtensions.GetFieldInfo(boxedStaticField));
		}

		[Test]
		public void Test_SymbolExtensions_GetFieldInfo_Invalid()
		{
			Expression<Action> methodCall = () => CodeMatcherClass.Foo();

			_ = Assert.Throws<ArgumentNullException>(() => SymbolExtensions.GetFieldInfo((LambdaExpression)null));
			_ = Assert.Throws<ArgumentException>(() => SymbolExtensions.GetFieldInfo(() => 123));
			_ = Assert.Throws<ArgumentException>(() => SymbolExtensions.GetFieldInfo(methodCall));
		}

		[Test]
		public void Test_CodeMatch_LoadsField_Expression()
		{
			var instance = new CodeMatcherClass();
			var staticMatch = CodeMatch.LoadsField(() => CodeMatcherClass.StaticField);
			var instanceMatch = CodeMatch.LoadsField(() => instance.InstanceField);
			var staticAddressMatch = CodeMatch.LoadsField(() => CodeMatcherClass.StaticField, byAddress: true);
			var instanceAddressMatch = CodeMatch.LoadsField(() => default(CodeMatcherClass).InstanceField, byAddress: true);

			Assert.True(Matches(new CodeInstruction(OpCodes.Ldsfld, fStatic), staticMatch));
			Assert.False(Matches(new CodeInstruction(OpCodes.Ldsflda, fStatic), staticMatch));
			Assert.False(Matches(new CodeInstruction(OpCodes.Ldsfld, fOtherStatic), staticMatch));
			Assert.False(Matches(new CodeInstruction(OpCodes.Stsfld, fStatic), staticMatch));

			Assert.True(Matches(new CodeInstruction(OpCodes.Ldfld, fInstance), instanceMatch));
			Assert.False(Matches(new CodeInstruction(OpCodes.Ldflda, fInstance), instanceMatch));
			Assert.False(Matches(new CodeInstruction(OpCodes.Ldsfld, fStatic), instanceMatch));

			Assert.True(Matches(new CodeInstruction(OpCodes.Ldsflda, fStatic), staticAddressMatch));
			Assert.False(Matches(new CodeInstruction(OpCodes.Ldsfld, fStatic), staticAddressMatch));
			Assert.True(Matches(new CodeInstruction(OpCodes.Ldflda, fInstance), instanceAddressMatch));
			Assert.False(Matches(new CodeInstruction(OpCodes.Ldfld, fInstance), instanceAddressMatch));
		}

		[Test]
		public void Test_CodeMatch_StoresField_Expression()
		{
			var instance = new CodeMatcherClass();
			var staticMatch = CodeMatch.StoresField(() => CodeMatcherClass.StaticField);
			var instanceMatch = CodeMatch.StoresField(() => instance.InstanceField);

			Assert.True(Matches(new CodeInstruction(OpCodes.Stsfld, fStatic), staticMatch));
			Assert.False(Matches(new CodeInstruction(OpCodes.Ldsfld, fStatic), staticMatch));
			Assert.False(Matches(new CodeInstruction(OpCodes.Stsfld, fOtherStatic), staticMatch));

			Assert.True(Matches(new CodeInstruction(OpCodes.Stfld, fInstance), instanceMatch));
			Assert.False(Matches(new CodeInstruction(OpCodes.Ldfld, fInstance), instanceMatch));
			Assert.False(Matches(new CodeInstruction(OpCodes.Stsfld, fStatic), instanceMatch));
		}

		[Test]
		public void Test_CodeMatch_FieldInfo_Null_Still_Binds_To_FieldInfo_Overloads()
		{
			_ = Assert.Throws<ArgumentNullException>(() => CodeMatch.LoadsField(null).Matches([], new CodeInstruction(OpCodes.Ldsfld, fStatic)));
			_ = Assert.Throws<ArgumentNullException>(() => CodeMatch.LoadsField(null, true).Matches([], new CodeInstruction(OpCodes.Ldsflda, fStatic)));
			_ = Assert.Throws<ArgumentNullException>(() => CodeMatch.StoresField(null).Matches([], new CodeInstruction(OpCodes.Stsfld, fStatic)));
		}

		[Test]
		public void Test_SymbolExtensions_GetPropertyInfo()
		{
			var instance = new CodeMatcherClass();
			Expression<Func<object>> boxedStaticProperty = () => CodeMatcherClass.StaticProperty;

			Assert.AreEqual(pStatic, SymbolExtensions.GetPropertyInfo(() => CodeMatcherClass.StaticProperty));
			Assert.AreEqual(pInstance, SymbolExtensions.GetPropertyInfo(() => default(CodeMatcherClass).InstanceProperty));
			Assert.AreEqual(pInstance, SymbolExtensions.GetPropertyInfo(() => instance.InstanceProperty));
			Assert.AreEqual(pStatic, SymbolExtensions.GetPropertyInfo(boxedStaticProperty));
		}

		[Test]
		public void GetPropertyInfo_Rc12BinaryStillWorksButRecompilationRequiresAnExplicitChoice()
		{
			var legacy = typeof(SymbolExtensions).GetMethods().Single(m => m.Name == nameof(SymbolExtensions.GetPropertyInfo) && m.GetGenericArguments().Length == 2);
			Expression<Func<Inventory, int>> selector = items => items[0];
			var expected = SymbolExtensions.GetPropertyInfo((LambdaExpression)selector);
			Assert.AreEqual(expected, SymbolExtensions.GetPropertyInfoFor(selector));
			Assert.AreEqual(expected, legacy.MakeGenericMethod(typeof(Inventory), typeof(int)).Invoke(null, [selector]));
			var obsolete = (ObsoleteAttribute)Attribute.GetCustomAttribute(legacy, typeof(ObsoleteAttribute));
			Assert.That(obsolete?.IsError, Is.True, "An unchanged rc.11 caller must not silently switch overloads");
		}

		[Test]
		public void Test_SymbolExtensions_GetPropertyInfo_Invalid()
		{
			Expression<Action> methodCall = () => CodeMatcherClass.Foo();
			var array = new[] { 1 };

			_ = Assert.Throws<ArgumentNullException>(() => SymbolExtensions.GetPropertyInfo((LambdaExpression)null));
			_ = Assert.Throws<ArgumentException>(() => SymbolExtensions.GetPropertyInfo(() => 123));
			_ = Assert.Throws<ArgumentException>(() => SymbolExtensions.GetPropertyInfo(methodCall));
			_ = Assert.Throws<ArgumentException>(() => SymbolExtensions.GetPropertyInfo(() => CodeMatcherClass.StaticField));
			_ = Assert.Throws<ArgumentException>(() => SymbolExtensions.GetPropertyInfo(() => array[0]));
		}

		class Shelf<T>
		{
			public Shelf(int size) => throw new InvalidOperationException();
			public T this[int index] { get => throw new InvalidOperationException(); private set => throw new InvalidOperationException(); }
			public T this[string name] => throw new InvalidOperationException();
			public T First => throw new InvalidOperationException();
			public T get_Fake(int index) => throw new InvalidOperationException();
		}

		class Inventory : Shelf<int>
		{
			public Inventory() : base(1) { }
		}

		static int GetSize() => throw new InvalidOperationException();

		[Test]
		public void Test_SymbolExtensions_Indexers()
		{
			var property = typeof(Shelf<int>).GetProperty("Item", [typeof(int)]);
			var getter = property.GetGetMethod();
			var setter = property.GetSetMethod(true);
			Inventory inventory = null;
			Assert.AreEqual(property, SymbolExtensions.GetPropertyInfoFor<Inventory, object>(i => i[GetSize()]));
			Assert.AreEqual(getter, SymbolExtensions.GetPropertyGetter(() => inventory[GetSize()]));
			Assert.AreEqual(setter, SymbolExtensions.GetPropertySetter<Inventory, int>(i => i[1]));
			Assert.AreEqual(typeof(Shelf<int>).GetProperty("First").GetGetMethod(), SymbolExtensions.GetPropertyGetter<Inventory, int>(i => i.First));
			Assert.True(Matches(new CodeInstruction(OpCodes.Callvirt, getter), CodeMatch.GetsProperty(() => inventory[1])));
			Assert.True(Matches(new CodeInstruction(OpCodes.Callvirt, setter), CodeMatch.SetsProperty(() => inventory[0])));
			_ = Assert.Throws<ArgumentException>(() => SymbolExtensions.GetPropertySetter(() => inventory["foo"]));
			_ = Assert.Throws<ArgumentException>(() => SymbolExtensions.GetPropertyInfo(() => inventory.get_Fake(0)));
			_ = Assert.Throws<ArgumentNullException>(() => SymbolExtensions.GetPropertyGetter((LambdaExpression)null));
#if !NET35
			var index = Expression.MakeIndex(Expression.Constant(null, typeof(Shelf<int>)), property, [Expression.Constant(0)]);
			Assert.AreEqual(property, SymbolExtensions.GetPropertyInfo(Expression.Lambda(index)));
#endif
		}

		[Test]
		public void Test_SymbolExtensions_Constructor()
		{
			var expected = typeof(Shelf<int>).GetConstructor([typeof(int)]);
			Assert.AreEqual(expected, SymbolExtensions.GetConstructorInfo<object>(() => new Shelf<int>(GetSize())));
			Assert.AreEqual(expected, SymbolExtensions.GetConstructorInfo<int, Shelf<int>>(size => new Shelf<int>(size)));
			Assert.True(Matches(new CodeInstruction(OpCodes.Newobj, expected), CodeMatch.Calls(SymbolExtensions.GetConstructorInfo(() => new Shelf<int>(2)))));
			_ = Assert.Throws<ArgumentNullException>(() => SymbolExtensions.GetConstructorInfo((LambdaExpression)null));
			_ = Assert.Throws<ArgumentException>(() => SymbolExtensions.GetConstructorInfo(() => new int()));
			_ = Assert.Throws<ArgumentException>(() => SymbolExtensions.GetConstructorInfo(() => new int[1]));
			_ = Assert.Throws<ArgumentException>(() => SymbolExtensions.GetConstructorInfo(() => new List<int> { 1 }));
			_ = Assert.Throws<ArgumentException>(() => SymbolExtensions.GetConstructorInfo(() => GetSize()));
		}

		[Test]
		public void Test_CodeMatch_GetsProperty()
		{
			var getStatic = pStatic.GetGetMethod();
			var getInstance = pInstance.GetGetMethod();
			foreach (var match in new[] { CodeMatch.GetsProperty(pStatic), CodeMatch.GetsProperty(() => CodeMatcherClass.StaticProperty) })
			{
				Assert.True(Matches(new CodeInstruction(OpCodes.Call, getStatic), match));
				Assert.False(Matches(new CodeInstruction(OpCodes.Call, pStatic.GetSetMethod()), match));
				Assert.False(Matches(new CodeInstruction(OpCodes.Call, getInstance), match));
				Assert.False(Matches(new CodeInstruction(OpCodes.Ldftn, getStatic), match));
			}

			var instanceMatch = CodeMatch.GetsProperty(() => default(CodeMatcherClass).InstanceProperty);
			Assert.True(Matches(new CodeInstruction(OpCodes.Callvirt, getInstance), instanceMatch));
			Assert.True(Matches(new CodeInstruction(OpCodes.Call, getInstance), instanceMatch));
		}

		[Test]
		public void Test_CodeMatch_SetsProperty()
		{
			var setStatic = pStatic.GetSetMethod();
			var setInstance = pInstance.GetSetMethod();
			foreach (var match in new[] { CodeMatch.SetsProperty(pStatic), CodeMatch.SetsProperty(() => CodeMatcherClass.StaticProperty) })
			{
				Assert.True(Matches(new CodeInstruction(OpCodes.Call, setStatic), match));
				Assert.False(Matches(new CodeInstruction(OpCodes.Call, pStatic.GetGetMethod()), match));
				Assert.False(Matches(new CodeInstruction(OpCodes.Call, setInstance), match));
			}

			var instanceMatch = CodeMatch.SetsProperty(() => default(CodeMatcherClass).InstanceProperty);
			Assert.True(Matches(new CodeInstruction(OpCodes.Callvirt, setInstance), instanceMatch));
		}

		[Test]
		public void Test_CodeMatch_Property_matchers_find_accessor_calls_in_compiled_code()
		{
			var method = SymbolExtensions.GetMethodInfo(() => default(CodeMatcherDerivedClass).UseProperties());
			var instructions = PatchProcessor.GetOriginalInstructions(method);
			bool Finds(CodeMatch match) => new CodeMatcher(instructions).MatchStartForward(match).IsValid;
			var derived = typeof(CodeMatcherDerivedClass);

			// An inherited property found through the derived type
			Assert.True(Finds(CodeMatch.GetsProperty(derived.Property(nameof(CodeMatcherClass.InstanceProperty)))));
			Assert.True(Finds(CodeMatch.SetsProperty(derived.GetProperty(nameof(CodeMatcherClass.InstanceProperty)))));
			Assert.True(Finds(CodeMatch.GetsProperty(() => default(CodeMatcherDerivedClass).InstanceProperty)));

			// C# calls an overridden property through its base declaration
			Assert.True(Finds(CodeMatch.GetsProperty(() => default(CodeMatcherDerivedClass).VirtualProperty)));
			Assert.True(Finds(CodeMatch.SetsProperty(typeof(CodeMatcherClass).Property(nameof(CodeMatcherClass.VirtualProperty)))));
			Assert.False(Finds(CodeMatch.GetsProperty(derived.Property(nameof(CodeMatcherClass.VirtualProperty)))));

			Assert.False(Finds(CodeMatch.GetsProperty(pStatic)));
		}

		[Test]
		public void Test_CodeMatch_Property_matchers_reject_missing_accessors()
		{
			_ = Assert.Throws<ArgumentNullException>(() => CodeMatch.GetsProperty(null));
			_ = Assert.Throws<ArgumentNullException>(() => CodeMatch.SetsProperty(null));
			_ = Assert.Throws<ArgumentException>(() => CodeMatch.SetsProperty(() => default(CodeMatcherClass).GetOnlyProperty));
			_ = Assert.Throws<ArgumentException>(() => CodeMatch.GetsProperty(typeof(CodeMatcherClass).Property(nameof(CodeMatcherClass.SetOnlyProperty))));
		}

		[Test]
		public void Test_Code_Without_Argument()
		{
			var match = Ldc_I4_0;
			Assert.AreEqual(match.opcode, OpCodes.Ldc_I4_0);
			Assert.AreEqual(match.opcodeSet, new HashSet<OpCode>() { OpCodes.Ldc_I4_0 });
			Assert.IsNull(match.operand);
			Assert.IsEmpty(match.operands);
		}

		[Test]
		public void Test_Code_With_Argument()
		{
			var code = Call[mBar];
			Assert.AreEqual(code.opcode, OpCodes.Call);
			Assert.AreEqual(code.opcodeSet, new HashSet<OpCode>() { OpCodes.Call });
			Assert.AreEqual(code.operand, mBar);
			Assert.AreEqual(code.operands, new[] { mBar });
		}

		[Test]
		public void Test_Advance_Start_End()
		{
			var matcher = new CodeMatcher(Instructions)
				.Start()
				.Do(m => Assert.AreEqual(0, m.Pos))
				.Advance(2)
				.Do(m => Assert.AreEqual(2, m.Pos))
				.End()
				.Do(m => Assert.AreEqual(20, m.Pos))
				.Advance(1);
			Assert.IsTrue(matcher.IsInvalid);
		}

		[Test]
		public void Test_MatchStartForward_Code()
		{
			var instructions = Instructions;
			_ = new CodeMatcher(instructions)
				.MatchStartForward(Call[mBar], Call[mFoo])
				.ThrowIfNotMatch("not found")
				.Do(m =>
				{
					Assert.True(instructions[m.Pos].Is(OpCodes.Call, mBar));
					Assert.AreEqual(6, m.Pos);
				});
		}

		[Test]
		public void Test_MatchEndForward_CodeMatch()
		{
			var instructions = Instructions;
			_ = new CodeMatcher(instructions)
				.MatchEndForward(Call[mBar], Call[mFoo])
				.ThrowIfNotMatch("not found")
				.Do(m =>
				{
					Assert.True(instructions[m.Pos].Is(OpCodes.Call, mFoo));
					Assert.AreEqual(7, m.Pos);
				});
		}

		[Test]
		public void Test_MatchStartForward_Repeat_Code()
		{
			var expectedPositions = new[] { 6, 9, 18 };
			var instructions = Instructions;
			var count = 0;
			var err = 0;
			_ = new CodeMatcher(instructions)
				.Start()
				.MatchStartForward(Call[mBar], Call[mFoo])
				.Repeat(
					m =>
					{
						Assert.AreEqual(expectedPositions[count++], m.Pos);
						Assert.True(instructions[m.Pos].Is(OpCodes.Call, mBar));
						_ = m.Advance(2);
					},
					_ => err++
				);
			Assert.AreEqual(3, count);
			Assert.AreEqual(0, err);
		}

		[Test]
		public void Test_MatchStartForward_Repeat_With_Prepare_Code()
		{
			var expectedPositions = new[] { 0, 6, 9, 18 };
			var instructions = Instructions;
			var count = 0;
			var err = 0;
			_ = new CodeMatcher(instructions)
				.Start()
				.PrepareMatchStartForward(Call[mBar], Call[mFoo])
				.Repeat(
					m =>
					{
						Assert.AreEqual(expectedPositions[count++], m.Pos);
						if (m.Pos > 0)
							Assert.True(instructions[m.Pos].Is(OpCodes.Call, mBar));
						_ = m.Advance(2);
					},
					_ => err++
				);
			Assert.AreEqual(4, count);
			Assert.AreEqual(0, err);
		}

		[Test]
		public void Test_SearchForward_And_Backward()
		{
			_ = new CodeMatcher(Instructions)
				.SearchForward(ci => ci.OperandIs("D"))
				.Do(m => Assert.AreEqual(8, m.Pos))
				.SearchBackwards(ci => ci.opcode == OpCodes.Ldstr)
				.Do(m => Assert.AreEqual(8, m.Pos))
				.SearchBackwards(ci => ci.OperandIs("C"))
				.Do(m => Assert.AreEqual(5, m.Pos));
		}

		[Test]
		public void Test_RemoveSearchForward()
		{
			_ = new CodeMatcher(Instructions)
				.SearchForward(ci => ci.OperandIs("D"))
				.RemoveSearchForward(ci => ci.OperandIs("F"))
				.Do(m =>
				{
					Assert.AreEqual(8, m.Pos);
					Assert.AreEqual(testInstructionsCount - 5, m.Length);
					Assert.AreEqual(m.Operand, "F");
				});
		}

		[Test]
		public void Test_RemoveSearchForward_NotFound()
		{
			_ = new CodeMatcher(Instructions)
				.Do(m => Assert.True(m.IsInvalid))
				.SearchForward(ci => ci.OperandIs("D"))
				.Do(m => Assert.True(m.IsValid))
				.RemoveSearchForward(ci => ci.OperandIs("X"))
				.Do(m => Assert.True(m.IsInvalid));
		}

		[Test]
		public void Test_RemoveSearchBackward()
		{
			_ = new CodeMatcher(Instructions)
				.SearchForward(ci => ci.OperandIs("F"))
				.RemoveSearchBackward(ci => ci.OperandIs("D"))
				.Do(m =>
				{
					Assert.AreEqual(8, m.Pos);
					Assert.AreEqual(testInstructionsCount - 5, m.Length);
					Assert.AreEqual(m.Operand, "D");
				});
		}

		[Test]
		public void Test_RemoveSearchBackward_NotFound()
		{
			_ = new CodeMatcher(Instructions)
				.Do(m => Assert.True(m.IsInvalid))
				.SearchForward(ci => ci.OperandIs("F"))
				.Do(m => Assert.True(m.IsValid))
				.RemoveSearchBackward(ci => ci.OperandIs("X"))
				.Do(m => Assert.True(m.IsInvalid));
		}

		[Test]
		public void Test_RemoveUntilForward()
		{
			_ = new CodeMatcher(Instructions)
				.Start()
				.RemoveUntilForward(Call[mBar], Call[mFoo])
				.Do(m =>
				{
					Assert.AreEqual(0, m.Pos);
					Assert.AreEqual(testInstructionsCount - 6, m.Length);
					Assert.AreEqual(m.Operand, mBar);
				});
		}

		[Test]
		public void Test_RemoveUntilForward_NotFound()
		{
			_ = new CodeMatcher(Instructions)
				.Do(m => Assert.True(m.IsInvalid))
				.SearchForward(ci => ci.OperandIs("F"))
				.Do(m => Assert.True(m.IsValid))
				.RemoveUntilForward(Ldstr["X"], Ldstr["Y"])
				.Do(m => Assert.True(m.IsInvalid));
		}

		[Test]
		public void Test_RemoveUntilBackward()
		{
			_ = new CodeMatcher(Instructions)
				.End()
				.RemoveUntilBackward(Call[mBar], Ldstr["H"])
				.Do(m =>
				{
					Assert.AreEqual(17, m.Pos);
					Assert.AreEqual(testInstructionsCount - 3, m.Length);
					Assert.AreEqual(m.Operand, "H");
				});
		}

		[Test]
		public void Test_RemoveUntilBackward_NotFound()
		{
			_ = new CodeMatcher(Instructions)
				.Do(m => Assert.True(m.IsInvalid))
				.SearchForward(ci => ci.OperandIs("F"))
				.Do(m => Assert.True(m.IsValid))
				.RemoveUntilBackward(Ldstr["X"], Ldstr["Y"])
				.Do(m => Assert.True(m.IsInvalid));
		}
	}
}
