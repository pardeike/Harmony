using MonoMod.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using static HarmonyLib.Code;

namespace HarmonyLib
{
	internal static class MethodCreatorTools
	{
		internal const string PARAM_INDEX_PREFIX = "__";
		const string INSTANCE_FIELD_PREFIX = "___";

		static readonly Dictionary<OpCode, OpCode> shortJumps = new()
		{
			{ OpCodes.Leave_S, OpCodes.Leave },
			{ OpCodes.Brfalse_S, OpCodes.Brfalse },
			{ OpCodes.Brtrue_S, OpCodes.Brtrue },
			{ OpCodes.Beq_S, OpCodes.Beq },
			{ OpCodes.Bge_S, OpCodes.Bge },
			{ OpCodes.Bgt_S, OpCodes.Bgt },
			{ OpCodes.Ble_S, OpCodes.Ble },
			{ OpCodes.Blt_S, OpCodes.Blt },
			{ OpCodes.Bne_Un_S, OpCodes.Bne_Un },
			{ OpCodes.Bge_Un_S, OpCodes.Bge_Un },
			{ OpCodes.Bgt_Un_S, OpCodes.Bgt_Un },
			{ OpCodes.Ble_Un_S, OpCodes.Ble_Un },
			{ OpCodes.Br_S, OpCodes.Br },
			{ OpCodes.Blt_Un_S, OpCodes.Blt_Un }
		};

		internal static List<CodeInstruction> GenerateVariableInit(this MethodCreator _, LocalBuilder variable, bool isReturnValue = false)
		{
			var codes = new List<CodeInstruction>();
			var type = variable.LocalType;
			if (type.IsByRef)
			{
				if (isReturnValue)
				{
					codes.Add(Ldc_I4_1);
					codes.Add(Newarr[type.GetElementType()]);
					codes.Add(Ldc_I4_0);
					codes.Add(Ldelema[type.GetElementType()]);
					codes.Add(Stloc[variable]);
					return codes;
				}
				else
					type = type.GetElementType();
			}
			if (type.IsEnum)
				type = Enum.GetUnderlyingType(type);
			if (IsNativePointer(type))
			{
				codes.AddRange([Ldc_I4_0, Conv_U, Stloc[variable]]);
				return codes;
			}
			if (type.IsGenericParameter)
			{
				codes.AddRange([Ldloca[variable], Initobj[type]]);
				return codes;
			}

			if (AccessTools.IsClass(type))
			{
				codes.Add(Ldnull);
				codes.Add(Stloc[variable]);
				return codes;
			}
			if (AccessTools.IsStruct(type))
			{
				codes.Add(Ldloca[variable]);
				codes.Add(Initobj[type]);
				return codes;
			}
			if (AccessTools.IsValue(type))
			{
				if (type == typeof(float))
					codes.Add(Ldc_R4[(float)0]);
				else if (type == typeof(double))
					codes.Add(Ldc_R8[(double)0]);
				else if (type == typeof(long) || type == typeof(ulong))
					codes.Add(Ldc_I8[(long)0]);
				else
					codes.Add(Ldc_I4[0]);
				codes.Add(Stloc[variable]);
				return codes;
			}
			return codes;
		}

		internal static List<CodeInstruction> InitializeOutArguments(this MethodCreator _, PatchBindingContext context)
		{
			var codes = new List<CodeInstruction>();
			for (var i = 0; i < context.parameters.Length; i++)
				if (context.parameters[i].IsOut || context.parameters[i].IsRetval)
					codes.AddRange(InitializeOutParameter(context.arguments[i], context.parameters[i].ParameterType));
			return codes;
		}

		internal static List<CodeInstruction> PrepareArgumentArray(this MethodCreator creator, PatchBindingContext context)
		{
			var codes = creator.InitializeOutArguments(context);
			codes.Add(Ldc_I4[context.parameters.Length]);
			codes.Add(Newarr[typeof(object)]);
			// Fill at the receiver, after any earlier argument writes.
			return codes;
		}

		// Leaves the array on the stack, allowing both a newly allocated array and a reused local.
		static List<CodeInstruction> FillArgumentArray(PatchBindingContext context)
		{
			var codes = new List<CodeInstruction>();
			for (var i = 0; i < context.parameters.Length; i++)
			{
				var argument = context.arguments[i];
				var pType = context.parameters[i].ParameterType;
				var paramByRef = argument.type.IsByRef;
				if (pType.IsByRef)
					pType = pType.GetElementType();
				codes.Add(Dup);
				codes.Add(Ldc_I4[i]);
				codes.Add(argument.Load());
				if (paramByRef)
				{
					if (AccessTools.IsStruct(pType) || pType.IsGenericParameter)
						codes.Add(Ldobj[pType]);
					else
						codes.Add(LoadIndOpCodeFor(pType));
				}
				if (pType.IsValueType || pType.IsGenericParameter)
					codes.Add(Box[pType]);
				codes.Add(Stelem_Ref);
			}
			return codes;
		}

		static List<CodeInstruction> RefreshArgumentArray(PatchBindingContext context)
		{
			var codes = new List<CodeInstruction> { Ldloc[context.variables[InjectionType.ArgsArray]] };
			codes.AddRange(FillArgumentArray(context));
			codes.Add(Pop);
			return codes;
		}

		internal static List<CodeInstruction> SetupInfixBindings(this MethodCreator creator, PatchBindingContext inner,
			PatchBindingContext outer, IList<MethodInfo> prefixes, IList<MethodInfo> postfixes, IList<MethodInfo> finalizers)
		{
			var scheduled = prefixes.Select(patch => (patch, passthrough: false))
				.Concat(new[] { (patch: (MethodInfo)null, passthrough: false) })
				.Concat(postfixes.Where(patch => patch.ReturnType == typeof(void)).Select(patch => (patch, passthrough: false)))
				.Concat(postfixes.Where(patch => patch.ReturnType != typeof(void)).Select(patch => (patch, passthrough: true)))
				.Concat(finalizers.Select(patch => (patch, passthrough: false))).ToList();
			var writes = new List<BindingWrite>[scheduled.Count];
			var innerReceivers = new List<int>();
			var outerReceivers = new List<int>();
			for (var i = 0; i < scheduled.Count; i++)
			{
				var (patch, passthrough) = scheduled[i];
				writes[i] = [];
				if (patch is null) continue;
				var injections = creator.config.InjectionsFor(patch).Skip(passthrough ? 1 : 0).ToList();
				var innerArray = injections.Any(injection => injection.injectionType == InjectionType.ArgsArray && !injection.outer);
				var outerArray = injections.Any(injection => injection.injectionType == InjectionType.ArgsArray && injection.outer);
				if (innerArray) innerReceivers.Add(i);
				if (outerArray) outerReceivers.Add(i);
				if (innerArray && outerArray && inner.parameters.Any(parameter => parameter.ParameterType.IsByRef) && outer.parameters.Length != 0)
					throw new ArgumentException($"Both argument arrays in {patch.FullDescription()} may write the same value because {inner.Description} takes arguments by reference. Use typed by-value observations or typed refs for one scope.");
				foreach (var injection in injections)
				{
					ValidateScope(patch, injection, true);
					var context = injection.outer ? outer : inner;
					if (injection.injectionType == InjectionType.Exception && (!finalizers.Contains(patch)
						|| i < scheduled.Count - finalizers.Count || injection.parameterInfo.ParameterType.IsByRef
						|| !injection.parameterInfo.ParameterType.IsAssignableFrom(typeof(Exception))))
						throw BindingError(patch, injection, context, "Inner __exception requires a compatible by-value finalizer parameter");
					if (IsLocalInjection(injection))
						_ = creator.InfixLocal(patch, injection, context);
					if (injection.injectionType == InjectionType.ArgsArray)
					{
						if (injection.parameterInfo.ParameterType != typeof(object[]))
							throw BindingError(patch, injection, context, "Infix argument arrays require object[], without ref");
						if (context.parameters.Any(parameter => !CanStoreInObjectArray(ElementType(parameter.ParameterType))))
							throw BindingError(patch, injection, context, "An argument cannot be represented in object[]; use typed parameters");
						continue;
					}
					if (injection.parameterInfo.ParameterType.IsByRef)
					{
						var write = creator.GetBindingWrite(patch, injection, context, context == inner);
						if (write != null) writes[i].Add(write);
					}
				}
				if (innerArray) writes[i].AddRange(ArrayWrites(inner, true));
				if (outerArray) writes[i].AddRange(ArrayWrites(outer, false));
				for (var a = 0; a < writes[i].Count; a++)
					for (var b = a + 1; b < writes[i].Count; b++)
					{
						var first = writes[i][a];
						var second = writes[i][b];
						if (first.array && second.array && first.context == second.context) continue;
						if ((first.delayed || second.delayed) && MayOverlap(first, second))
							throw new ArgumentException($"Writable parameters in {patch.FullDescription()} may address the same storage. An argument array or boxed copy-back can overwrite the other write; use typed refs or a by-value observation.");
					}
			}
			var codes = new List<CodeInstruction>();
			foreach (var context in new[] { inner, outer })
			{
				var receivers = context == inner ? innerReceivers : outerReceivers;
				if (receivers.Count == 0) continue;
				context.variables[InjectionType.ArgsArray] = creator.config.DeclareLocal(typeof(object[]));
				codes.Add(Ldnull);
				codes.Add(Stloc[context.variables[InjectionType.ArgsArray]]);
				// A finalizer may run again after a finalizer throws, including after an uncommitted array edit.
				context.refreshArgumentArray = context.parameters.Length != 0 && receivers.Any(receiver => receiver >= scheduled.Count - finalizers.Count);
				if (receivers.Count > 1)
				{
					context.refreshArgumentArray |= context.parameters.Any(parameter => parameter.ParameterType.IsByRef);
					var arrayWrites = ArrayWrites(context, context == inner).ToList();
					for (var i = receivers[0] + 1; i < receivers[receivers.Count - 1]; i++)
					{
						if (scheduled[i].patch is null)
						{
							if (context == outer && (inner.parameters.Any(parameter => parameter.ParameterType.IsByRef) || inner.receiver?.type.IsByRef == true))
								context.refreshArgumentArray = true;
						}
						else if (writes[i].Any(write => !(write.array && write.context == context) && arrayWrites.Any(array => MayOverlap(array, write))))
							context.refreshArgumentArray = true;
					}
				}
			}
			if (innerReceivers.Count != 0) codes.AddRange(creator.InitializeOutArguments(inner));
			return codes;
		}

