#if NET10_0_OR_GREATER
using HarmonyLib;
using NUnit.Framework;
using System;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace HarmonyLibTests.Patching
{
	[TestFixture, NonParallelizable]
	public unsafe class FunctionPointerMembers : TestLogger
	{
		static int Increment(int value) => value + 1;
		static void AddTen(ref int __result) => __result += 10;
		static MethodInfo Target(string name) => AccessTools.DeclaredMethod(typeof(FunctionPointerMembers), name);

		static void Check(MethodInfo target, Func<int> call)
		{
			var harmony = new Harmony("test.function.pointer.members." + target.Name);
			Assert.That(call(), Is.EqualTo(4), "original");
			harmony.Patch(target, postfix: new HarmonyMethod(Target(nameof(AddTen))));
			int patched;
			try { patched = call(); }
			finally { harmony.Unpatch(target, HarmonyPatchType.All, harmony.Id); }
			Assert.That((patched, call()), Is.EqualTo((14, 4)), "(patched, unpatched)");
		}

		static int Pass(delegate*<int, int> callback, int value) => callback(value);
		static int Pass(delegate*<in int, int> callback, int value) => value;

		[MethodImpl(MethodImplOptions.NoInlining)]
		static int ReadOnly(delegate*<in int, int> callback) => Pass(callback, 4);

		[Test]
		public void Preserve_in_modifier_on_function_pointer_parameter()
			=> Check(Target(nameof(ReadOnly)), () => ReadOnly(null));

		static int Convert<T>(delegate*<T, int> callback, T value) => callback(value);

		[MethodImpl(MethodImplOptions.NoInlining)]
		static int GenericMethod(delegate*<int, int> callback) => Convert<int>(callback, 3);

		[Test]
		public void Preserve_generic_method_parameter()
			=> Check(Target(nameof(GenericMethod)), () => GenericMethod(&Increment));

		static class Generic<T>
		{
			internal static int Read(delegate*<T, int> callback, T value) => callback(value);
			internal static delegate*<T, int> Field;
			internal static delegate*<T, U> Get<U>(delegate*<T, U> callback) => callback;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static int GenericType(delegate*<int, int> callback) => Generic<int>.Read(callback, 3);

		[Test]
		public void Preserve_declaring_type_parameter_in_method()
			=> Check(Target(nameof(GenericType)), () => GenericType(&Increment));

		[MethodImpl(MethodImplOptions.NoInlining)]
		static int GenericField(delegate*<int, int> callback)
		{
			Generic<int>.Field = callback;
			return Generic<int>.Field(3);
		}

		[Test]
		public void Preserve_declaring_type_parameter_in_field()
			=> Check(Target(nameof(GenericField)), () => GenericField(&Increment));

		[MethodImpl(MethodImplOptions.NoInlining)]
		static int GenericReturn(delegate*<int, int> callback) => Generic<int>.Get<int>(callback)(3);

		[Test]
		public void Preserve_both_generic_owners_in_return_and_parameter()
			=> Check(Target(nameof(GenericReturn)), () => GenericReturn(&Increment));

		[MethodImpl(MethodImplOptions.NoInlining)]
		static int AssemblyCopy(delegate*<int, int> callback) => Convert<int>(callback, 3);

		[Test]
		public void Explicit_assembly_generation_keeps_the_function_pointer_signature()
		{
			Harmony.TryGetSwitch("DMDType", out var previous);
			Harmony.SetSwitch("DMDType", "cecil");
			try { Check(Target(nameof(AssemblyCopy)), () => AssemblyCopy(&Increment)); }
			finally { Harmony.SetSwitch("DMDType", previous); }
		}

		// After substituting int for T both overloads look identical. The caller selected the first one.
		[MethodImpl(MethodImplOptions.NoInlining)]
		static int Select<T>(delegate*<T, int> callback) => 4;
		[MethodImpl(MethodImplOptions.NoInlining)]
		static int Select<T>(delegate*<int, int> callback) => 99;
		[MethodImpl(MethodImplOptions.NoInlining)]
		static int Routing<T>(delegate*<T, int> callback) where T : unmanaged => Select<T>(callback);

		[Test]
		public void Keep_the_original_overload_after_patching_and_unpatching()
			=> Check(Target(nameof(Routing)).MakeGenericMethod(typeof(int)), () => Routing<int>(null));
	}
}
#endif
