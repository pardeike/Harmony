using Mono.Cecil;
using MonoMod.Utils;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace HarmonyLib
{
	/// <summary>
	/// A mutable representation of an inline signature, similar to Mono.Cecil's CallSite.
	/// It is the operand of a <c>calli</c> instruction and can be used by transpilers.
	/// A parameter or return entry is a <see cref="Type"/>, a nested <see cref="InlineSignature"/> or a <see cref="ModifierType"/>
	/// </summary>
	///
	public class InlineSignature : ICallSiteGenerator
	{
		/// <summary>True if the call takes an instance, see <see cref="System.Reflection.CallingConventions.HasThis"/></summary>
		/// <remarks>The instance is not listed in <see cref="Parameters"/>, unless <see cref="ExplicitThis"/> is set</remarks>
		///
		public bool HasThis { get; set; } = false;

		/// <summary>True if the first entry in <see cref="Parameters"/> describes the instance, see <see cref="System.Reflection.CallingConventions.ExplicitThis"/> (requires <see cref="HasThis"/>)</summary>
		///
		public bool ExplicitThis { get; set; } = false;

		/// <summary>The calling convention, see <see cref="System.Runtime.InteropServices.CallingConvention"/></summary>
		/// <remarks>For historical reasons, <see cref="CallingConvention.Winapi"/> means the default managed convention and not the default unmanaged one.
		/// The other named values mean their unmanaged conventions. Any other metadata convention is stored as its numeric value plus one.
		/// Keep this encoding when you emit an operand again. For a new unmanaged call, specify the actual convention, such as Cdecl or StdCall</remarks>
		///
		public CallingConvention CallingConvention { get; set; } = CallingConvention.Winapi;

		/// <summary>The list of all parameter types or function pointer signatures received by the call site</summary>
		///
		public List<object> Parameters { get; set; } = [];

		/// <summary>The return type or function pointer signature returned by the call site</summary>
		///
		public object ReturnType { get; set; } = typeof(void);

		/// <summary>The number of stack values that <c>calli</c> consumes (including the function pointer and an implicit instance)</summary>
		/// <remarks>An explicit instance is counted once because it is part of <see cref="Parameters"/></remarks>
		///
		public int PopCount => Parameters.Count + (HasThis && !ExplicitThis ? 1 : 0) + 1;

		/// <summary>The number of stack values that <c>calli</c> produces (zero for <see cref="void"/>, otherwise one)</summary>
		/// <remarks>Modifiers do not change the count. A returned function pointer counts as one value, whatever its signature is</remarks>
		///
		public int PushCount
		{
			get
			{
				var type = ReturnType;
				while (type is ModifierType modifier) type = modifier.Type;
				return type is Type returnType && returnType == typeof(void) ? 0 : 1;
			}
		}

		/// <summary>Returns a string representation of the inline signature</summary>
		/// <returns>A string representation of the inline signature</returns>
		///
		public override string ToString() => $"{(ReturnType is Type rt ? rt.FullDescription() : ReturnType?.ToString())} ({Parameters.Join(p => p is Type pt ? pt.FullDescription() : p?.ToString())})";

		internal static TypeReference GetTypeReference(ModuleDefinition module, object param)
		{
			return param switch
			{
				Type paramType => module.ImportReference(paramType),
				InlineSignature paramSig => paramSig.ToFunctionPointer(module),
				ModifierType paramMod => paramMod.ToTypeReference(module),
				_ => throw new NotSupportedException($"Unsupported inline signature parameter type: {param} ({param?.GetType().FullDescription()})"),
			};
		}

		CallSite ICallSiteGenerator.ToCallSite(ModuleDefinition module)
		{
			var callsite = new CallSite(GetTypeReference(module, ReturnType))
			{
				HasThis = HasThis,
				ExplicitThis = ExplicitThis,
				CallingConvention = (MethodCallingConvention)CallingConvention - 1
			};

			foreach (var param in Parameters)
				callsite.Parameters.Add(new ParameterDefinition(GetTypeReference(module, param)));

			return callsite;
		}

		private FunctionPointerType ToFunctionPointer(ModuleDefinition module)
		{
			var fptr = new FunctionPointerType()
			{
				ReturnType = GetTypeReference(module, ReturnType),
				HasThis = HasThis,
				ExplicitThis = ExplicitThis,
				CallingConvention = (MethodCallingConvention)CallingConvention - 1
			};

			foreach (var param in Parameters)
				fptr.Parameters.Add(new ParameterDefinition(GetTypeReference(module, param)));

			return fptr;
		}

		/// <summary>
		/// A mutable representation of a parameter type with an attached type modifier,
		/// similar to Mono.Cecil's OptionalModifierType / RequiredModifierType and C#'s modopt / modreq
		/// </summary>
		/// 
		public class ModifierType
		{
			/// <summary>Whether this is a modopt (optional modifier type) or a modreq (required modifier type)</summary>
			///
			public bool IsOptional;

			/// <summary>The modifier type attached to the parameter type</summary>
			///
			public Type Modifier;

			/// <summary>The modified parameter type</summary>
			///
			public object Type;

			/// <summary>Returns a string representation of the modifier type</summary>
			/// <returns>A string representation of the modifier type</returns>
			///
			public override string ToString() => $"{(Type is Type rt ? rt.FullDescription() : Type?.ToString())} mod{(IsOptional ? "opt" : "req")}({Modifier?.FullDescription()})";

			internal TypeReference ToTypeReference(ModuleDefinition module)
			{
				if (IsOptional)
					return new OptionalModifierType(module.ImportReference(Modifier), GetTypeReference(module, Type));

				return new RequiredModifierType(module.ImportReference(Modifier), GetTypeReference(module, Type));
			}
		}
	}
}
