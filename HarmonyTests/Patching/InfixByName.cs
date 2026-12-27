using HarmonyLib;
using NUnit.Framework;
using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace HarmonyLibTests.Patching
{
	[TestFixture, NonParallelizable]
	public class InfixByName : TestLogger
	{
		const string LibraryName = "HarmonyLibTests.Patching.InfixByName+Library";

		class Library
		{
			public int Field;
			public int this[int index] { get => Field; set => Field = value; }
			public Library(int value) => Field = value;
			[MethodImpl(MethodImplOptions.NoInlining)]
			public static int Read(int n) => n;
			public static int Read(ref int n) => n;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static int Outer(int value)
		{
			var local = value;
			return 100 * Library.Read(local) + 10 * Library.Read(local) + local;
		}

		[HarmonyPatch(typeof(InfixByName), nameof(Outer))]
		class ByName
		{
			[HarmonyInfix(LibraryName, "Read", typeof(int), Positions = new[] { 1 })]
			static void Prefix(ref int __0)
			{
				if (__0 == 3) __0 = 8;
			}
		}

		[Test]
		public void ChangesOnlyTheSelectedArgumentAndSurvivesRebuild()
		{
			var harmony = new Harmony("infix.byname");
			var outer = Method(nameof(Outer));
			try
			{
				var processor = harmony.CreateClassProcessor(typeof(ByName));
				processor.Patch();
				Assert.That(Outer(3), Is.EqualTo(833));
				Assert.That(Outer(4), Is.EqualTo(444));
				var selector = Harmony.GetPatchInfo(outer).InnerPrefixes.Single().innerMethod;
				Assert.AreEqual(typeof(Library).GetMethod("Read", [typeof(int)]), selector.Method);
				CollectionAssert.AreEqual(new[] { 1 }, selector.positions);
				harmony.CreateProcessor(outer).Patch();
				Assert.That(Outer(3), Is.EqualTo(833));
				processor.Unpatch();
				Assert.That(Outer(3), Is.EqualTo(333));
			}
			finally { harmony.UnpatchAll(harmony.Id); }
		}

		static MethodInfo Method(string name) => AccessTools.DeclaredMethod(typeof(InfixByName), name);

		static InnerTarget Resolve(string name)
		{
			var state = new PatchInfo();
			state.AddInnerPrefixes("infix.byname", new HarmonyMethod(Method(name)));
			return PatchInfoSerialization.Deserialize(state.Serialize()).innerprefixes.Single().Target;
		}

		[HarmonyInfix(LibraryName, "Read", new[] { typeof(int) }, new[] { ArgumentType.Ref })]
		static void ByRef() { }
		[HarmonyInfix(LibraryName, "Item", InnerTargetKind.Getter, typeof(int))]
		static void Getter() { }
		[HarmonyInfix(LibraryName, "Item", InnerTargetKind.Setter, typeof(int))]
		static void Setter() { }
		[HarmonyInfix(LibraryName, "Field", InnerTargetKind.FieldRead)]
		static void ReadField() { }
		[HarmonyInfix(LibraryName, "Field", InnerTargetKind.FieldWrite)]
		static void WriteField() { }
		[HarmonyInfix(LibraryName, InnerTargetKind.Constructor, typeof(int))]
		static void Construct() { }
		[HarmonyInfix("System.String", "ToUpperInvariant", OuterBody = InfixOuterBody.Auto, Positions = new[] { -1 })]
		static void Auto() { }

		[Test]
		public void UsesTheSameResolvedMembersAsTypeSelectors()
		{
			var type = typeof(Library);
			Assert.AreEqual(type.GetMethod("Read", [typeof(int).MakeByRefType()]), Resolve(nameof(ByRef)).Member);
			Assert.AreEqual(type.GetProperty("Item").GetGetMethod(), Resolve(nameof(Getter)).Member);
			Assert.AreEqual(type.GetProperty("Item").GetSetMethod(), Resolve(nameof(Setter)).Member);
			Assert.AreEqual(type.GetField("Field"), Resolve(nameof(ReadField)).Member);
			Assert.AreEqual(InnerTargetKind.FieldWrite, Resolve(nameof(WriteField)).Kind);
			Assert.AreEqual(type.GetConstructor([typeof(int)]), Resolve(nameof(Construct)).Member);
			Assert.AreEqual(typeof(string).GetMethod("ToUpperInvariant", Type.EmptyTypes), Resolve(nameof(Auto)).Member);
			CollectionAssert.AreEqual(new[] { -1 }, Resolve(nameof(Auto)).positions);
			Assert.AreEqual(InfixOuterBody.Auto, new HarmonyMethod(Method(nameof(Auto))).infixOuterBody);
		}

		[HarmonyInfix("Optional.Missing", "Read")]
		static void MissingType() { }
		[HarmonyInfix("Library", "Read")]
		static void ShortName() { }
		[HarmonyInfix(LibraryName, "Missing")]
		static void MissingMember() { }
		[HarmonyInfix(LibraryName, "Read")]
		static void Ambiguous() { }
		[HarmonyInfix((Type)null, "Read")]
		static void NullType() { }
		[HarmonyInfix("", "Read")]
		static void EmptyType() { }
		[HarmonyInfix((string)null, "Read")]
		static void NullTypeName() { }

		[Test]
		public void TypeAndStringArgumentsSelectTheirOwnOverloads()
		{
			static Type FirstParameter(string name) => CustomAttributeData.GetCustomAttributes(Method(name))
				.Single(a => a.Constructor.DeclaringType == typeof(HarmonyInfix)).Constructor.GetParameters()[0].ParameterType;
			foreach (var name in new[] { nameof(TypedCall), nameof(NullType) })
				Assert.AreEqual(typeof(Type), FirstParameter(name), name);
			foreach (var name in new[] { nameof(Ambiguous), nameof(ByRef), nameof(Getter), nameof(Construct), nameof(NullTypeName) })
				Assert.AreEqual(typeof(string), FirstParameter(name), name);
		}

		[HarmonyInfix(typeof(Library), "Read", typeof(int))]
		static void TypedCall() { }

		[Test]
		public void FailsExplicitlyWithoutFallingBackToAnOuterPatch()
		{
			var method = Method(nameof(MissingType));
			var raw = (HarmonyInfix)Attribute.GetCustomAttribute(method, typeof(HarmonyInfix));
			Assert.AreEqual((MethodType)int.MinValue, raw.info.methodType);
			var imported = new HarmonyMethod(method);
			Assert.IsNull(imported.methodType);
			Assert.Throws<ArgumentException>(() => new PatchInfo().AddPrefixes("wrong", imported));
			StringAssert.Contains("Optional.Missing", Assert.Throws<TypeLoadException>(() => Resolve(nameof(MissingType))).Message);
			Assert.Throws<TypeLoadException>(() => Resolve(nameof(ShortName)));
			Assert.Throws<MissingMethodException>(() => Resolve(nameof(MissingMember)));
			Assert.Throws<AmbiguousMatchException>(() => Resolve(nameof(Ambiguous)));
			StringAssert.Contains("declaring type", Assert.Throws<ArgumentException>(() => Resolve(nameof(NullType))).Message);
			Assert.Throws<ArgumentException>(() => Resolve(nameof(NullTypeName)));
			StringAssert.Contains("type name", Assert.Throws<ArgumentException>(() => Resolve(nameof(EmptyType))).Message);
		}

#if NET5_0_OR_GREATER
		[HarmonyInfix("InfixCollisions.Widget", "Call")]
		static void AmbiguousType() { }

		[Test]
		public void DuplicateFullNamesDoNotDependOnAssemblyLoadOrder()
		{
			for (var i = 0; i < 2; i++)
			{
				var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("InfixCollision" + i), AssemblyBuilderAccess.Run);
				assembly.DefineDynamicModule("Test").DefineType("InfixCollisions.Widget").CreateType();
			}
			Assert.Throws<AmbiguousMatchException>(() => Resolve(nameof(AmbiguousType)));
		}
#endif
	}
}