		sealed class BindingWrite(PatchBindingContext context, object key, bool indirect, bool isolated, bool delayed, bool array = false)
		{
			internal readonly PatchBindingContext context = context;
			internal readonly object key = key;
			internal readonly bool indirect = indirect;
			internal readonly bool isolated = isolated;
			internal readonly bool delayed = delayed;
			internal readonly bool array = array;
		}

		static IEnumerable<BindingWrite> ArrayWrites(PatchBindingContext context, bool inner)
			=> context.parameters.Select((parameter, index) => new BindingWrite(context, index, parameter.ParameterType.IsByRef,
				inner && !parameter.ParameterType.IsByRef, true, true));

		static bool MayOverlap(BindingWrite first, BindingWrite second)
		{
			if (first.context == second.context && Equals(first.key, second.key)) return true;
			if (first.isolated || second.isolated) return false;
			if (first.context == second.context && (first.key is int || Equals(first.key, "receiver")) && (second.key is int || Equals(second.key, "receiver"))
				&& (!first.indirect || !second.indirect)) return false;
			if (first.context == second.context && (first.key is int && !first.indirect && second.key is FieldInfo
				|| second.key is int && !second.indirect && first.key is FieldInfo)) return false;
			return first.indirect || second.indirect;
		}

		static BindingWrite GetBindingWrite(this MethodCreator creator, MethodInfo patch, InjectedParameter injection, PatchBindingContext context, bool inner)
		{
			object key;
			Type sourceType;
			var isolated = false;
			if (injection.injectionType == InjectionType.Instance)
			{
				if (context.receiver is null) throw BindingError(patch, injection, context, "A static method has no receiver");
				key = "receiver";
				sourceType = context.receiverParameterType;
				isolated = inner && !sourceType.IsByRef;
			}
			else if (injection.injectionType is InjectionType.Result or InjectionType.ResultRef or InjectionType.State)
			{
				key = injection.injectionType == InjectionType.State ? (object)patch.DeclaringType ?? "null" : injection.injectionType;
				sourceType = injection.injectionType == InjectionType.Result ? context.returnType : injection.parameterInfo.ParameterType.GetElementType();
				isolated = injection.injectionType != InjectionType.Result || !sourceType.IsByRef;
			}
			else if (IsLocalInjection(injection))
			{
				var local = creator.InfixLocal(patch, injection, context);
				key = local;
				var localIndex = 0;
				isolated = injection.argumentMode == ArgumentMode.Persistent || !int.TryParse(injection.realName.Substring(6), out localIndex);
				sourceType = isolated ? ElementType(local.type) : creator.config.originalVariables[localIndex].LocalType;
			}
			else if (injection.argumentMode == ArgumentMode.Captured)
			{
				var capture = CapturedVariableResolver.Resolve(context, injection.realName);
				return new BindingWrite(context, capture.fields[capture.fields.Length - 1], true, false, false);
			}
			else if (IsFieldInjection(injection))
			{
				var field = ResolveField(injection, context);
				return new BindingWrite(context, field, true, false, false);
			}
			else if (injection.injectionType == InjectionType.Unknown)
			{
				var index = ResolveArgumentIndex(patch, injection, context);
				if (index < 0) return null;
				key = index;
				sourceType = context.parameters[index].ParameterType;
				isolated = inner && !sourceType.IsByRef;
			}
			else return null;
			var delayed = ElementType(sourceType).IsValueType && !ElementType(injection.parameterInfo.ParameterType).IsValueType;
			return new BindingWrite(context, key, sourceType.IsByRef, isolated, delayed);
		}

		static List<CodeInstruction> LoadInfixArgumentArray(this MethodCreator creator, PatchBindingContext context)
		{
			var array = context.variables[InjectionType.ArgsArray];
			var ready = creator.config.DefineLabel();
			var codes = new List<CodeInstruction> { Ldloc[array], Brtrue[ready], Ldc_I4[context.arguments.Length], Newarr[typeof(object)], Stloc[array] };
			if (context.refreshArgumentArray) codes.Add(Nop.WithLabels(ready));
			codes.AddRange(RefreshArgumentArray(context));
			if (!context.refreshArgumentArray) codes.Add(Nop.WithLabels(ready));
			return codes;
		}

		static void ValidateScope(MethodInfo patch, InjectedParameter injection, bool infix)
		{
			if (injection.outer && !infix)
				throw new ArgumentException($"[HarmonyOuter] on {patch.FullDescription()} parameter {injection.parameterInfo.Name} requires an Infix patch");
			if (injection.argumentMode is ArgumentMode.Captured or ArgumentMode.Persistent && !infix)
				throw new ArgumentException($"{injection.argumentMode} argument binding requires an Infix patch: {patch.FullDescription()}");
			if (!infix) return;
			if (injection.outer && injection.injectionType is InjectionType.Exception or InjectionType.Result or InjectionType.ResultRef or InjectionType.RunOriginal)
				throw new ArgumentException($"{injection.realName} is not available in the requested Infix scope for {patch.FullDescription()}");
			if (injection.injectionType == InjectionType.RunOriginal && injection.parameterInfo.ParameterType != typeof(bool))
				throw new ArgumentException($"Infix __runOriginal must be a by-value bool in {patch.FullDescription()}");
			if (!injection.outer && IsLocalInjection(injection))
				throw new ArgumentException($"{injection.realName} requires [HarmonyOuter] in {patch.FullDescription()}");
		}

		static Type ElementType(Type type) => type.IsByRef ? type.GetElementType() : type;
		// Under a family build, a callback registered on an instantiation sees the definition's open types in their closed forms.
		static Type Closed(this MethodCreator creator, Type type)
			=> creator.config.instantiation is null || type is null ? type : GenericFamily.Close(type, creator.config.original, creator.config.instantiation);
		// A by-value binding from an open type to a closed, non-object type converts through the instantiation instead of boxing.
		static bool Bridges(this MethodCreator creator, Type open, Type requested)
			=> creator.config.instantiation is not null && open is not null && !requested.IsByRef && requested != typeof(object)
				&& !requested.IsGenericParameter && ElementType(open).ContainsGenericParameters;
		static readonly PropertyInfo isFunctionPointer = typeof(Type).GetProperty("IsFunctionPointer");
		static bool IsNativePointer(Type type) => type.IsPointer || isFunctionPointer?.GetValue(type, null) is true;
		// Mono exposes a synthetic corelib type and cannot resolve method-definition signature tokens.
		internal static bool ContainsFunctionPointer(Type type) => isFunctionPointer?.GetValue(type, null) is true
			|| AccessTools.IsMonoRuntime && type.Assembly == typeof(object).Assembly && type.FullName == "System.MonoFNPtrFakeClass"
			|| type.HasElementType && ContainsFunctionPointer(type.GetElementType())
			|| type.IsGenericType && type.GetGenericArguments().Any(ContainsFunctionPointer);

