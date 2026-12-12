using Mono.Cecil;
using MonoMod.Utils;
using System;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace HarmonyLib
{
	internal static class FunctionPointerMetadata
	{
		// MonoMod imports function pointers as nameless types. Restore their signatures before the overload is lost.
		static bool IsNameless(TypeReference type) => type.GetElementType() is { Name: null or "" } and not TypeSpecification;
		static readonly MethodInfo requiredModifiers = typeof(Type).GetMethod("GetRequiredCustomModifiers");
		static readonly MethodInfo optionalModifiers = typeof(Type).GetMethod("GetOptionalCustomModifiers");
		static readonly MethodInfo modifiedParameter = typeof(ParameterInfo).GetMethod("GetModifiedParameterType");
		static readonly MethodInfo modifiedField = typeof(FieldInfo).GetMethod("GetModifiedFieldType");

		// Ordinary reflection types erase the difference between unmanaged calling conventions.
		static TypeReference ImportParameter(MethodReference method, ParameterInfo parameter)
			=> ImportType(method.Module, (Type)modifiedParameter?.Invoke(parameter, null) ?? parameter.ParameterType, method);

		// The replacement takes an explicit receiver for an instance method.
		internal static bool RestoreReplacement(MethodDefinition definition, MethodBase original)
		{
			if (definition.HasThis || !RestoreSignature(definition, original, original.IsStatic ? 0 : 1)) return false;
			foreach (var local in definition.Body.Variables)
				local.VariableType = NativePointers(local.VariableType, definition.Module);
			return true;
		}

		// A local keeps the native int that the dynamic method writer gives it.
		static TypeReference NativePointers(TypeReference type, ModuleDefinition module) => type switch
		{
			ByReferenceType reference => new ByReferenceType(NativePointers(reference.ElementType, module)),
			PointerType pointer => new PointerType(NativePointers(pointer.ElementType, module)),
			ArrayType array => array.IsVector ? new ArrayType(NativePointers(array.ElementType, module)) : new ArrayType(NativePointers(array.ElementType, module), array.Rank),
			_ when type is not TypeSpecification && string.IsNullOrEmpty(type.Name) => module.TypeSystem.IntPtr,
			_ => type
		};

		static bool HasNamelessParameter(MethodReference method)
		{
			if (method.HasParameters)
				foreach (var parameter in method.Parameters)
					if (IsNameless(parameter.ParameterType)) return true;
			return false;
		}

		static bool RestoreSignature(MethodReference method, MethodBase source, int offset = 0)
		{
			var restoreReturn = IsNameless(method.ReturnType);
			if (!restoreReturn && !HasNamelessParameter(method)) return false;
			// A replacement has the closed signature. A member reference must name the open definition,
			// even when substituting its arguments makes two overloads look identical.
			if (method is not MethodDefinition && (source.IsGenericMethod || source.DeclaringType?.IsGenericType is true))
				source = source.Module.ResolveMethod(source.MetadataToken);
			var parameters = source.GetParameters();
			if (method.Parameters.Count != parameters.Length + offset)
				throw new NotSupportedException($"Cannot match the function pointer signature of {source.Name} to the emitted parameters.");
			var element = method.GetElementMethod();
			if (restoreReturn && source is MethodInfo info)
				element.ReturnType = ImportParameter(element, info.ReturnParameter);
			for (var i = 0; i < parameters.Length; i++)
				if (IsNameless(element.Parameters[i + offset].ParameterType))
					element.Parameters[i + offset].ParameterType = ImportParameter(element, parameters[i]);
			return true;
		}

#if !NET35 && !NETSTANDARD2_0
		// The dynamic writer needs the original runtime handle. Resolving a Cecil function pointer by name can fail.
		static readonly ConditionalWeakTable<MemberReference, MemberInfo> exactMembers = new();

		internal static void PreserveSignature(MemberReference reference, MemberInfo member)
		{
			if (reference is MethodReference method && member is MethodBase target)
			{
				if (!RestoreSignature(method, target)) return;
			}
			else if (reference is FieldReference field && member is FieldInfo source && IsNameless(field.FieldType))
			{
				if (source.DeclaringType?.IsGenericType is true) source = source.Module.ResolveField(source.MetadataToken);
				field.FieldType = ImportType(field.Module, (Type)modifiedField?.Invoke(source, null) ?? source.FieldType, field.DeclaringType);
			}
			else return;
			exactMembers.Add(reference, member);
		}

		internal static FieldInfo ResolveField(FieldReference reference)
			=> exactMembers.TryGetValue(reference, out var member) ? (FieldInfo)member : reference.ResolveReflection();
#endif

		internal static MethodBase ResolveMethod(MethodReference reference)
		{
#if !NET35 && !NETSTANDARD2_0
			if (exactMembers.TryGetValue(reference, out var member)) return (MethodBase)member;
#endif
			return reference.ResolveReflection();
		}

		// A one-dimensional zero-based array. Before .NET 8, an array of function pointers is a distinct type
		// that compares unequal to its element's MakeArrayType(), so ask the runtime where it answers.
		static readonly PropertyInfo isSZArray = typeof(Type).GetProperty("IsSZArray");
		internal static bool IsVector(Type type)
			=> isSZArray?.GetValue(type, null) is bool vector ? vector : type == type.GetElementType().MakeArrayType();

		internal static TypeReference ImportType(ModuleDefinition module, Type type, IGenericParameterProvider context = null)
		{
			var result = ImportElement(module, type, context);
			if (optionalModifiers?.Invoke(type, null) is Type[] optional)
				foreach (var modifier in optional)
					result = new OptionalModifierType(module.ImportReference(modifier), result);
			if (requiredModifiers?.Invoke(type, null) is Type[] required)
				foreach (var modifier in required)
					result = new RequiredModifierType(module.ImportReference(modifier), result);
			return result;
		}

		static TypeReference ImportElement(ModuleDefinition module, Type type, IGenericParameterProvider context)
		{
			if (type.IsByRef) return new ByReferenceType(ImportType(module, type.GetElementType(), context));
			if (type.IsPointer) return new PointerType(ImportType(module, type.GetElementType(), context));
			if (type.IsArray) return IsVector(type)
				? new ArrayType(ImportType(module, type.GetElementType(), context)) : new ArrayType(ImportType(module, type.GetElementType(), context), type.GetArrayRank());
			if (typeof(Type).GetProperty("IsFunctionPointer")?.GetValue(type, null) is true)
			{
				var pointer = new FunctionPointerType
				{
					ReturnType = ImportType(module, (Type)typeof(Type).GetMethod("GetFunctionPointerReturnType").Invoke(type, null), context)
				};
				foreach (var parameter in (Type[])typeof(Type).GetMethod("GetFunctionPointerParameterTypes").Invoke(type, null))
					pointer.Parameters.Add(new ParameterDefinition(ImportType(module, parameter, context)));
				if (typeof(Type).GetProperty("IsUnmanagedFunctionPointer")?.GetValue(type, null) is true)
				{
					// A single standard convention fits in the header. Extensible conventions use modopts on the return type.
					const MethodCallingConvention unmanaged = (MethodCallingConvention)9; // IMAGE_CEE_CS_CALLCONV_UNMANAGED
					var conventions = (Type[])typeof(Type).GetMethod("GetFunctionPointerCallingConventions").Invoke(type, null);
					pointer.CallingConvention = conventions.Length == 1 ? conventions[0].Name switch
					{
						"CallConvCdecl" => MethodCallingConvention.C,
						"CallConvStdcall" => MethodCallingConvention.StdCall,
						"CallConvThiscall" => MethodCallingConvention.ThisCall,
						"CallConvFastcall" => MethodCallingConvention.FastCall,
						_ => unmanaged
					} : unmanaged;
				}
				return pointer;
			}
			return module.ImportReference(type.UnderlyingSystemType, context);
		}
	}
}
