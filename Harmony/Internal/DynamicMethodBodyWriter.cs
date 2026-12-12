#if !NET35 && !NETSTANDARD2_0
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using ConditionalWeakTable = System.Runtime.CompilerServices.ConditionalWeakTable<System.Reflection.MethodInfo, System.Reflection.MethodInfo>;
using CecilCode = Mono.Cecil.Cil.Code;
using ExceptionHandler = Mono.Cecil.Cil.ExceptionHandler;
using FlowControl = Mono.Cecil.Cil.FlowControl;
using OperandType = Mono.Cecil.Cil.OperandType;
using StackBehaviour = Mono.Cecil.Cil.StackBehaviour;

namespace HarmonyLib
{
	// Writes one constructed body into a dynamic scope or host metadata. Patch semantics stay in MethodCreator.
	internal sealed class DynamicMethodBodyWriter
	{
		readonly MethodDefinition definition;
		readonly DynamicMethod method;
		readonly DynamicILInfo info;
		readonly MethodBase metadataSelf;
		readonly Func<object, int> import;
		readonly List<Action> publish;
		readonly Dictionary<MemberReference, object> genericMembers;
		readonly Dictionary<(object operand, bool forwarding), int> tokens = [];

		DynamicMethodBodyWriter(DynamicMethodDefinition patch, MethodBase original)
		{
			definition = patch.Definition;
			var offset = definition.HasThis ? 1 : 0;
			var parameters = new Type[definition.Parameters.Count + offset];
			if (offset != 0)
			{
				var owner = definition.DeclaringType.ResolveReflection();
				parameters[0] = owner.IsValueType ? owner.MakeByRefType() : owner;
			}
			// A copy of an original keeps the original's reflection signature. MonoMod imports a function pointer type as a nameless reference that reflection cannot resolve.
			var originalParameters = SignatureParameters(original);
			var fromOriginal = originalParameters is not null && offset == 0 && originalParameters.Length == definition.Parameters.Count;
			if (fromOriginal) originalParameters.CopyTo(parameters, 0);
			else
				foreach (var parameter in definition.Parameters) parameters[parameter.Index + offset] = SignatureType(parameter.ParameterType);
			method = new DynamicMethod(patch.Name ?? definition.Name, fromOriginal ? Native(AccessTools.GetReturnedType(original)) : SignatureType(definition.ReturnType), parameters,
				patch.OriginalMethod?.Module ?? typeof(DynamicMethodBodyWriter).Module, true)
			{ InitLocals = definition.Body.InitLocals };
			foreach (var parameter in definition.Parameters)
				method.DefineParameter(parameter.Index + offset + 1, (System.Reflection.ParameterAttributes)parameter.Attributes, parameter.Name);
			info = method.GetDynamicILInfo();
		}

		// The replacement's explicit parameters mirror MethodPatcherTools.CreateDynamicMethod: a receiver, by reference for a value type, then the parameters.
		static Type[] SignatureParameters(MethodBase original)
		{
			if (original is null) return null;
			var types = original.GetParameters().Select(parameter => Native(parameter.ParameterType)).ToList();
			if (!original.IsStatic) types.Insert(0, original.DeclaringType.IsValueType ? original.DeclaringType.MakeByRefType() : original.DeclaringType);
			return [.. types];
		}

		// MonoMod compares the detour's argument types, so the signature keeps a function pointer type where a dynamic signature can hold it.
		// .NET 11 rejects it there. A native int has the same size and GC tracking.
		static readonly PropertyInfo isFunctionPointer = typeof(Type).GetProperty("IsFunctionPointer");
		internal static bool HoldsFunctionPointers => Environment.Version.Major < 11;
		static Type Native(Type type)
		{
			if (isFunctionPointer is not null && (bool)isFunctionPointer.GetValue(type, null)) return HoldsFunctionPointers ? type : typeof(IntPtr);
			if (!type.HasElementType) return type;
			// Before .NET 8, a reference to or an array of function pointers is a distinct type that only reports a native int element. Keep it.
			var element = Native(type.GetElementType());
			if (element == type.GetElementType()) return type;
			if (type.IsByRef) return element.MakeByRefType();
			if (type.IsPointer) return element.MakePointerType();
			return FunctionPointerMetadata.IsVector(type) ? element.MakeArrayType() : element.MakeArrayType(type.GetArrayRank());
		}