		internal static void ValidateInfixSignature(MethodBase method, string role)
		{
			if (method is MethodInfo info && ContainsFunctionPointer(info.ReturnType) || method.GetParameters().Any(parameter => ContainsFunctionPointer(parameter.ParameterType))
				|| isFunctionPointer is null && !AccessTools.IsMonoRuntime && method is not DynamicMethod
					&& InlineSignatureParser.ContainsFunctionPointer(method.Module.ResolveSignature(method.MetadataToken)))
				throw new ArgumentException($"Infix cannot emit function-pointer signatures with the current runtime importer: {role} {InfixMethodIdentity(method)}.");
		}

		internal static void ValidateInfixField(FieldInfo field)
		{
			if (ContainsFunctionPointer(field.FieldType)
				|| isFunctionPointer is null && !AccessTools.IsMonoRuntime && InlineSignatureParser.ContainsFunctionPointer(field.Module.ResolveSignature(field.MetadataToken)))
				throw new ArgumentException($"Infix cannot emit a function-pointer field with the current runtime importer: {field}.");
		}

		// Reading signature type names can itself fail for by-ref function pointers on CoreCLR.
		internal static string InfixMethodIdentity(MethodBase method)
		{
			var identity = $"{method.DeclaringType?.FullName ?? "<global>"}::{method.Name}";
			try { return $"{identity}({method.GetParameters().Join(parameter => parameter.ParameterType.FullDescription())})"; }
			catch (Exception error) when (error is not OutOfMemoryException and not System.Threading.ThreadAbortException)
			{
				return identity;
			}
		}

		internal static bool CanStoreInObjectArray(Type type)
		{
			if (IsNativePointer(type) || type.IsByRef || type.IsGenericParameter && ((int)type.GenericParameterAttributes & 0x20) != 0
				|| type == typeof(TypedReference) || type == typeof(ArgIterator) || type == typeof(RuntimeArgumentHandle)) return false;
#if NETCOREAPP3_0_OR_GREATER
			return !type.IsByRefLike;
#else
			return !CustomAttributeData.GetCustomAttributes(type)
				.Any(attribute => attribute.Constructor.DeclaringType.FullName == "System.Runtime.CompilerServices.IsByRefLikeAttribute");
#endif
		}

		static ArgumentException BindingError(MethodInfo patch, InjectedParameter injection, PatchBindingContext context, string reason)
			=> new($"{reason}: {patch.FullDescription()} parameter {injection.parameterInfo.Name}, {(injection.outer ? "outer" : "inner")} operation {context.Description}, requested {injection.parameterInfo.ParameterType.FullDescription()}");

		// A missing conversion is definite; a missing one-way assignment usually is not.
		// This deliberately leaves numeric/layout conversions and unusual runtime types alone.
		internal static string BindingIncompatibility(Type source, Type destination, bool boxes = false, bool uncheckedReferenceBinding = false, bool definitionWide = false)
		{
			source = ElementType(source);
			destination = ElementType(destination);
			if (source == destination) return null;
			if (source.ContainsGenericParameters || destination.ContainsGenericParameters)
			{
				if (!definitionWide) return null;
				if (source.ContainsGenericParameters)
					return destination.IsAssignableFrom(source) && (destination != typeof(object) || CanStoreInObjectArray(source))
						? null : "The open source type does not guarantee the requested type";
				return "The supplied type cannot be assigned to every instantiation of the open destination";
			}
			if (IsNativePointer(source) || IsNativePointer(destination)) return null;
			if (source.IsValueType != destination.IsValueType)
			{
				// Boxing Nullable<T> yields a boxed T or null; a reference has no unboxing conversion to any value type.
				if (source.IsValueType && boxes)
					return uncheckedReferenceBinding || destination.IsAssignableFrom(Nullable.GetUnderlyingType(source) ?? source) ? null : "The boxed value cannot have the requested type";
				return "The emitted binding has no boxing or unboxing conversion between a value and a reference";
			}
			if (source.IsValueType || uncheckedReferenceBinding) return null;
			if (source.IsAssignableFrom(destination) || destination.IsAssignableFrom(source)) return null;
			if (source.IsCOMObject || destination.IsCOMObject || source.IsImport || destination.IsImport
				|| typeof(MarshalByRefObject).IsAssignableFrom(source) || typeof(MarshalByRefObject).IsAssignableFrom(destination)) return null;
			if (source.IsArray && (destination.IsArray || destination.IsInterface)
				|| destination.IsArray && source.IsInterface) return null;
			if (source.IsGenericType && destination.IsGenericType
				&& typeof(Delegate).IsAssignableFrom(source) && typeof(Delegate).IsAssignableFrom(destination)) return null;
			if (source.IsInterface && destination.IsInterface) return null;
			if (source.IsInterface || destination.IsInterface)
				return (source.IsInterface ? destination : source).IsSealed ? "The sealed class cannot implement the requested interface" : null;
			return "Unrelated classes cannot describe the same non-null object";
		}

		internal static ArgumentException InvalidBinding(this MethodCreator creator, MethodInfo patch, PatchBindingContext context,
			string binding, Type source, Type requested, string reason)
			=> new($"{reason}: original {creator.config.original.FullDescription()}, patch {patch.FullDescription()}, {binding}, "
				+ $"operation {context.Description}, supplied {source?.FullDescription() ?? "null (no storage)"}, requested {requested.FullDescription()}");

		static void ValidateBinding(this MethodCreator creator, MethodInfo patch, InjectedParameter injection, PatchBindingContext context,
			Type source, bool boxes = false, bool valueOnly = false, string sourceName = null, bool uncheckedReferenceBinding = false)
		{
			var requested = injection.parameterInfo.ParameterType;
			var reason = valueOnly && requested.IsByRef ? "This binding supplies a value, not an address"
				: source is null ? requested.IsByRef || requested.IsValueType || IsNativePointer(requested)
					? "No value or address exists for this parameter" : null
				: BindingIncompatibility(creator.Closed(source), requested, boxes, uncheckedReferenceBinding, MethodBodyPatching.IsDefinitionWide(creator.config.original));
			if (reason != null)
				throw creator.InvalidBinding(patch, context,
					$"parameter {injection.parameterInfo.Name} bound to {(injection.outer ? "outer " : context != creator.config.bindingContext ? "inner " : "")}{sourceName ?? injection.realName}", source, requested, reason);
		}

		internal static void ValidateReturnBinding(this MethodCreator creator, MethodInfo patch, PatchBindingContext context,
			Type source, Type destination, string binding = "return value", bool uncheckedReferenceBinding = false)
		{
			var reason = source == typeof(void) || destination == typeof(void) ? "A void operation has no passthrough result"
				: source.IsByRef != destination.IsByRef ? "The return value and destination require different value/address shapes"
				: BindingIncompatibility(source, destination, uncheckedReferenceBinding: uncheckedReferenceBinding, definitionWide: MethodBodyPatching.IsDefinitionWide(creator.config.original));
			if (reason != null) throw creator.InvalidBinding(patch, context, binding, source, destination, reason);
		}

		static bool IsFieldInjection(InjectedParameter injection) => injection.argumentMode == ArgumentMode.Default && injection.realName.StartsWith(INSTANCE_FIELD_PREFIX, StringComparison.Ordinal);
		static bool IsLocalInjection(InjectedParameter injection) => injection.argumentMode == ArgumentMode.Persistent
			|| injection.argumentMode == ArgumentMode.Default && injection.realName.StartsWith("__var_", StringComparison.Ordinal);

		internal static void PrepareInfixOuterLocals(this MethodCreator creator, IEnumerable<MethodInfo> fixes, PatchBindingContext outer, bool postfix = false)
		{
			foreach (var fix in fixes)
				foreach (var injection in creator.config.InjectionsFor(fix, skipFirst: postfix && fix.ReturnType != typeof(void))
					.Where(injection => injection.outer && IsLocalInjection(injection)))
					_ = creator.InfixLocal(fix, injection, outer);
		}

