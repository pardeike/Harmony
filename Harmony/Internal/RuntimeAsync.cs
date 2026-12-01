using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Core.Platforms;
using MonoMod.Utils;
using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using CecilCode = Mono.Cecil.Cil.Code;

namespace HarmonyLib
{
	internal static class RuntimeAsync
	{
		// .NET 11 introduced this bit. Older Harmony target frameworks can also run on .NET 11.
		const int asyncFlag = 0x2000;
		internal static bool IsNative(MethodBase method) => Environment.Version.Major >= 11 && method is not null
			&& ((int)method.GetMethodImplementationFlags() & asyncFlag) != 0;
		internal static bool IsNative(MethodDefinition method) => ((int)method.ImplAttributes & asyncFlag) != 0;

		internal static bool IsAwaitIntrinsic(MethodBase method) => method?.DeclaringType?.Assembly == typeof(object).Assembly
			&& method.DeclaringType.FullName == "System.Runtime.CompilerServices.AsyncHelpers"
			&& method.Name is "Await" or "AwaitAwaiter" or "UnsafeAwaitAwaiter";

		internal static bool IsTaskType(Type type) => type?.Assembly == typeof(object).Assembly && IsTaskName(type.Namespace, type.Name);

		static bool IsTaskName(string ns, string name) => ns == "System.Threading.Tasks" && name is "Task" or "Task`1" or "ValueTask" or "ValueTask`1";

		// The JIT accepts some wrong types at the same stack depth. Catch an awaitable flowing directly into a native ret.
		internal static void ValidateReturnValue(MethodDefinition body, Instruction instruction, Type result)
		{
			var op = instruction.OpCode.Code;
			var type = op switch
			{
				CecilCode.Call or CecilCode.Callvirt => ((MethodReference)instruction.Operand).ReturnType,
				CecilCode.Newobj => ((MethodReference)instruction.Operand).DeclaringType,
				CecilCode.Ldfld or CecilCode.Ldsfld => ((FieldReference)instruction.Operand).FieldType,
				CecilCode.Ldarg or CecilCode.Ldarg_S => ((ParameterDefinition)instruction.Operand).ParameterType,
				>= CecilCode.Ldarg_0 and <= CecilCode.Ldarg_3 => body.Parameters[op - CecilCode.Ldarg_0].ParameterType,
				CecilCode.Ldloc or CecilCode.Ldloc_S => ((VariableDefinition)instruction.Operand).VariableType,
				>= CecilCode.Ldloc_0 and <= CecilCode.Ldloc_3 => body.Body.Variables[op - CecilCode.Ldloc_0].VariableType,
				_ => null
			};
			if (type is null || !IsTaskName(type.Namespace, type.Name)) return;
			var next = instruction.Next;
			for (var remaining = body.Body.Instructions.Count; next is not null && remaining-- > 0;)
			{
				switch (next.OpCode.Code)
				{
					case CecilCode.Nop: next = next.Next; break;
					case CecilCode.Br or CecilCode.Br_S: next = (Instruction)next.Operand; break;
					case CecilCode.Ret:
						var actual = type.ContainsGenericParameter ? instruction.Operand switch
						{
							MethodReference call when call.ResolveReflection() is MethodInfo method => method.ReturnType,
							FieldReference field => field.ResolveReflection()?.FieldType,
							_ => null
						} : type.ResolveReflection();
						if (IsTaskType(actual) && actual != result && (actual.IsValueType || !result.IsAssignableFrom(actual)))
							throw MethodBodyGenerator.StackError($"Runtime-async ret in {body.FullName} expects {result}, but the body returns {actual}.");
						return;
					default: return;
				}
			}
		}

		internal static void Prepare(MethodInfo body)
		{
			// The reflected entry can be a thunk. Compile the actual async IL before replacing a live patch.
#if HARMONY_LOCAL_MONOMOD
			// The pinned source submodule predates MonoMod's async entry-point API.
			throw new NotSupportedException("Runtime-async patching requires the published MonoMod.Core dependency.");
#else
			var runtime = PlatformTriple.Current.Runtime;
			if ((runtime.Features & MonoMod.Core.Platforms.RuntimeFeature.HasRuntimeAsync) == 0
				|| !runtime.TryGetRuntimeAsyncInfo(body, out var info) || info.AsyncVariant.Value == IntPtr.Zero)
				throw new NotSupportedException($"Cannot prepare the async entry of {body.FullDescription()}");
			RuntimeHelpers.PrepareMethod(info.AsyncVariant);
			RuntimeHelpers.PrepareMethod(body.MethodHandle);
#endif
		}

		internal static void ValidateSlot(Type type, MethodCreatorConfig config, MethodInfo fix, string name, bool pinned = false)
		{
			if (IsNative(config.patch.Definition) && (pinned || !MethodCreatorTools.CanStoreInObjectArray(type)))
				throw new ArgumentException($"The {name} binding on {fix.FullDescription()} cannot retain {type} across runtime-async suspension in {config.original.FullDescription()}");
		}

		internal static MethodCreator CreatePatcher(MethodCreatorConfig config)
		{
			var hasCallbacks = config.Fixes.Any();
			var original = config.original;
			var body = new MethodCreator(hasCallbacks
				? new MethodCreatorConfig(original, null, [], [], config.transpilers, [], config.innerprefixes, config.innerpostfixes, config.innerfinalizers, config.debug)
				: config);
			body.config.patch.Definition.ImplAttributes |= (Mono.Cecil.MethodImplAttributes)asyncFlag;
			if (!hasCallbacks) return body;

			var wrapper = new MethodCreator(new MethodCreatorConfig(original, null, config.prefixes, config.postfixes, [], config.finalizers, [], [], [], config.debug));
			// Ordinary callbacks share __state only with callbacks in their own frame.
			var callState = wrapper.config.Fixes.Where(fix => wrapper.config.OuterInjectionsFor(fix, InjectionType.State).Any()).Select(fix => fix.DeclaringType);
			foreach (var fix in body.config.InnerFixes.Select(fix => fix.OuterMethod))
				if (body.config.OuterInjectionsFor(fix, InjectionType.State).Any() && callState.Contains(fix.DeclaringType))
					throw new ArgumentException($"Cannot share __state between the call and runtime-async body of {original.FullDescription()}: {fix.FullDescription()}");

			body.config.patch.Definition.Name += "_AsyncBody";
			(wrapper.calledBody, _) = body.CreateReplacement();
			// A caller can enter the new body as soon as the detour is installed. The mapping holds a weak key.
			HarmonySharedState.RegisterReplacement(original, wrapper.calledBody);
			return wrapper;
		}
	}
}