		// Reflection has no function pointer type to resolve to. A native int has the same calling convention and GC tracking.
		static Type SignatureType(TypeReference type) => type switch
		{
			FunctionPointerType => typeof(IntPtr),
			ByReferenceType reference => SignatureType(reference.ElementType).MakeByRefType(),
			PointerType pointer => SignatureType(pointer.ElementType).MakePointerType(),
			ArrayType array => array.IsVector ? SignatureType(array.ElementType).MakeArrayType() : SignatureType(array.ElementType).MakeArrayType(array.Rank),
			_ when type is not TypeSpecification && string.IsNullOrEmpty(type.Name) => typeof(IntPtr),
			_ => type.ResolveReflection(),
		};

		internal static MethodInfo Generate(DynamicMethodDefinition patch, MethodBase original = null)
		{
			var writer = new DynamicMethodBodyWriter(patch, original);
			writer.Write();
			return writer.method;
		}

		DynamicMethodBodyWriter(DynamicMethodDefinition patch, MethodBase self, Func<object, int> import, List<Action> publish)
		{
			definition = patch.Definition;
			metadataSelf = self;
			genericMembers = GenericMethodContext.RuntimeMembers(patch);
			this.import = import ?? throw new ArgumentNullException(nameof(import));
			this.publish = publish;
		}

		// Self references resolve to the callable copy, or to the original when its definition receives the body directly.
		internal static byte[] GenerateBody(DynamicMethodDefinition patch, MethodBase self, Func<object, int> import, List<Action> publish)
		{
			var writer = new DynamicMethodBodyWriter(patch, self, import, publish);
			var (code, locals, exceptions, maximum) = writer.Encode();
			var localToken = patch.Definition.Body.HasVariables ? writer.Import(locals) : 0;
			return Bytes(output =>
			{
				output.Write((ushort)(0x3003 | (patch.Definition.Body.InitLocals ? 0x10 : 0) | (exceptions.Length == 0 ? 0 : 0x08)));
				output.Write(checked((ushort)maximum));
				output.Write(code.Length);
				output.Write(localToken);
				output.Write(code);
				if (exceptions.Length == 0) return;
				while (output.BaseStream.Position % 4 != 0) output.Write((byte)0);
				output.Write(exceptions);
			});
		}

		internal static bool CanGenerate(DynamicMethodDefinition patch)
		{
			// CoreCLR added exact runtime-handle custom modifiers (ELEMENT_TYPE_CMOD_INTERNAL) in .NET 10.
			// Older dynamic scopes cannot represent these modifiers without metadata from an assembly.
			if (Environment.Version.Major >= 10) return true;
			foreach (var local in patch.Definition.Body.Variables)
				if (HasModifiers(local.VariableType)) return false;
			foreach (var instruction in patch.Definition.Body.Instructions)
				if (instruction.Operand is CallSite signature && HasModifiers(signature)) return false;
			return true;
		}

		static bool HasModifiers(IMethodSignature signature)
		{
			if (HasModifiers(signature.ReturnType)) return true;
			foreach (var parameter in signature.Parameters) if (HasModifiers(parameter.ParameterType)) return true;
			return false;
		}

		static bool HasModifiers(TypeReference type)
		{
			if (type is IModifierType) return true;
			if (type is FunctionPointerType pointer) return HasModifiers((IMethodSignature)pointer);
			if (type is GenericInstanceType generic)
				foreach (var argument in generic.GenericArguments) if (HasModifiers(argument)) return true;
			return type is TypeSpecification specification && HasModifiers(specification.ElementType);
		}

		void Write()
		{
			var (code, locals, exceptions, maximum) = Encode();
			info.SetLocalSignature(locals);
			if (exceptions.Length != 0) info.SetExceptions(exceptions);
			info.SetCode(code, maximum);
		}