		static InjectionStorage InfixLocal(this MethodCreator creator, MethodInfo patch, InjectedParameter injection, PatchBindingContext context)
		{
			if (injection.argumentMode == ArgumentMode.Persistent)
			{
				var persistentKey = (patch.DeclaringType, "__var_" + injection.realName);
				if (!context.variables.TryGetValue(persistentKey, out var persistent))
					context.variables[persistentKey] = persistent = creator.config.persistence.Storage(patch.DeclaringType, injection.realName, ElementType(injection.parameterInfo.ParameterType));
				return persistent;
			}
			var name = injection.realName.Substring(6);
			InjectionStorage local;
			if (int.TryParse(name, out var index))
			{
				if (index < 0 || index >= creator.config.originalVariables.Length)
					throw BindingError(patch, injection, context, "The requested original local index does not exist");
				var variable = creator.config.originalVariables[index];
				RuntimeAsync.ValidateSlot(variable.LocalType, creator.config, patch, injection.realName, variable.IsPinned);
				return context.originalLocals?[index] ?? new InjectionStorage(variable);
			}
			else
			{
				if (name.Length == 0) throw BindingError(patch, injection, context, "A synthetic local needs a name");
				if (name.All(char.IsDigit)) throw BindingError(patch, injection, context, "The requested original local index is too large");
				var key = (patch.DeclaringType, injection.realName);
				if (!context.variables.TryGetValue(key, out local))
				{
					var type = ElementType(injection.parameterInfo.ParameterType);
					RuntimeAsync.ValidateSlot(type, creator.config, patch, injection.realName);
					local = new InjectionStorage(creator.config.DeclareLocal(type));
					context.variables[key] = local;
					creator.config.patch.Definition.Body.InitLocals = true;
				}
			}
			if (ElementType(local.type) != ElementType(injection.parameterInfo.ParameterType))
				throw BindingError(patch, injection, context, $"Local type {local.type.FullDescription()} does not match");
			return local;
		}

		static FieldInfo ResolveField(InjectedParameter injection, PatchBindingContext context)
		{
			var name = injection.realName.Substring(INSTANCE_FIELD_PREFIX.Length);
			var field = name.Length != 0 && name.All(char.IsDigit)
				? AccessTools.DeclaredField(context.receiverType, int.Parse(name)) : AccessTools.Field(context.receiverType, name);
			return field ?? throw new ArgumentException($"No field {name} found on {context.receiverType?.FullDescription() ?? "null"}");
		}

		static int ResolveArgumentIndex(MethodInfo patch, InjectedParameter injection, PatchBindingContext context)
		{
			if (injection.argumentMode == ArgumentMode.Original)
			{
				var index = Array.IndexOf(context.parameterNames, injection.realName);
				if (index < 0) throw BindingError(patch, injection, context, $"Parameter \"{injection.realName}\" not found");
				return index;
			}
			if (injection.realName.StartsWith(PARAM_INDEX_PREFIX, StringComparison.Ordinal))
			{
				if (!int.TryParse(injection.realName.Substring(PARAM_INDEX_PREFIX.Length), out var index) || index < 0 || index >= context.arguments.Length)
					throw BindingError(patch, injection, context, $"No parameter at requested index {injection.realName}");
				return index;
			}
			return patch.GetArgumentIndex(context.parameterNames, injection.parameterInfo);
		}

		internal static bool AffectsOriginal(this MethodCreator creator, MethodInfo fix) => creator.AffectsOriginal(fix, false);

		internal static bool AffectsOriginal(this MethodCreator creator, MethodInfo fix, bool infix)
		{
			if (fix.ReturnType == typeof(bool))
				return true;

			if (creator.config.injections.TryGetValue(fix, out var injectedParameters) == false)
				return false;

			return injectedParameters.Any(parameter =>
			{
				var injectionType = parameter.TypeFor(infix);
				if (injectionType == InjectionType.Instance)
					return false;
				if (injectionType is InjectionType.OriginalMethod or InjectionType.OriginalMember)
					return false;
				if (injectionType == InjectionType.State)
					return false;

				var p = parameter.parameterInfo;
				if (p.IsOut || p.IsRetval)
					return true;
				var type = p.ParameterType;
				if (type.IsByRef)
					return true;
				if (AccessTools.IsValue(type) is false && AccessTools.IsStruct(type) is false)
					return true;

				return false;
			});
		}

		internal static CodeInstruction MarkBlock(this MethodCreator _, ExceptionBlockType blockType)
			=> Nop.WithBlocks(new ExceptionBlock(blockType));

		internal static List<CodeInstruction> EmitPatchCall(this MethodCreator creator, MethodInfo patch, PatchBindingContext context,
			bool allowFirstParamPassthrough, PatchBindingContext outerContext = null, bool uncheckedReferenceBinding = false, MethodBase instantiation = null)
		{
			// The bindings of a callback registered on a closed instantiation bridge the definition's open types during this call.
			var previousInstantiation = creator.config.instantiation;
			creator.config.instantiation = instantiation;
			try { return creator.EmitPatchCallCore(patch, context, allowFirstParamPassthrough, outerContext, uncheckedReferenceBinding); }
			finally { creator.config.instantiation = previousInstantiation; }
		}

		static List<CodeInstruction> EmitPatchCallCore(this MethodCreator creator, MethodInfo patch, PatchBindingContext context,
			bool allowFirstParamPassthrough, PatchBindingContext outerContext, bool uncheckedReferenceBinding)
		{
			var boxedArguments = new List<(InjectionStorage storage, LocalBuilder variable)>();
			var boxedInstances = new List<(InjectionStorage storage, LocalBuilder variable)>();
			var codes = new List<CodeInstruction>();
			var skipResult = allowFirstParamPassthrough && patch.ReturnType != typeof(void) && patch.GetParameters().FirstOrDefault()?.ParameterType == patch.ReturnType;
			var arrayInjections = creator.config.InjectionsFor(patch).Skip(skipResult ? 1 : 0).Where(injection => injection.injectionType == InjectionType.ArgsArray).ToList();
			var innerArray = arrayInjections.Any(injection => !injection.outer);
			var outerArray = arrayInjections.Any(injection => injection.outer);
			if (innerArray)
				codes.AddRange(outerContext is null ? RefreshArgumentArray(context) : creator.LoadInfixArgumentArray(context));
			if (outerArray && outerContext != null)
				codes.AddRange(creator.LoadInfixArgumentArray(outerContext));
			codes.AddRange(creator.EmitCallParameter(patch, context, outerContext, allowFirstParamPassthrough,
				out var boxedResult, out var refResultUsed, boxedInstances, boxedArguments, uncheckedReferenceBinding));
			if (outerContext != null && InfixInlining.TryInline(patch, creator.config.il, out var inlined, creator.config.debug)) codes.AddRange(inlined);
			else codes.Add(Call[patch]);
			if (innerArray)
				codes.AddRange(creator.RestoreArgumentArray(context));
			if (outerArray && outerContext != null)
				codes.AddRange(creator.RestoreArgumentArray(outerContext));
			codes.AddRange(CopyBackBoxes(boxedInstances));
			if (refResultUsed)
			{
				var label = creator.config.DefineLabel();
				var resultRef = context.variables[InjectionType.ResultRef];
				codes.Add(Ldloc[resultRef]);
				codes.Add(Brfalse_S[label]);
				codes.Add(Ldloc[resultRef]);
				codes.Add(Callvirt[AccessTools.Method(resultRef.LocalType, "Invoke")]);
				codes.Add(Stloc[context.variables[InjectionType.Result]]);
				codes.Add(Ldnull);
				codes.Add(Stloc[resultRef]);
				codes.Add(Nop.WithLabels(label));
			}
			else if (boxedResult != null)
			{
				codes.Add(Ldloc[boxedResult]);
				codes.Add(Unbox_Any[context.returnType]);
				codes.Add(Stloc[context.variables[InjectionType.Result]]);
			}
			codes.AddRange(CopyBackBoxes(boxedArguments));
			return codes;
		}

		static List<CodeInstruction> CopyBackBoxes(List<(InjectionStorage storage, LocalBuilder variable)> boxes)
		{
			var codes = new List<CodeInstruction>();
			foreach (var (storage, variable) in boxes)
			{
				var type = storage.type.IsByRef ? storage.type.GetElementType() : storage.type;
				if (storage.type.IsByRef) codes.Add(storage.Load());
				codes.Add(Ldloc[variable]);
				codes.Add(Unbox_Any[type]);
				codes.Add(storage.type.IsByRef ? Stobj[type] : storage.Store());
			}
			return codes;
		}

