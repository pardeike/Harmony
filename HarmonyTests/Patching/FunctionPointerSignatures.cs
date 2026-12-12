using HarmonyLib;
using NUnit.Framework;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace HarmonyLibTests.Patching
{
	[TestFixture, NonParallelizable]
	public unsafe class FunctionPointerSignatures : TestLogger
	{
		static int providerCalls;
		[SetUp]
		public void ResetCalls() => providerCalls = 0;

		static MethodInfo Method(string name) => AccessTools.DeclaredMethod(typeof(FunctionPointerSignatures), name);
		static int Identity(int value) => value;
		[MethodImpl(MethodImplOptions.NoInlining)] static int Parameter(delegate*<int, int> pointer, int value) => value + 1;
		[MethodImpl(MethodImplOptions.NoInlining)] static delegate*<int, int> Provider() => &Identity;
		[MethodImpl(MethodImplOptions.NoInlining)] static int Unmanaged(delegate* unmanaged[Cdecl]<int, int> pointer, int value) => value + 1;
		[MethodImpl(MethodImplOptions.NoInlining)] static int Reference(ref delegate*<int, int> pointer, int value) => value + 1;
		[MethodImpl(MethodImplOptions.NoInlining)] static int Array(delegate*<int, int>[] pointers, int value) => value + 1;
		static void Postfix(ref int __result) => __result += 100;
		static void Prefix() => providerCalls++;

#if NET10_0_OR_GREATER
		// Assemblies can expose the calling convention through modified types. DynamicMethod cannot.
		static void CheckConventions(MethodInfo original, MethodInfo replacement)
		{
			if (replacement is System.Reflection.Emit.DynamicMethod) return;
			static System.Type[] Conventions(ParameterInfo parameter) => parameter.GetModifiedParameterType().GetFunctionPointerCallingConventions();
			Assert.That(Conventions(replacement.GetParameters()[0]), Is.EqualTo(Conventions(original.GetParameters()[0])));
			if (original.ReturnType.IsFunctionPointer)
				Assert.That(Conventions(replacement.ReturnParameter), Is.EqualTo(Conventions(original.ReturnParameter)));
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static int WithModifiers(delegate* unmanaged[Cdecl, SuppressGCTransition]<int, int> pointer) => 7;

		[Test]
		public void Preserve_unmanaged_calling_convention_modifiers()
		{
			var harmony = new Harmony("test.function.pointer.modifiers");
			try
			{
				var original = Method(nameof(WithModifiers));
				var replacement = harmony.Patch(original, postfix: new HarmonyMethod(Method(nameof(Postfix))));
				Assert.AreEqual(107, WithModifiers(null));
				CheckConventions(original, replacement);
			}
			finally { harmony.UnpatchAll(harmony.Id); }
		}

		// Taking the address keeps a real function pointer local in optimized builds.
		static void Copy(delegate*<int, int> value, out delegate*<int, int> copy) => copy = value;
		static delegate* unmanaged[Cdecl]<int, int> Copy(delegate* unmanaged[Cdecl]<int, int> value, out delegate* unmanaged[Cdecl]<int, int> copy) => copy = value;

		[MethodImpl(MethodImplOptions.NoInlining)]
		static delegate*<int, int> ManagedCopy(delegate*<int, int> pointer)
		{
			Copy(pointer, out var copy);
			return copy;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static delegate* unmanaged[Cdecl]<int, int> UnmanagedCopy(delegate* unmanaged[Cdecl]<int, int> pointer)
		{
			_ = Copy(pointer, out var copy);
			return copy;
		}

		static readonly delegate* unmanaged[Cdecl]<int, int> increment = &Increment;
		[MethodImpl(MethodImplOptions.NoInlining)]
		static delegate* unmanaged[Cdecl]<int, int> ReadField() => increment;

		[MethodImpl(MethodImplOptions.NoInlining)]
		static delegate*<int, int> ManagedStub(delegate*<int, int> pointer) => throw new System.NotImplementedException();
		[MethodImpl(MethodImplOptions.NoInlining)]
		static delegate* unmanaged[Cdecl]<int, int> UnmanagedStub(delegate* unmanaged[Cdecl]<int, int> pointer) => throw new System.NotImplementedException();
		[System.Runtime.InteropServices.UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
		static int Increment(int value) => value + 1;

		[Test]
		public void Patch_and_reverse_patch_preserve_function_pointer_parameters_locals_and_returns()
		{
			if (AccessTools.IsMonoRuntime) Assert.Ignore("Mono cannot describe function pointer types through reflection.");
			var harmony = new Harmony("test.function.pointer.copy");
			try
			{
				var prefix = new HarmonyMethod(Method(nameof(Prefix)));
				harmony.Patch(Method(nameof(ManagedCopy)), prefix: prefix);
				var unmanaged = Method(nameof(UnmanagedCopy));
				CheckConventions(unmanaged, harmony.Patch(unmanaged, prefix: prefix));
				harmony.Patch(Method(nameof(ReadField)), prefix: prefix);
				Harmony.ReversePatch(Method(nameof(ManagedCopy)), new HarmonyMethod(Method(nameof(ManagedStub))));
				Harmony.ReversePatch(unmanaged, new HarmonyMethod(Method(nameof(UnmanagedStub))));
				Assert.AreEqual(7, ManagedCopy(&Identity)(7));
				Assert.AreEqual(8, UnmanagedCopy(&Increment)(7));
				Assert.AreEqual(7, ManagedStub(&Identity)(7));
				Assert.AreEqual(8, UnmanagedStub(&Increment)(7));
				Assert.AreEqual(8, ReadField()(7));
				Assert.AreEqual(3, providerCalls);
			}
			finally { harmony.UnpatchAll(harmony.Id); }
		}
#endif

		[Test]
		public void Test_Function_pointer_parameter_and_return_targets()
		{
			// Mono's reflection recurses without end in IsValueType for a function pointer type, which overflows the stack of the test host.
			if (AccessTools.IsMonoRuntime) Assert.Ignore("Mono cannot describe function pointer types through reflection.");
			var harmony = new Harmony("function-pointer-signatures");
			try
			{
				harmony.Patch(Method(nameof(Parameter)), postfix: new HarmonyMethod(Method(nameof(Postfix))));
				Assert.AreEqual(106, Parameter(&Identity, 5));
				harmony.Patch(Method(nameof(Provider)), prefix: new HarmonyMethod(Method(nameof(Prefix))));
				Assert.AreEqual(7, Provider()(7));
				Assert.AreEqual(1, providerCalls);
				harmony.Patch(Method(nameof(Unmanaged)), postfix: new HarmonyMethod(Method(nameof(Postfix))));
				Assert.AreEqual(106, Unmanaged(null, 5));
				if (AccessTools.IsNetFrameworkRuntime)
				{
					// MonoMod's generator types this parameter as a reference to a native int. MonoMod then refuses the detour.
					Assert.Throws<System.InvalidOperationException>(() => harmony.Patch(Method(nameof(Reference)), postfix: new HarmonyMethod(Method(nameof(Postfix)))));
					return;
				}
				harmony.Patch(Method(nameof(Reference)), postfix: new HarmonyMethod(Method(nameof(Postfix))));
				delegate*<int, int> pointer = &Identity;
				Assert.AreEqual(106, Reference(ref pointer, 5));
				harmony.Patch(Method(nameof(Array)), postfix: new HarmonyMethod(Method(nameof(Postfix))));
				Assert.AreEqual(106, Array(null, 5));
			}
			finally { harmony.UnpatchAll(harmony.Id); }
		}
	}
}