		(byte[] code, byte[] locals, byte[] exceptions, int maximum) Encode()
		{
			var body = definition.Body;
			// Layout once, using long branches so transpiler growth cannot overflow a short displacement.
			foreach (var instruction in body.Instructions)
				if (instruction.OpCode.OperandType == OperandType.ShortInlineBrTarget) instruction.OpCode = instruction.OpCode.ToLongOp();
			definition.RecalculateILOffsets();
			var code = Bytes(writer =>
			{
				foreach (var instruction in body.Instructions)
				{
					var opcode = instruction.OpCode;
					if (opcode.Size == 2) writer.Write(opcode.Op1);
					writer.Write(opcode.Op2);
					var operand = instruction.Operand;
					switch (opcode.OperandType)
					{
						case OperandType.InlineNone: break;
						case OperandType.InlineBrTarget: writer.Write(((Instruction)operand).Offset - instruction.Offset - instruction.GetSize()); break;
						case OperandType.InlineSwitch:
							var targets = (Instruction[])operand;
							writer.Write(targets.Length);
							foreach (var target in targets) writer.Write(target.Offset - instruction.Offset - instruction.GetSize());
							break;
						case OperandType.InlineVar: writer.Write(checked((ushort)((VariableDefinition)operand).Index)); break;
						case OperandType.ShortInlineVar: writer.Write(checked((byte)((VariableDefinition)operand).Index)); break;
						case OperandType.InlineArg: writer.Write(checked((ushort)ArgumentIndex(operand))); break;
						case OperandType.ShortInlineArg: writer.Write(checked((byte)ArgumentIndex(operand))); break;
						case OperandType.ShortInlineI: writer.Write(unchecked((byte)Convert.ToInt32(operand))); break;
						case OperandType.InlineI: writer.Write((int)operand); break;
						case OperandType.InlineI8: writer.Write((long)operand); break;
						case OperandType.ShortInlineR: writer.Write((float)operand); break;
						case OperandType.InlineR: writer.Write((double)operand); break;
						case OperandType.InlineString:
						case OperandType.InlineType:
						case OperandType.InlineField:
						case OperandType.InlineMethod:
						case OperandType.InlineTok:
						case OperandType.InlineSig: writer.Write(Token(operand, opcode.Code is CecilCode.Call or CecilCode.Callvirt)); break;
						default: throw new NotSupportedException($"Unsupported operand for {instruction}.");
					}
				}
			});
			var locals = Bytes(writer =>
			{
				writer.Write((byte)0x07); // LOCAL_SIG
				Compressed(writer, body.Variables.Count);
				foreach (var local in body.Variables) SignatureType(writer, local.VariableType);
			});
			var exceptions = body.HasExceptionHandlers ? Bytes(writer =>
				{
					// Fat EH section: exact Cecil ranges, including shared try regions and filter entry points.
					var size = checked(4 + 24 * body.ExceptionHandlers.Count);
					if (size > 0xffffff) throw new NotSupportedException("Exception table exceeds the CLI section size.");
					writer.Write((size << 8) | 0x41);
					foreach (var handler in body.ExceptionHandlers)
					{
						writer.Write((int)handler.HandlerType);
						writer.Write(handler.TryStart.Offset);
						writer.Write((handler.TryEnd?.Offset ?? code.Length) - handler.TryStart.Offset);
						writer.Write(handler.HandlerStart.Offset);
						writer.Write((handler.HandlerEnd?.Offset ?? code.Length) - handler.HandlerStart.Offset);
						writer.Write(handler.HandlerType == ExceptionHandlerType.Catch ? Token(handler.CatchType)
							: handler.HandlerType == ExceptionHandlerType.Filter ? handler.FilterStart.Offset : 0);
					}
				}) : [];
			return (code, locals, exceptions, MaximumStack(definition));
		}

		// An exported body runs as the target method itself. The runtime's own answer is correct there, and a host with access checks cannot call the private helper.
		static MethodBase InPlace(MethodBase method) => method == PatchTools.m_GetExecutingAssemblyReplacement ? PatchTools.m_GetExecutingAssembly : method;

		int ArgumentIndex(object operand) => ((ParameterDefinition)operand).Index + (definition.HasThis ? 1 : 0);