		static List<CodeInstruction> EmitCallParameter(
			this MethodCreator creator,
			MethodInfo patch,
			PatchBindingContext innerContext,
			PatchBindingContext outerContext,
			bool allowFirsParamPassthrough,
			out LocalBuilder tmpObjectVar,
			out bool refResultUsed,
			List<(InjectionStorage storage, LocalBuilder variable)> tmpInstanceBoxes,
			List<(InjectionStorage storage, LocalBuilder variable)> tmpBoxVars,
			bool uncheckedReferenceBinding
		)
		{
			tmpObjectVar = null;
			refResultUsed = false;
			var codes = new List<CodeInstruction>();

			var config = creator.config;
			var injections = config.injections[patch].ToList();

			var parameters = patch.GetParameters().ToList();
			if (allowFirsParamPassthrough && patch.ReturnType != typeof(void) && parameters.Count > 0 && parameters[0].ParameterType == patch.ReturnType)
			{
				if (outerContext is null) ValidateScope(patch, injections[0], false);
				injections.RemoveAt(0);
				parameters.RemoveAt(0);
			}

			foreach (var injection in injections)
			{
				ValidateScope(patch, injection, outerContext != null);
				var context = injection.outer ? outerContext : innerContext;
				var original = context.member as MethodBase;
				var originalIsStatic = context.isStatic;
				var returnType = context.returnType;
				var originalType = context.receiverType;
				var injectionType = injection.TypeFor(outerContext != null);
				var paramRealName = injection.realName;
				var paramType = injection.parameterInfo.ParameterType;

				if (injection.argumentMode == ArgumentMode.Captured)
				{
					codes.AddRange(EmitCapturedVariable(patch, injection, context));
					continue;
				}

				if (injectionType == InjectionType.OriginalMethod)
				{
					if (original is null) throw BindingError(patch, injection, context, "This operation is not a method; use __originalMember for a field");
					creator.ValidateBinding(patch, injection, context, original is MethodInfo ? typeof(MethodInfo) : typeof(ConstructorInfo), valueOnly: true, uncheckedReferenceBinding: uncheckedReferenceBinding);
					if (outerContext != null && (paramType.IsByRef || !paramType.IsAssignableFrom(original is MethodInfo ? typeof(MethodInfo) : typeof(ConstructorInfo))))
						throw BindingError(patch, injection, context, "__originalMethod requires a compatible by-value method type");
					if (EmitOriginalBaseMethod(creator.config.instantiation ?? original, codes))
						continue;

					codes.Add(Ldnull);
					continue;
				}

				if (injectionType == InjectionType.OriginalMember)
				{
					var memberType = context.member switch { FieldInfo => typeof(FieldInfo), ConstructorInfo => typeof(ConstructorInfo), MethodInfo => typeof(MethodInfo), _ => null };
					if (memberType is null || paramType.IsByRef || !paramType.IsAssignableFrom(memberType))
						throw BindingError(patch, injection, context, "__originalMember requires a compatible by-value member type; constants have no member");
					if (context.member is FieldInfo field)
						codes.AddRange([Ldtoken[field], Ldtoken[field.DeclaringType], Call[AccessTools.Method(typeof(FieldInfo), nameof(FieldInfo.GetFieldFromHandle), [typeof(RuntimeFieldHandle), typeof(RuntimeTypeHandle)])]]);
					else if (!EmitOriginalBaseMethod(original, codes)) codes.Add(Ldnull);
					continue;
				}

				if (injectionType == InjectionType.Exception)
				{
					// The contract type applies even while no finalizer supplies storage, so a later finalizer cannot invalidate this declaration.
					creator.ValidateBinding(patch, injection, context, typeof(Exception), valueOnly: true, uncheckedReferenceBinding: uncheckedReferenceBinding);
					if (outerContext != null && (!context.variables.TryGetValue(InjectionType.Exception, out _)
						|| paramType.IsByRef || !paramType.IsAssignableFrom(typeof(Exception))))
						throw BindingError(patch, injection, context, "Inner __exception requires a compatible by-value finalizer parameter");
					if (context.variables.TryGetValue(InjectionType.Exception, out var exception))
						codes.Add(Ldloc[exception]);
					else
						codes.Add(Ldnull);
					continue;
				}

				if (injectionType == InjectionType.RunOriginal)
				{
					creator.ValidateBinding(patch, injection, context, typeof(bool), valueOnly: true, uncheckedReferenceBinding: uncheckedReferenceBinding);
					if (context.variables.TryGetValue(InjectionType.RunOriginal, out var runOriginal))
						codes.Add(Ldloc[runOriginal]);
					else
						codes.Add(Ldc_I4_0);
					continue;
				}

				if (injectionType == InjectionType.Instance)
				{
					creator.ValidateBinding(patch, injection, context, context.receiver?.type,
						boxes: outerContext != null || originalType?.IsValueType == true && ElementType(paramType) == typeof(object), uncheckedReferenceBinding: uncheckedReferenceBinding);
					if (outerContext != null)
					{
						if (context.receiver is null)
						{
							if (paramType.IsByRef || paramType.IsValueType || !CanStoreInObjectArray(paramType))
								throw BindingError(patch, injection, context, "A static method has no receiver for this parameter");
							codes.Add(Ldnull);
						}
						else
							codes.AddRange(creator.EmitStorage(patch, injection, context, context.receiver.Value, true, tmpInstanceBoxes, uncheckedReferenceBinding: uncheckedReferenceBinding));
						continue;
					}
					if (originalIsStatic)
						codes.Add(Ldnull);
					else
					{
						var parameterIsRef = paramType.IsByRef;
						var parameterIsObject = paramType == typeof(object) || paramType == typeof(object).MakeByRefType();

						if (originalType.IsValueType)
						{
							if (parameterIsObject)
							{
								if (parameterIsRef)
								{
									codes.Add(context.receiver.Value.Load());
									codes.Add(Ldobj[originalType]);
									codes.Add(Box[originalType]);
									var tmpInstanceBoxingVar = config.DeclareLocal(typeof(object));
									codes.Add(Stloc[tmpInstanceBoxingVar]);
									codes.Add(Ldloca[tmpInstanceBoxingVar]);
									tmpInstanceBoxes.Add((context.receiver.Value, tmpInstanceBoxingVar));
								}
								else
								{
									codes.Add(context.receiver.Value.Load());
									codes.Add(Ldobj[originalType]);
									codes.Add(Box[originalType]);
								}
							}
							else
							{
								if (parameterIsRef)
									codes.Add(context.receiver.Value.Load());
								else
								{
									codes.Add(context.receiver.Value.Load());
									codes.Add(Ldobj[originalType]);
								}
							}
						}
						else
						{
							if (parameterIsRef)
								codes.Add(context.receiver.Value.LoadAddress());
							else
								codes.Add(context.receiver.Value.Load());
						}
						if (creator.Bridges(originalType, paramType)) codes.Add(GenericFamily.Convert(originalType, paramType));
					}
					continue;
				}

				if (injectionType == InjectionType.ArgsArray)
				{
					creator.ValidateBinding(patch, injection, context, typeof(object[]), valueOnly: true, uncheckedReferenceBinding: uncheckedReferenceBinding);
					foreach (var parameter in context.parameters)
						if (!CanStoreInObjectArray(ElementType(parameter.ParameterType)))
							throw creator.InvalidBinding(patch, context, $"parameter {injection.parameterInfo.Name} bound to __args, argument {parameter.Name}",
								parameter.ParameterType, paramType, "The argument cannot be represented in object[]; use a typed parameter");
					if (context.variables.TryGetValue(InjectionType.ArgsArray, out var argsArrayVar))
						codes.Add(Ldloc[argsArrayVar]);
					else
						codes.Add(Ldnull);
					continue;
				}

				if (IsFieldInjection(injection))
				{
					var fieldInfo = ResolveField(injection, context);
					var instance = fieldInfo.IsStatic ? null : context.receiver ?? SurrogateReceiver(context, outerContext, fieldInfo.DeclaringType, uncheckedReferenceBinding);
					if (!fieldInfo.IsStatic && instance is null)
						throw creator.InvalidBinding(patch, context, $"parameter {injection.parameterInfo.Name} bound to field {fieldInfo.Name}",
							fieldInfo.FieldType, paramType, "An instance field requires a receiver or a compatible first argument");
					creator.ValidateBinding(patch, injection, context, fieldInfo.FieldType,
						boxes: outerContext != null && !paramType.IsByRef, sourceName: $"field {fieldInfo.DeclaringType.FullDescription()}.{fieldInfo.Name}", uncheckedReferenceBinding: uncheckedReferenceBinding);
					if (outerContext != null)
					{
						ValidateStorageType(patch, injection, context, fieldInfo.FieldType, false);
					}

					if (fieldInfo.IsStatic)
						codes.Add(paramType.IsByRef ? Ldsflda[fieldInfo] : Ldsfld[fieldInfo]);
					else
					{
						if (context.receiver is null) codes.AddRange(LoadSurrogate(instance.Value));
						else
						{
							codes.Add(context.receiver.Value.Load());
							if (outerContext != null && context.receiver.Value.type.IsByRef && !originalType.IsValueType)
								codes.Add(Ldobj[originalType]);
						}
						codes.Add(paramType.IsByRef ? Ldflda[fieldInfo] : Ldfld[fieldInfo]);
					}
					if (creator.Bridges(fieldInfo.FieldType, paramType)) codes.Add(GenericFamily.Convert(fieldInfo.FieldType, paramType));
					if (outerContext != null && !paramType.IsByRef && fieldInfo.FieldType.IsValueType && !paramType.IsValueType)
						codes.Add(Box[fieldInfo.FieldType]);
					continue;
				}

				if (injectionType == InjectionType.State)
				{
					if (context.variables.TryGetValue(MethodCreatorConfig.StateKey(patch, creator.config.instantiation), out var stateVar))
					{
						creator.ValidateBinding(patch, injection, context, stateVar.type, boxes: outerContext != null, uncheckedReferenceBinding: uncheckedReferenceBinding);
						if (outerContext != null) codes.AddRange(creator.EmitStorage(patch, injection, context, stateVar, true, tmpBoxVars, uncheckedReferenceBinding: uncheckedReferenceBinding));
						else codes.Add(paramType.IsByRef ? stateVar.LoadAddress() : stateVar.Load());
					}
					else
					{
						creator.ValidateBinding(patch, injection, context, null, uncheckedReferenceBinding: uncheckedReferenceBinding);
						codes.Add(Ldnull);
					}
					continue;
				}

				if (outerContext != null && IsLocalInjection(injection))
				{
					var local = creator.InfixLocal(patch, injection, context);
					codes.AddRange(creator.EmitStorage(patch, injection, context, local, true, tmpBoxVars, uncheckedReferenceBinding: uncheckedReferenceBinding));
					continue;
				}

				if (injectionType == InjectionType.Result)
				{
					if (returnType == typeof(void))
						throw creator.InvalidBinding(patch, context, $"parameter {injection.parameterInfo.Name} bound to __result", returnType, paramType, "A void operation has no result");
					creator.ValidateBinding(patch, injection, context, returnType,
						boxes: outerContext != null || ElementType(paramType) == typeof(object), uncheckedReferenceBinding: uncheckedReferenceBinding);
					var resultType = paramType;
					if (resultType.IsByRef && returnType.IsByRef is false)
						resultType = resultType.GetElementType();
					if (resultType.IsAssignableFrom(creator.Closed(returnType)) is false)
						throw creator.InvalidBinding(patch, context, $"parameter {injection.parameterInfo.Name} bound to __result", returnType, paramType, "The existing result contract requires an assignable type");
					if (outerContext != null && !returnType.IsByRef)
						ValidateStorageType(patch, injection, context, returnType, true);
					var ldlocCode = paramType.IsByRef && returnType.IsByRef is false ? OpCodes.Ldloca : OpCodes.Ldloc;
					if ((returnType.IsValueType || returnType.IsGenericParameter) && (paramType == typeof(object).MakeByRefType()
						|| outerContext != null && paramType.IsByRef && !ElementType(paramType).IsValueType && !ElementType(paramType).IsGenericParameter))
						ldlocCode = OpCodes.Ldloc;
					codes.Add(new CodeInstruction(ldlocCode, context.variables[InjectionType.Result]));
					if (creator.Bridges(returnType, paramType))
					{
						codes.Add(GenericFamily.Convert(returnType, paramType));
						continue;
					}
					if (returnType.IsValueType || returnType.IsGenericParameter)
					{
						if (outerContext != null && !ElementType(paramType).IsValueType && !ElementType(paramType).IsGenericParameter && !CanStoreInObjectArray(returnType))
							throw BindingError(patch, injection, context, "The return value cannot be boxed");
						if (paramType == typeof(object) || outerContext != null && !paramType.IsByRef && !paramType.IsValueType && !paramType.IsGenericParameter)
							codes.Add(Box[returnType]);
						else if (paramType == typeof(object).MakeByRefType() || outerContext != null && paramType.IsByRef && !ElementType(paramType).IsValueType && !ElementType(paramType).IsGenericParameter)
						{
							codes.Add(Box[returnType]);
							tmpObjectVar = config.DeclareLocal(ElementType(paramType));
							codes.Add(Stloc[tmpObjectVar]);
							codes.Add(Ldloca[tmpObjectVar]);
						}
					}
					continue;
				}

				if (injectionType == InjectionType.ResultRef)
				{
					if (!returnType.IsByRef)
						throw new Exception(
							 $"Cannot use {InjectionType.ResultRef} with non-ref return type {returnType.FullName} of {context.Description}");

					var resultType = paramType;
					var expectedTypeRef = typeof(RefResult<>).MakeGenericType(creator.Closed(returnType.GetElementType())).MakeByRefType();
					if (resultType != expectedTypeRef)
						throw new Exception(
							 $"Wrong type of {InjectedParameter.RESULT_REF_VAR} for {context.Description}. Expected {expectedTypeRef.FullName}, got {resultType.FullName}");

					codes.Add(Ldloca[context.variables[InjectionType.ResultRef]]);

					refResultUsed = true;
					continue;
				}

				if (injection.argumentMode == ArgumentMode.Default && context.variables.TryGetValue(paramRealName, out var localBuilder))
				{
					creator.ValidateBinding(patch, injection, context, localBuilder.type, uncheckedReferenceBinding: uncheckedReferenceBinding);
					codes.Add(paramType.IsByRef ? localBuilder.LoadAddress() : localBuilder.Load());
					continue;
				}

				var argumentIdx = ResolveArgumentIndex(patch, injection, context);
				if (argumentIdx == -1)
				{
					var harmonyMethod = HarmonyMethodExtensions.GetMergedFromType(paramType);
					harmonyMethod.methodType ??= MethodType.Normal;
					var delegateOriginal = harmonyMethod.GetOriginalMethod();
					if (delegateOriginal is MethodInfo methodInfo)
					{
						var delegateConstructor = paramType.GetConstructor([typeof(object), typeof(IntPtr)]);
						if (delegateConstructor is not null)
						{
							var instance = methodInfo.IsStatic ? null : context.receiver ?? SurrogateReceiver(context, outerContext, methodInfo.DeclaringType, uncheckedReferenceBinding);
							creator.ValidateDelegate(patch, injection, context, methodInfo, instance, uncheckedReferenceBinding);
							if (methodInfo.IsStatic)
								codes.Add(Ldnull);
							else if (context.receiver is null)
								codes.AddRange(LoadSurrogate(instance.Value, boxed: true));
							else
							{
								if (outerContext != null && !methodInfo.DeclaringType.IsAssignableFrom(originalType))
									throw BindingError(patch, injection, context, "The requested delegate method is incompatible with the receiver");
								codes.Add(context.receiver.Value.Load());
								if (outerContext != null && context.receiver.Value.type.IsByRef && !originalType.IsValueType)
									codes.Add(Ldobj[originalType]);
								if (originalType != null && originalType.IsValueType)
								{
									if (outerContext != null && !CanStoreInObjectArray(originalType))
										throw BindingError(patch, injection, context, "The receiver cannot be boxed for a delegate");
									codes.Add(Ldobj[originalType]);
									codes.Add(Box[originalType]);
								}
							}

							if (methodInfo.IsStatic is false && harmonyMethod.nonVirtualDelegate is false)
							{
								codes.Add(Dup);
								codes.Add(Ldvirtftn[methodInfo]);
							}
							else
								codes.Add(Ldftn[methodInfo]);
							codes.Add(Newobj[delegateConstructor]);
							continue;
						}
					}

					throw new Exception($"Parameter \"{paramRealName}\" not found in {context.Description}");
				}
				codes.AddRange(creator.EmitStorage(patch, injection, context, context.arguments[argumentIdx], outerContext != null, tmpBoxVars,
					$"argument {argumentIdx} ({context.parameterNames[argumentIdx]})", uncheckedReferenceBinding: uncheckedReferenceBinding));
			}
			return codes;
		}