		int Token(object operand, bool forwarding = false)
		{
			if (tokens.TryGetValue((operand, forwarding), out var token)) return token;
			token = import is not null ? Import(operand switch
			{
				TypeReference type => genericMembers?.TryGetValue(type, out var runtimeType) is true ? runtimeType : type.ResolveReflection(),
				FieldReference field => genericMembers?.TryGetValue(field, out var runtimeField) is true ? runtimeField : FunctionPointerMetadata.ResolveField(field),
				MethodReference reference => reference == definition ? metadataSelf
					: genericMembers?.TryGetValue(reference, out var runtimeMethod) is true ? runtimeMethod : InPlace(FunctionPointerMetadata.ResolveMethod(reference)),
				CallSite signature => Bytes(writer => Signature(writer, signature)),
				string text => text,
				_ => throw new NotSupportedException($"Unsupported metadata token: {operand}.")
			}, forwarding) : operand switch
			{
				string text => info.GetTokenFor(text),
				TypeReference type => info.GetTokenFor(type.ResolveReflection().TypeHandle),
				FieldReference field => FieldToken(FunctionPointerMetadata.ResolveField(field)),
				MethodReference reference => MethodToken(reference == definition ? method : FunctionPointerMetadata.ResolveMethod(reference)),
				CallSite signature => info.GetTokenFor(Bytes(writer => Signature(writer, signature))),
				_ => throw new NotSupportedException($"Unsupported dynamic method token: {operand}.")
			};
			tokens.Add((operand, forwarding), token);
			return token;
		}

		// A host returns zero for a value it cannot import, such as a DynamicMethod in metadata that only binds by name.
		// A static method then imports through a stand-in in a generated assembly, shared by every body that needs it.
		// The stand-in is collectible. A module that cannot bind collectible assemblies refuses it and gets one that lives for the process.
		static readonly ConditionalWeakTable standIns = new();
		int Import(object value, bool forwarding = false)
		{
			var token = import(value);
			if (token != 0) return token;
			if (!forwarding && value is MethodBase)
				throw new NotSupportedException($"The installer cannot import the identity-bearing method reference {value}; a stand-in would change its identity.");
			if (forwarding && value is MethodInfo { ContainsGenericParameters: true } helper
				&& GeneratedAssemblyLoader.Permanent(helper) is { } permanent)
			{
				token = import(permanent);
				if (token != 0) return token;
				throw new NotSupportedException($"The installer cannot import generated generic helper {helper.FullDescription()} in either collectible or permanent form.");
			}
			if (forwarding && value is MethodInfo { IsStatic: true, ContainsGenericParameters: false } target)
			{
				token = import(standIns.GetValue(target, method => DynamicMethodProxy.Create(method)));
				if (token != 0) return token;
				token = import(DynamicMethodProxy.Permanent(target, publish));
				if (token != 0) return token;
				throw new NotSupportedException($"The installer imports neither {target.FullDescription()} nor a stand-in for it.");
			}
			throw new NotSupportedException($"The installer cannot import {(value is byte[] ? "a signature" : value)}.");
		}

		int MethodToken(MethodBase target) => target is DynamicMethod dynamicMethod ? info.GetTokenFor(dynamicMethod)
			: target.DeclaringType is null ? info.GetTokenFor(target.MethodHandle)
			: info.GetTokenFor(target.MethodHandle, target.DeclaringType.TypeHandle);
		int FieldToken(FieldInfo field) => field.DeclaringType is null ? info.GetTokenFor(field.FieldHandle)
			: info.GetTokenFor(field.FieldHandle, field.DeclaringType.TypeHandle);

		void Signature(BinaryWriter writer, IMethodSignature signature)
		{
			writer.Write((byte)((int)signature.CallingConvention | (signature.HasThis ? 0x20 : 0) | (signature.ExplicitThis ? 0x40 : 0)));
			Compressed(writer, signature.Parameters.Count);
			SignatureType(writer, signature.ReturnType);
			foreach (var parameter in signature.Parameters) SignatureType(writer, parameter.ParameterType);
		}

		void SignatureType(BinaryWriter writer, TypeReference type)
		{
			// MonoMod imports a reflection function pointer type as a nameless reference. A native int has the same size and GC tracking.
			if (type is not TypeSpecification && string.IsNullOrEmpty(type.Name)) type = definition.Module.TypeSystem.IntPtr;
			// Dynamic signatures use runtime type handles; metadata tokens here would resolve against the owner module.
			switch (type)
			{
				case IModifierType modifier:
					if (import is not null)
					{
						writer.Write((byte)(type is RequiredModifierType ? 0x1f : 0x20));
						MetadataTypeToken(writer, Token(modifier.ModifierType));
						SignatureType(writer, modifier.ElementType);
						return;
					}
					writer.Write((byte)0x22); // ELEMENT_TYPE_CMOD_INTERNAL
					writer.Write((byte)(type is RequiredModifierType ? 1 : 0));
					RuntimeTypeHandle(writer, modifier.ModifierType);
					SignatureType(writer, modifier.ElementType);
					return;
				case FunctionPointerType pointer:
					writer.Write((byte)0x1b);
					Signature(writer, pointer);
					return;
				case GenericInstanceType generic:
					writer.Write((byte)0x15);
					SignatureType(writer, generic.ElementType);
					Compressed(writer, generic.GenericArguments.Count);
					foreach (var argument in generic.GenericArguments) SignatureType(writer, argument);
					return;
				case ArrayType array:
					writer.Write((byte)(array.IsVector ? 0x1d : 0x14));
					SignatureType(writer, array.ElementType);
					if (array.IsVector) return;
					Compressed(writer, array.Rank);
					var sizes = 0;
					while (sizes < array.Rank && array.Dimensions[sizes].UpperBound.HasValue) sizes++;
					Compressed(writer, sizes);
					for (var i = 0; i < sizes; i++) Compressed(writer, array.Dimensions[i].UpperBound.Value - (array.Dimensions[i].LowerBound ?? 0) + 1);
					var bounds = 0;
					while (bounds < array.Rank && array.Dimensions[bounds].LowerBound.HasValue) bounds++;
					Compressed(writer, bounds);
					for (var i = 0; i < bounds; i++) CompressedSigned(writer, array.Dimensions[i].LowerBound.Value);
					return;
				case ByReferenceType or PointerType or PinnedType or SentinelType:
					writer.Write((byte)type.MetadataType);
					SignatureType(writer, ((TypeSpecification)type).ElementType);
					return;
				case GenericParameter parameter:
					if (import is not null)
					{
						writer.Write((byte)(parameter.Type == GenericParameterType.Method ? 0x1e : 0x13));
						Compressed(writer, parameter.Position);
						return;
					}
					throw new NotSupportedException($"An executable patch cannot contain the open signature type '{type}'.");
			}
			var kind = type.MetadataType;
			if (kind is >= MetadataType.Void and <= MetadataType.String or MetadataType.TypedByReference
				or MetadataType.IntPtr or MetadataType.UIntPtr or MetadataType.Object)
				writer.Write((byte)kind);
			else
			{
				if (import is not null)
				{
					writer.Write((byte)(type.IsValueType ? 0x11 : 0x12));
					MetadataTypeToken(writer, Token(type));
					return;
				}
				writer.Write((byte)0x21); // ELEMENT_TYPE_INTERNAL, as used by SignatureHelper for DynamicMethod.
				RuntimeTypeHandle(writer, type);
			}
		}

		static void MetadataTypeToken(BinaryWriter writer, int token) => Compressed(writer,
			checked(((token & 0xffffff) << 2) | ((token & unchecked((int)0xff000000)) switch
			{
				0x02000000 => 0,
				0x01000000 => 1,
				0x1b000000 => 2,
				_ => throw new NotSupportedException($"Token 0x{token:x8} is not a type token.")
			})));

		void RuntimeTypeHandle(BinaryWriter writer, TypeReference type)
		{
			// Retain the handle in the dynamic scope as well as encoding its address in the signature.
			_ = Token(type);
			var handle = type.ResolveReflection().TypeHandle.Value;
			writer.Write(IntPtr.Size == 8 ? BitConverter.GetBytes(handle.ToInt64()) : BitConverter.GetBytes(handle.ToInt32()));
		}