		static List<CodeInstruction> EmitCapturedVariable(MethodInfo patch, InjectedParameter injection, PatchBindingContext context)
		{
			var capture = CapturedVariableResolver.Resolve(context, injection.realName);
			var writable = injection.parameterInfo.ParameterType.IsByRef;
			ValidateStorageType(patch, injection, context, capture.Type, false);
			foreach (var field in capture.fields) ValidateInfixField(field);
			if (writable && capture.fields.Where((field, index) => index == capture.fields.Length - 1 || field.FieldType.IsValueType).Any(field => field.IsInitOnly))
				throw BindingError(patch, injection, context, "A captured readonly value cannot be written");
			var root = capture.root;
			var rootType = ElementType(root.type);
			var codes = new List<CodeInstruction> { rootType.IsValueType && !root.type.IsByRef ? root.LoadAddress() : root.Load() };
			if (!rootType.IsValueType && root.type.IsByRef) codes.Add(Ldobj[rootType]);
			for (var index = 0; index < capture.fields.Length; index++)
			{
				var field = capture.fields[index];
				var address = index == capture.fields.Length - 1 ? writable : field.FieldType.IsValueType;
				codes.Add(address ? Ldflda[field] : Ldfld[field]);
			}
			if (!writable && capture.Type.IsValueType && !injection.parameterInfo.ParameterType.IsValueType) codes.Add(Box[capture.Type]);
			return codes;
		}