		static void Compressed(BinaryWriter writer, int value)
		{
			if ((uint)value <= 0x7f) writer.Write((byte)value);
			else if ((uint)value <= 0x3fff) { writer.Write((byte)((value >> 8) | 0x80)); writer.Write((byte)value); }
			else if ((uint)value <= 0x1fffffff)
			{
				writer.Write((byte)((value >> 24) | 0xc0)); writer.Write((byte)(value >> 16)); writer.Write((byte)(value >> 8)); writer.Write((byte)value);
			}
			else throw new NotSupportedException($"Signature integer {value} is outside the CLI encoding range.");
		}

		static void CompressedSigned(BinaryWriter writer, int value)
		{
			var sign = value < 0 ? 1 : 0;
			if (value is >= -64 and <= 63) writer.Write((byte)(((value & 0x3f) << 1) | sign));
			else if (value is >= -8192 and <= 8191)
			{
				var encoded = ((value & 0x1fff) << 1) | sign;
				writer.Write((byte)((encoded >> 8) | 0x80)); writer.Write((byte)encoded);
			}
			else if (value is >= -268435456 and <= 268435455)
			{
				var encoded = ((value & 0xfffffff) << 1) | sign;
				writer.Write((byte)((encoded >> 24) | 0xc0)); writer.Write((byte)(encoded >> 16)); writer.Write((byte)(encoded >> 8)); writer.Write((byte)encoded);
			}
			else throw new NotSupportedException($"Signature bound {value} is outside the CLI encoding range.");
		}

		internal static int MaximumStack(MethodDefinition definition)
		{
			var depths = new Dictionary<Instruction, int>();
			var pending = new Queue<Instruction>();
			var maximum = 0;
			// Without validation the runtime decides, and the deepest path sizes the stack.
			// A path without a loop adds at most one item per instruction. The limit stops a loop that keeps growing the stack.
			var validate = Harmony.ValidateStack;
			var native = RuntimeAsync.IsNative(definition);
			var returnsValue = native ? definition.ReturnType is GenericInstanceType : MethodBodyGenerator.ReturnsValue(definition.ReturnType);
			var returnDepth = returnsValue ? 1 : 0;
			var logicalResult = native && validate && definition.ReturnType is GenericInstanceType task ? task.GenericArguments[0].ResolveReflection() : null;
			var limit = definition.Body.Instructions.Count + 1;
			Enqueue(definition.Body.Instructions[0], 0);
			var handlers = definition.Body.ExceptionHandlers.Count == 0 ? null : new Dictionary<Instruction, List<ExceptionHandler>>();
			foreach (var handler in definition.Body.ExceptionHandlers)
			{
				if (!handlers.TryGetValue(handler.TryStart, out var group)) handlers.Add(handler.TryStart, group = []);
				group.Add(handler);
			}
			while (pending.Count != 0)
			{
				var instruction = pending.Dequeue();
				var depth = depths[instruction];
				// A handler is reachable only when its protected code is reachable. Do not validate unrelated dead code.
				if (handlers is not null && handlers.TryGetValue(instruction, out var group))
					foreach (var handler in group)
					{
						Enqueue(handler.HandlerStart, handler.HandlerType is ExceptionHandlerType.Catch or ExceptionHandlerType.Filter ? 1 : 0);
						if (handler.FilterStart is not null) Enqueue(handler.FilterStart, 1);
					}
				var opcode = instruction.OpCode;
				if (logicalResult is not null) RuntimeAsync.ValidateReturnValue(definition, instruction, logicalResult);
				if (native && validate && opcode.Code == CecilCode.Ret && depth != returnDepth)
					throw MethodBodyGenerator.StackError($"Runtime-async ret in {definition.FullName} requires {returnDepth} stack items, found {depth}.");
				maximum = Math.Max(maximum, depth);
				var pop = opcode.StackBehaviourPop == StackBehaviour.PopAll ? depth
					: opcode.StackBehaviourPop == StackBehaviour.Varpop ? VariablePop(instruction, returnDepth) : StackCount(opcode.StackBehaviourPop);
				var push = opcode.StackBehaviourPush == StackBehaviour.Varpush ? VariablePush(instruction) : StackCount(opcode.StackBehaviourPush);
				if (pop > depth)
				{
					if (validate) throw MethodBodyGenerator.StackError($"Stack underflow at {instruction} in {definition.FullName}. It pops {pop} items from a stack that holds {depth}.");
					pop = depth;
				}
				depth = depth - pop + push;
				maximum = Math.Max(maximum, depth);
				if (instruction.Operand is Instruction target) Enqueue(target, depth);
				else if (instruction.Operand is Instruction[] targets) foreach (var branch in targets) Enqueue(branch, depth);
				if (opcode.FlowControl is not (FlowControl.Branch or FlowControl.Return or FlowControl.Throw) && opcode.Code != CecilCode.Jmp)
					Enqueue(instruction.Next, depth);
			}
			return maximum;

			void Enqueue(Instruction instruction, int depth)
			{
				if (instruction is null) return;
				if (depths.TryGetValue(instruction, out var previous))
				{
					if (previous == depth) return;
					if (validate) throw MethodBodyGenerator.StackError($"Inconsistent stack depth at {instruction} in {definition.FullName}. It is reached with stack depth {previous} and with stack depth {depth}.");
					if (depth < previous || depth > limit) return;
				}
				depths[instruction] = depth;
				pending.Enqueue(instruction);
			}
		}