		static List<CodeInstruction> EmitStorage(this MethodCreator creator, MethodInfo patch, InjectedParameter injection,
			PatchBindingContext context, InjectionStorage argument, bool infix, List<(InjectionStorage storage, LocalBuilder variable)> tmpBoxVars, string sourceName = null, bool uncheckedReferenceBinding = false)
		{
			creator.ValidateBinding(patch, injection, context, argument.type, boxes: true, sourceName: sourceName, uncheckedReferenceBinding: uncheckedReferenceBinding);
			var codes = new List<CodeInstruction>();
			var config = creator.config;
			var paramType = injection.parameterInfo.ParameterType;
			if (infix) ValidateStorageType(patch, injection, context, ElementType(argument.type), true);
			var originalParamType = argument.type;
			var originalParamElementType = originalParamType.IsByRef ? originalParamType.GetElementType() : originalParamType;
			var patchParamType = paramType;
			var patchParamElementType = patchParamType.IsByRef ? patchParamType.GetElementType() : patchParamType;
			var originalIsNormal = originalParamType.IsByRef is false;
			var patchIsNormal = injection.parameterInfo.IsOut is false && patchParamType.IsByRef is false;
			var closedElementType = creator.Closed(originalParamElementType);
			// By-value open loads still need box T so the body is valid for siblings that skip this callback.
			var needsBoxing = (closedElementType.IsValueType || closedElementType.IsGenericParameter || patchIsNormal && originalParamElementType.IsGenericParameter)
				&& !patchParamElementType.IsValueType && !patchParamElementType.IsGenericParameter;
			var bridges = creator.Bridges(originalParamType, patchParamType);

			if (originalIsNormal == patchIsNormal)
			{
				codes.Add(argument.Load());
				if (bridges)
					codes.Add(GenericFamily.Convert(originalParamElementType, patchParamElementType));
				else if (needsBoxing)
				{
					if (patchIsNormal)
						codes.Add(Box[originalParamElementType]);
					else
					{
						codes.Add(Ldobj[originalParamElementType]);
						codes.Add(Box[originalParamElementType]);
						var tmpBoxVar = config.DeclareLocal(patchParamElementType);
						codes.Add(Stloc[tmpBoxVar]);
						codes.Add(Ldloca_S[tmpBoxVar]);
						tmpBoxVars.Add((argument, tmpBoxVar));
					}
				}
				return codes;
			}

			if (originalIsNormal && patchIsNormal is false)
			{
				if (needsBoxing)
				{
					codes.Add(argument.Load());
					codes.Add(Box[originalParamElementType]);
					var tmpBoxVar = config.DeclareLocal(patchParamElementType);
					codes.Add(Stloc[tmpBoxVar]);
					codes.Add(Ldloca_S[tmpBoxVar]);
					tmpBoxVars.Add((argument, tmpBoxVar));
				}
				else
					codes.Add(argument.LoadAddress());
				return codes;
			}

			codes.Add(argument.Load());
			if (bridges)
			{
				codes.Add(Ldobj[originalParamElementType]);
				codes.Add(GenericFamily.Convert(originalParamElementType, patchParamElementType));
			}
			else if (needsBoxing)
			{
				codes.Add(Ldobj[originalParamElementType]);
				codes.Add(Box[originalParamElementType]);
			}
			else
			{
				if (originalParamElementType.IsValueType || originalParamElementType.IsGenericParameter)
					codes.Add(Ldobj[originalParamElementType]);
				else
					codes.Add(LoadIndOpCodeFor(originalParamElementType));
			}
			return codes;
		}

		static void ValidateDelegate(this MethodCreator creator, MethodInfo patch, InjectedParameter injection, PatchBindingContext context, MethodInfo method,
			InjectionStorage? instance, bool uncheckedReferenceBinding)
		{
			var delegateType = injection.parameterInfo.ParameterType;
			var binding = $"parameter {injection.parameterInfo.Name} bound to delegate {method.FullDescription()}";
			if (!method.IsStatic)
			{
				var reason = instance is null ? "An instance delegate requires a receiver or a compatible first argument"
					: BindingIncompatibility(context.receiver is null ? ElementType(instance.Value.type) : context.receiverType, method.DeclaringType, boxes: true, uncheckedReferenceBinding: uncheckedReferenceBinding);
				if (reason != null) throw creator.InvalidBinding(patch, context, binding, instance?.type, method.DeclaringType, reason);
			}
			// The existing constructor fallback also admits custom handles with no delegate invocation contract.
			if (!typeof(Delegate).IsAssignableFrom(delegateType)) return;
			var invoke = delegateType.GetMethod("Invoke");
			var supplied = invoke.GetParameters();
			var requested = method.GetParameters();
			if (supplied.Length != requested.Length)
				throw creator.InvalidBinding(patch, context, binding, delegateType, method.DeclaringType,
					$"The delegate supplies {supplied.Length} arguments but the method takes {requested.Length}");
			for (var i = 0; i < supplied.Length; i++) Check(supplied[i].ParameterType, requested[i].ParameterType, $"argument {i}");
			Check(method.ReturnType, invoke.ReturnType, "return value");

			void Check(Type source, Type destination, string part)
			{
				var reason = (source == typeof(void)) != (destination == typeof(void)) ? "The delegate and method disagree on whether there is a result"
					: source.IsByRef != destination.IsByRef ? "The delegate and method require different value/address shapes"
					: BindingIncompatibility(source, destination, uncheckedReferenceBinding: uncheckedReferenceBinding);
				if (reason != null) throw creator.InvalidBinding(patch, context, $"{binding}, {part}", source, destination, reason);
			}
		}

		// Ordinary patches keep Harmony 2's first-argument fallback for static originals, limited to an argument that can hold the instance.
		static InjectionStorage? SurrogateReceiver(PatchBindingContext context, PatchBindingContext outerContext, Type declaringType, bool uncheckedReferenceBinding)
		{
			if (outerContext != null || context.arguments.Length == 0) return null;
			var first = context.arguments[0];
			var type = ElementType(first.type);
			var compatible = type.IsValueType || declaringType.IsValueType ? type == declaringType
				: BindingIncompatibility(type, declaringType, uncheckedReferenceBinding: uncheckedReferenceBinding) is null;
			return compatible ? first : null;
		}

		// Loads the instance as a field receiver (object reference or managed pointer) or, boxed, as a delegate target.
		static IEnumerable<CodeInstruction> LoadSurrogate(InjectionStorage storage, bool boxed = false)
		{
			var type = ElementType(storage.type);
			if (!type.IsValueType) return storage.type.IsByRef ? [storage.Load(), Ldind_Ref] : [storage.Load()];
			if (!boxed) return storage.type.IsByRef ? [storage.Load()] : [storage.LoadAddress()];
			return storage.type.IsByRef ? [storage.Load(), Ldobj[type], Box[type]] : [storage.Load(), Box[type]];
		}

		static void ValidateStorageType(MethodInfo patch, InjectedParameter injection, PatchBindingContext context, Type source, bool allowBoxedRef)
		{
			var destination = ElementType(injection.parameterInfo.ParameterType);
			var byRef = injection.parameterInfo.ParameterType.IsByRef;
			var box = source.IsValueType && !destination.IsValueType;
			if (source == destination) return;
			if (box && (!CanStoreInObjectArray(source) || byRef && !allowBoxedRef))
				throw BindingError(patch, injection, context, $"Value of type {source.FullDescription()} cannot use this boxed binding");
			if (!destination.IsAssignableFrom(source) || byRef && !box)
				throw BindingError(patch, injection, context, $"Storage type {source.FullDescription()} is incompatible");
		}

		internal static List<CodeInstruction> RestoreArgumentArray(this MethodCreator _, PatchBindingContext context)
		{
			var codes = new List<CodeInstruction>();
			var parameters = context.parameters;
			var i = 0;
			var arrayIdx = 0;
			foreach (var pInfo in parameters)
			{
				var argument = context.arguments[i++];
				var pType = pInfo.ParameterType;
				if (argument.type.IsByRef)
				{
					pType = ElementType(pType);

					codes.Add(argument.Load());
					codes.Add(Ldloc[context.variables[InjectionType.ArgsArray]]);
					codes.Add(Ldc_I4[arrayIdx]);
					codes.Add(Ldelem_Ref);

					if (pType.IsValueType || pType.IsGenericParameter)
					{
						codes.Add(Unbox_Any[pType]);
						if (AccessTools.IsStruct(pType) || pType.IsGenericParameter)
							codes.Add(Stobj[pType]);
						else
							codes.Add(StoreIndOpCodeFor(pType));
					}
					else
					{
						codes.Add(Castclass[pType]);
						codes.Add(Stind_Ref);
					}
				}
				else
				{
					codes.Add(Ldloc[context.variables[InjectionType.ArgsArray]]);
					codes.Add(Ldc_I4[arrayIdx]);
					codes.Add(Ldelem_Ref);
					if (pType.IsValueType || pType.IsGenericParameter)
						codes.Add(Unbox_Any[pType]);
					else
						codes.Add(Castclass[pType]);
					codes.Add(argument.Store());
				}
				arrayIdx++;
			}
			return codes;
		}

		internal static IEnumerable<CodeInstruction> CleanupCodes(this MethodCreator creator, IEnumerable<CodeInstruction> instructions, List<Label> endLabels)
		{
			foreach (var instruction in instructions)
			{
				var code = instruction.opcode;
				if (code == OpCodes.Ret)
				{
					var endLabel = creator.config.DefineLabel();
					yield return Br[endLabel].WithLabels(instruction.labels).WithBlocks(instruction.blocks);
					endLabels.Add(endLabel);
				}
				else if (shortJumps.TryGetValue(code, out var longJump))
					yield return new CodeInstruction(longJump, instruction.operand).WithLabels(instruction.labels).WithBlocks(instruction.blocks);
				else
					yield return instruction;
			}
		}

		internal static void LogCodes(this MethodCreator _, Emitter emitter, List<CodeInstruction> codeInstructions)
		{
			var codePos = emitter.CurrentPos();
			emitter.Variables().Do(FileLog.LogIL);

			codeInstructions.Do(codeInstruction =>
			{
				codeInstruction.labels.Do(label => FileLog.LogIL(codePos, label));
				codeInstruction.blocks.Do(block => FileLog.LogILBlockBegin(codePos, block));

				var code = codeInstruction.opcode;
				var operand = codeInstruction.operand;

				var realCode = true;
				switch (code.OperandType)
				{
					case OperandType.InlineNone:
						var comment = codeInstruction.IsAnnotation();
						if (comment != null)
						{
							FileLog.LogILComment(codePos, comment);
							realCode = false;
						}
						else
							FileLog.LogIL(codePos, code);
						break;

					case OperandType.InlineSig:
						FileLog.LogIL(codePos, code, (ICallSiteGenerator)operand);
						break;

					default:
						FileLog.LogIL(codePos, code, operand);
						break;
				}

				codeInstruction.blocks.Do(block => FileLog.LogILBlockEnd(codePos, block));
				if (realCode) codePos += codeInstruction.GetSize();
			});

			FileLog.FlushBuffer();
		}

		internal static void EmitCodes(this MethodCreator _, Emitter emitter, List<CodeInstruction> codeInstructions)
		{
			// pass5 - mark labels and exceptions and emit codes
			//
			codeInstructions.Do(codeInstruction =>
			{
				// mark all labels
				codeInstruction.labels.Do(label => emitter.MarkLabel(label));

				// start all exception blocks
				codeInstruction.blocks.Do(block => emitter.MarkBlockBefore(block, out var _));

				var code = codeInstruction.opcode;
				var operand = codeInstruction.operand;

				switch (code.OperandType)
				{
					case OperandType.InlineNone:
						if (codeInstruction.IsAnnotation() == null)
							emitter.Emit(code);
						break;

					case OperandType.InlineSig:
						if (operand is null)
							throw new Exception($"Wrong null argument: {codeInstruction}");
						if ((operand is ICallSiteGenerator) is false)
							throw new Exception($"Wrong Emit argument type {operand.GetType()} in {codeInstruction}");
						emitter.Emit(code, (ICallSiteGenerator)operand);
						break;

					default:
						if (operand is null)
							throw new Exception($"Wrong null argument: {codeInstruction}");
						if (code != OpCodes.Ldtoken || operand is not Type { IsGenericTypeDefinition: true } type
							|| !emitter.EmitGenericTypeToken(code, type, type == codeInstruction.genericInstantiation)) emitter.DynEmit(code, operand);
						break;
				}

				codeInstruction.blocks.Do(block => emitter.MarkBlockAfter(block));
			});
		}

		static List<CodeInstruction> InitializeOutParameter(InjectionStorage argument, Type type)
		{
			return type.IsByRef ? [argument.Load(), Initobj[type.GetElementType()]] : [];
		}

		static CodeInstruction LoadIndOpCodeFor(Type type)
		{
			if (PrimitivesWithObjectTypeCode.Contains(type) || IsNativePointer(type))
				return Ldind_I;

			return Type.GetTypeCode(type) switch
			{
				TypeCode.SByte or TypeCode.Byte or TypeCode.Boolean => Ldind_I1,
				TypeCode.Char or TypeCode.Int16 or TypeCode.UInt16 => Ldind_I2,
				TypeCode.Int32 or TypeCode.UInt32 => Ldind_I4,
				TypeCode.Int64 or TypeCode.UInt64 => Ldind_I8,
				TypeCode.Single => Ldind_R4,
				TypeCode.Double => Ldind_R8,
				TypeCode.DateTime or TypeCode.Decimal => throw new NotSupportedException(),
				TypeCode.Empty or TypeCode.Object or TypeCode.DBNull or TypeCode.String => Ldind_Ref,
				_ => Ldind_Ref,
			};
		}

		static readonly MethodInfo m_GetMethodFromHandle1 = typeof(MethodBase).GetMethod("GetMethodFromHandle", [typeof(RuntimeMethodHandle)]);
		static readonly MethodInfo m_GetMethodFromHandle2 = typeof(MethodBase).GetMethod("GetMethodFromHandle", [typeof(RuntimeMethodHandle), typeof(RuntimeTypeHandle)]);
		internal static bool EmitOriginalBaseMethod(MethodBase original, List<CodeInstruction> codes)
		{
			if (original is MethodInfo method)
				codes.Add(Ldtoken[method]);
			else if (original is ConstructorInfo constructor)
				codes.Add(Ldtoken[constructor]);
			else
				return false;

			var type = original.ReflectedType;
			if (type.IsGenericType)
				codes.Add(new CodeInstruction(OpCodes.Ldtoken, type) { genericInstantiation = type });
			codes.Add(Call[type.IsGenericType ? m_GetMethodFromHandle2 : m_GetMethodFromHandle1]);
			return true;
		}

		static readonly HashSet<Type> PrimitivesWithObjectTypeCode = [typeof(nint), typeof(nuint), typeof(IntPtr), typeof(UIntPtr)];
		static CodeInstruction StoreIndOpCodeFor(Type type)
		{
			if (PrimitivesWithObjectTypeCode.Contains(type) || IsNativePointer(type))
				return Stind_I;

			return Type.GetTypeCode(type) switch
			{
				TypeCode.SByte or TypeCode.Byte or TypeCode.Boolean => Stind_I1,
				TypeCode.Char or TypeCode.Int16 or TypeCode.UInt16 => Stind_I2,
				TypeCode.Int32 or TypeCode.UInt32 => Stind_I4,
				TypeCode.Int64 or TypeCode.UInt64 => Stind_I8,
				TypeCode.Single => Stind_R4,
				TypeCode.Double => Stind_R8,
				TypeCode.DateTime or TypeCode.Decimal => throw new NotSupportedException(),
				TypeCode.Empty or TypeCode.Object or TypeCode.DBNull or TypeCode.String => Stind_Ref,
				_ => Stind_Ref,
			};
		}
	}
}