		static int VariablePop(Instruction instruction, int returnDepth)
		{
			if (instruction.OpCode.Code == CecilCode.Ret) return returnDepth;
			if (instruction.OpCode.Code == CecilCode.Jmp) return 0;
			if (instruction.Operand is DynamicMethodReference dynamicReference) return dynamicReference.DynamicMethod.GetParameters().Length;
			var signature = (IMethodSignature)instruction.Operand;
			return signature.Parameters.Count + (signature.HasThis && !signature.ExplicitThis && instruction.OpCode.Code != CecilCode.Newobj ? 1 : 0)
				+ (instruction.OpCode.Code == CecilCode.Calli ? 1 : 0);
		}

		static int VariablePush(Instruction instruction) => instruction.OpCode.Code == CecilCode.Newobj ? 1
			: instruction.Operand is DynamicMethodReference dynamicReference ? dynamicReference.DynamicMethod.ReturnType == typeof(void) ? 0 : 1
			: MethodBodyGenerator.ReturnsValue(((IMethodSignature)instruction.Operand).ReturnType) ? 1 : 0;

		static int StackCount(StackBehaviour behavior) => behavior switch
		{
			StackBehaviour.Pop0 or StackBehaviour.Push0 => 0,
			StackBehaviour.Pop1 or StackBehaviour.Popi or StackBehaviour.Popref or StackBehaviour.Push1 or StackBehaviour.Pushi
				or StackBehaviour.Pushi8 or StackBehaviour.Pushr4 or StackBehaviour.Pushr8 or StackBehaviour.Pushref => 1,
			StackBehaviour.Pop1_pop1 or StackBehaviour.Popi_pop1 or StackBehaviour.Popi_popi or StackBehaviour.Popi_popi8
				or StackBehaviour.Popi_popr4 or StackBehaviour.Popi_popr8 or StackBehaviour.Popref_pop1 or StackBehaviour.Popref_popi
				or StackBehaviour.Push1_push1 => 2,
			StackBehaviour.Popi_popi_popi or StackBehaviour.Popref_popi_popi or StackBehaviour.Popref_popi_popi8
				or StackBehaviour.Popref_popi_popr4 or StackBehaviour.Popref_popi_popr8 or StackBehaviour.Popref_popi_popref => 3,
			_ => throw new NotSupportedException($"Unsupported stack behavior {behavior}.")
		};

		static byte[] Bytes(Action<BinaryWriter> write)
		{
			using var stream = new MemoryStream();
			using var writer = new BinaryWriter(stream);
			write(writer);
			return stream.ToArray();
		}
	}
}
#endif
