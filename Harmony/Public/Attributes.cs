using System;
using System.Collections.Generic;

namespace HarmonyLib
{
	/// <summary>Specifies the type of method</summary>
	///
	public enum MethodType
	{
		/// <summary>This is a normal method</summary>
		Normal = 0,
		/// <summary>This is a getter</summary>
		Getter = 1,
		/// <summary>This is a setter</summary>
		Setter = 2,
		/// <summary>This is a constructor</summary>
		Constructor = 3,
		/// <summary>This is a static constructor</summary>
		StaticConstructor = 4,
		/// <summary>This targets the MoveNext method of the enumerator result, that actually contains the method's implementation</summary>
		Enumerator = 5,
#if NET45_OR_GREATER || NETSTANDARD || NETCOREAPP
		/// <summary>This targets the MoveNext method of the async state machine, that actually contains the method's implementation</summary>
		/// <remarks>A .NET runtime-async method has no generated MoveNext, so patch its declared method directly. Not available in the net35 build</remarks>
		Async = 6,
#endif
		/// <summary>Finalize</summary>
		Finalizer = 7,
		/// <summary>This is a add event method</summary>
		EventAdd = 8,
		/// <summary>This is a remove event method</summary>
		EventRemove = 9,
		/// <summary>This is a op_Implicit</summary>
		OperatorImplicit = 10,
		/// <summary>This is a op_Explicit</summary>
		OperatorExplicit = 11,
		/// <summary>This is a op_UnaryPlus</summary>
		OperatorUnaryPlus = 12,
		/// <summary>This is a op_UnaryNegation</summary>
		OperatorUnaryNegation = 13,
		/// <summary>This is a op_LogicalNot</summary>
		OperatorLogicalNot = 14,
		/// <summary>This is a op_OnesComplement</summary>
		OperatorOnesComplement = 15,
		/// <summary>This is a op_Increment</summary>
		OperatorIncrement = 16,
		/// <summary>This is a op_Decrement</summary>
		OperatorDecrement = 17,
		/// <summary>This is a op_True</summary>
		OperatorTrue = 18,
		/// <summary>This is a op_False</summary>
		OperatorFalse = 19,
		/// <summary>This is a op_Addition</summary>
		OperatorAddition = 20,
		/// <summary>This is a op_Subtraction</summary>
		OperatorSubtraction = 21,
		/// <summary>This is a op_Multiply</summary>
		OperatorMultiply = 22,
		/// <summary>This is a op_Division</summary>
		OperatorDivision = 23,
		/// <summary>This is a op_Modulus</summary>
		OperatorModulus = 24,
		/// <summary>This is a op_BitwiseAnd</summary>
		OperatorBitwiseAnd = 25,
		/// <summary>This is a op_BitwiseOr</summary>
		OperatorBitwiseOr = 26,
		/// <summary>This is a op_ExclusiveOr</summary>
		OperatorExclusiveOr = 27,
		/// <summary>This is a op_LeftShift</summary>
		OperatorLeftShift = 28,
		/// <summary>This is a op_RightShift</summary>
		OperatorRightShift = 29,
		/// <summary>This is a op_Equality</summary>
		OperatorEquality = 30,
		/// <summary>This is a op_Inequality</summary>
		OperatorInequality = 31,
		/// <summary>This is a op_GreaterThan</summary>
		OperatorGreaterThan = 32,
		/// <summary>This is a op_LessThan</summary>
		OperatorLessThan = 33,
		/// <summary>This is a op_GreaterThanOrEqual</summary>
		OperatorGreaterThanOrEqual = 34,
		/// <summary>This is a op_LessThanOrEqual</summary>
		OperatorLessThanOrEqual = 35,
		/// <summary>This is a op_Comma, which C++/CLI emits and C# cannot declare</summary>
		OperatorComma = 36,
		/// <summary>This is a op_UnsignedRightShift</summary>
		OperatorUnsignedRightShift = 37,
		/// <summary>This is a op_CheckedExplicit</summary>
		OperatorCheckedExplicit = 38,
		/// <summary>This is a op_CheckedUnaryNegation</summary>
		OperatorCheckedUnaryNegation = 39,
		/// <summary>This is a op_CheckedIncrement</summary>
		OperatorCheckedIncrement = 40,
		/// <summary>This is a op_CheckedDecrement</summary>
		OperatorCheckedDecrement = 41,
		/// <summary>This is a op_CheckedAddition</summary>
		OperatorCheckedAddition = 42,
		/// <summary>This is a op_CheckedSubtraction</summary>
		OperatorCheckedSubtraction = 43,
		/// <summary>This is a op_CheckedMultiply</summary>
		OperatorCheckedMultiply = 44,
		/// <summary>This is a op_CheckedDivision</summary>
		OperatorCheckedDivision = 45,
		/// <summary>This is a op_AdditionAssignment</summary>
		OperatorAdditionAssignment = 46,
		/// <summary>This is a op_SubtractionAssignment</summary>
		OperatorSubtractionAssignment = 47,
		/// <summary>This is a op_MultiplicationAssignment</summary>
		OperatorMultiplicationAssignment = 48,
		/// <summary>This is a op_DivisionAssignment</summary>
		OperatorDivisionAssignment = 49,
		/// <summary>This is a op_ModulusAssignment</summary>
		OperatorModulusAssignment = 50,
		/// <summary>This is a op_BitwiseAndAssignment</summary>
		OperatorBitwiseAndAssignment = 51,
		/// <summary>This is a op_BitwiseOrAssignment</summary>
		OperatorBitwiseOrAssignment = 52,
		/// <summary>This is a op_ExclusiveOrAssignment</summary>
		OperatorExclusiveOrAssignment = 53,
		/// <summary>This is a op_LeftShiftAssignment</summary>
		OperatorLeftShiftAssignment = 54,
		/// <summary>This is a op_RightShiftAssignment</summary>
		OperatorRightShiftAssignment = 55,
		/// <summary>This is a op_UnsignedRightShiftAssignment</summary>
		OperatorUnsignedRightShiftAssignment = 56,
		/// <summary>This is a op_IncrementAssignment</summary>
		OperatorIncrementAssignment = 57,
		/// <summary>This is a op_DecrementAssignment</summary>
		OperatorDecrementAssignment = 58,
		/// <summary>This is a op_CheckedAdditionAssignment</summary>
		OperatorCheckedAdditionAssignment = 59,
		/// <summary>This is a op_CheckedSubtractionAssignment</summary>
		OperatorCheckedSubtractionAssignment = 60,
		/// <summary>This is a op_CheckedMultiplicationAssignment</summary>
		OperatorCheckedMultiplicationAssignment = 61,
		/// <summary>This is a op_CheckedDivisionAssignment</summary>
		OperatorCheckedDivisionAssignment = 62,
		/// <summary>This is a op_CheckedIncrementAssignment</summary>
		OperatorCheckedIncrementAssignment = 63,
		/// <summary>This is a op_CheckedDecrementAssignment</summary>
		OperatorCheckedDecrementAssignment = 64
	}

	/// <summary>Specifies the type of argument</summary>
	///
	public enum ArgumentType
	{
		/// <summary>This is a normal argument</summary>
		Normal,
		/// <summary>This is a reference argument (ref)</summary>
		Ref,
		/// <summary>This is an out argument (out)</summary>
		Out,
		/// <summary>This is a pointer argument (&amp;)</summary>
		Pointer
	}

	/// <summary>Specifies how Harmony resolves an argument name</summary>
	///
	public enum ArgumentMode
	{
		/// <summary>Use Harmony's default argument name handling</summary>
		Default = 0,
		/// <summary>Match an original method argument by its exact name</summary>
		Original = 1,
		/// <summary>Match a variable that the compiler moved into a generated field, by its exact name (Infix only)</summary>
		/// <remarks>The name is case-sensitive. Harmony searches the generated instance or the closure arguments of the inner call.
		/// Add <see cref="HarmonyOuter"/> for a variable of the outer generated body. A variable that the compiler optimized away cannot be found</remarks>
		Captured = 2,
		/// <summary>Use a named value of your own that survives an await or an iterator yield (Infix only)</summary>
		/// <remarks>Needs <see cref="HarmonyOuter"/> on the same parameter. The value belongs to the declaring type of the patch method and to the name.
		/// It starts at default and lives for one async call or one enumeration. In an ordinary method it lives for one call.
		/// The value must be storable on the managed heap. When the method completes, Harmony releases its reference but does not dispose your object.
		/// On the CLR 2.0 runtime of .NET 3.5, a stored value that refers back to its enumerator keeps both alive.
		/// Complete or dispose that enumerator, or remove the persistent patch</remarks>
		Persistent = 3
	}

	/// <summary>Specifies the method body in which an Infix searches for its target</summary>
	///
	public enum InfixOuterBody
	{
		/// <summary>Search the method that you specified</summary>
		Declared = 0,
		/// <summary>Search the generated MoveNext method if Harmony recognizes the method as an iterator or async state machine, otherwise the method that you specified</summary>
		Auto = 1
	}

	/// <summary>Specifies the type of patch</summary>
	///
	public enum HarmonyPatchType
	{
		/// <summary>Any patch</summary>
		All,
		/// <summary>A prefix patch</summary>
		Prefix,
		/// <summary>A postfix patch</summary>
		Postfix,
		/// <summary>A transpiler</summary>
		Transpiler,
		/// <summary>A finalizer</summary>
		Finalizer,
		/// <summary>A reverse patch</summary>
		ReversePatch,
		/// <summary>An inner prefix patch</summary>
		InnerPrefix,
		/// <summary>An inner postfix patch</summary>
		InnerPostfix,
		/// <summary>An inner finalizer patch</summary>
		InnerFinalizer,
	}

	/// <summary>Specifies the type of reverse patch</summary>
	///
	public enum HarmonyReversePatchType
	{
		/// <summary>Use the unmodified original method (directly from IL)</summary>
		Original,
		/// <summary>Use the original with the transpilers that are on it right now but without later ones</summary>
		Snapshot
	}

	/// <summary>Specifies the type of method call dispatching mechanics</summary>
	///
	public enum MethodDispatchType
	{
		/// <summary>Call the method using dynamic dispatching if method is virtual (including overriden)</summary>
		/// <remarks>
		/// <para>
		/// This is the built-in form of late binding (a.k.a. dynamic binding) and is the default dispatching mechanic in C#.
		/// This directly corresponds with the <see cref="System.Reflection.Emit.OpCodes.Callvirt"/> instruction.
		/// </para>
		/// <para>
		/// For virtual (including overriden) methods, the instance type's most-derived/overriden implementation of the method is called.
		/// For non-virtual (including static) methods, same behavior as <see cref="Call"/>: the exact specified method implementation is called.
		/// </para>
		/// <para>
		/// Note: This is not a fully dynamic dispatch, since non-virtual (including static) methods are still called non-virtually.
		/// A fully dynamic dispatch in C# involves using
		/// the <see href="https://docs.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/reference-types#the-dynamic-type"><c>dynamic</c> type</see>
		/// (actually a fully dynamic binding, since even the name and overload resolution happens at runtime), which <see cref="MethodDispatchType"/> does not support.
		/// </para>
		/// </remarks>
		VirtualCall,
		/// <summary>Call the method using static dispatching, regardless of whether method is virtual (including overriden) or non-virtual (including static)</summary>
		/// <remarks>
		/// <para>
		/// a.k.a. non-virtual dispatching, early binding, or static binding.
		/// This directly corresponds with the <see cref="System.Reflection.Emit.OpCodes.Call"/> instruction.
		/// </para>
		/// <para>
		/// For both virtual (including overriden) and non-virtual (including static) methods, the exact specified method implementation is called, without virtual/override mechanics.
		/// </para>
		/// </remarks>
		Call
	}

	/// <summary>The base class for all Harmony annotations (not meant to be used directly)</summary>
	///
	public class HarmonyAttribute : Attribute
	{
		/// <summary>The common information for all attributes</summary>
		public HarmonyMethod info = new();
	}

	/// <summary>Annotation to define the operation inside the outer method that an inner prefix, postfix or finalizer patches</summary>
	///
	[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
	public sealed class HarmonyInfix : HarmonyAttribute
	{
		internal readonly Type innerDeclaringType;
		internal readonly string innerTypeName;
		internal string innerName;
		internal readonly Type[] innerArguments;
		internal readonly ArgumentType[] innerVariations;
		internal InnerTargetKind innerTargetKind;
		internal string innerMemberName;
		internal readonly object innerConstant;
		internal readonly string bodyInnerName;
		internal readonly string bodyInnerMemberName;
		internal readonly InnerTargetKind bodyInnerTargetKind;

		/// <summary>Which matches (1-based) to patch, negative numbers are counting from the end, empty array means all matches</summary>
		/// <remarks>Harmony counts the matches after all transpilers and before any Infix adds its code. Zero, null and a position without a match are invalid, and there must be at least one match.
		/// Harmony copies the positions when you patch, so a later change to the array does not affect applied patches</remarks>
		///
		public int[] Positions { get; set; } = [];

		/// <summary>The method body in which Harmony searches for the target, see <see cref="InfixOuterBody"/></summary>
		/// <remarks><see cref="InfixOuterBody.Auto"/> changes nothing for an ordinary method. It selects one body only, without its lambdas, local functions or other helper methods.
		/// If you need that body for <see cref="Harmony.GetPatchInfo"/> or for unpatching, get it with <see cref="AccessTools.StateMachineMoveNext"/></remarks>
		///
		public InfixOuterBody OuterBody
		{
			get => info.infixOuterBody ?? InfixOuterBody.Declared;
			set
			{
				if (value is not InfixOuterBody.Declared and not InfixOuterBody.Auto) throw new ArgumentOutOfRangeException(nameof(value));
				info.infixOuterBody = value;
				// Method-only readers require innerName; operation readers require a recognized kind.
				// Neither may silently install an Auto declaration against the factory method.
				innerName = value == InfixOuterBody.Auto ? null : bodyInnerName;
				innerMemberName = value == InfixOuterBody.Auto ? null : bodyInnerMemberName;
				innerTargetKind = value == InfixOuterBody.Auto ? (InnerTargetKind)int.MinValue : bodyInnerTargetKind;
			}
		}

		/// <summary>An annotation that specifies the calls to a method to patch (the name must be unambiguous)</summary>
		/// <param name="declaringType">The declaring class/type of the called method</param>
		/// <param name="methodName">The name of the called method</param>
		///
		public HarmonyInfix(Type declaringType, string methodName) : this(declaringType, methodName, (Type[])null, null) { }

		/// <summary>An annotation that specifies the calls to a method to patch</summary>
		/// <param name="declaringType">The declaring class/type of the called method</param>
		/// <param name="methodName">The name of the called method</param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		///
		public HarmonyInfix(Type declaringType, string methodName, params Type[] argumentTypes) : this(declaringType, methodName, argumentTypes, null) { }

		/// <summary>An annotation that specifies the calls to a method to patch</summary>
		/// <param name="declaringType">The declaring class/type of the called method</param>
		/// <param name="methodName">The name of the called method</param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		/// <param name="argumentVariations">Array of <see cref="ArgumentType"/>, one for each argument type (for ref, out and pointer arguments)</param>
		///
		public HarmonyInfix(Type declaringType, string methodName, Type[] argumentTypes, ArgumentType[] argumentVariations)
		{
			info.methodType = (MethodType)int.MinValue;
			innerDeclaringType = declaringType;
			innerName = bodyInnerName = methodName;
			innerArguments = argumentTypes;
			innerVariations = argumentVariations;
		}

		/// <summary>An annotation that specifies a method call, a property access or a field access to patch</summary>
		/// <param name="declaringType">The declaring class/type of the member</param>
		/// <param name="memberName">The name of the method, property or field</param>
		/// <param name="kind">The <see cref="InnerTargetKind"/>: Method, Getter, Setter, FieldRead or FieldWrite</param>
		/// <param name="argumentTypes">The argument types of the method or the index types of the property (without the value of a setter). Leave empty for a field</param>
		///
		public HarmonyInfix(Type declaringType, string memberName, InnerTargetKind kind, params Type[] argumentTypes)
		{
			info.methodType = (MethodType)int.MinValue;
			innerDeclaringType = declaringType;
			innerMemberName = bodyInnerMemberName = memberName;
			innerTargetKind = bodyInnerTargetKind = kind;
			innerArguments = argumentTypes;
			// V3 readers require innerName, so they reject generalized declarations before selecting a method of the wrong kind.
		}

		/// <summary>An annotation that specifies an object construction (newobj with an instance constructor) to patch</summary>
		/// <param name="declaringType">The class/type that gets constructed</param>
		/// <param name="kind">The <see cref="InnerTargetKind"/>: Constructor</param>
		/// <param name="argumentTypes">The argument types of the constructor</param>
		///
		public HarmonyInfix(Type declaringType, InnerTargetKind kind, params Type[] argumentTypes)
			: this(declaringType, null, kind, argumentTypes) { }

		/// <summary>Specifies a call by the full name of the declaring type and an unambiguous method name</summary>
		/// <param name="typeName">The full type name, including the namespace</param>
		/// <param name="methodName">The name of the called method</param>
		///
		public HarmonyInfix(string typeName, string methodName) : this(typeName, methodName, (Type[])null, null) { }

		/// <summary>Specifies a call by the full name of the declaring type and the method signature</summary>
		/// <param name="typeName">The full type name, including the namespace</param>
		/// <param name="methodName">The name of the called method</param>
		/// <param name="argumentTypes">The argument types of the overload</param>
		///
		public HarmonyInfix(string typeName, string methodName, params Type[] argumentTypes) : this(typeName, methodName, argumentTypes, null) { }

		/// <summary>Specifies a call by type name with ref, out or pointer arguments</summary>
		/// <param name="typeName">The full type name, including the namespace</param>
		/// <param name="methodName">The name of the called method</param>
		/// <param name="argumentTypes">The argument types of the overload</param>
		/// <param name="argumentVariations">One <see cref="ArgumentType"/> per argument</param>
		///
		public HarmonyInfix(string typeName, string methodName, Type[] argumentTypes, ArgumentType[] argumentVariations)
			: this((Type)null, methodName, argumentTypes, argumentVariations) => innerTypeName = typeName;

		/// <summary>Specifies a method call or access to a property or field by type name</summary>
		/// <param name="typeName">The full type name, including the namespace</param>
		/// <param name="memberName">The name of the method, property or field</param>
		/// <param name="kind">The operation to patch</param>
		/// <param name="argumentTypes">The method arguments or index types. Leave empty for a field</param>
		///
		public HarmonyInfix(string typeName, string memberName, InnerTargetKind kind, params Type[] argumentTypes)
			: this((Type)null, memberName, kind, argumentTypes) => innerTypeName = typeName;

		/// <summary>Specifies an object construction by type name</summary>
		/// <param name="typeName">The full type name, including the namespace</param>
		/// <param name="kind">Use <see cref="InnerTargetKind.Constructor"/></param>
		/// <param name="argumentTypes">The argument types of the constructor</param>
		///
		public HarmonyInfix(string typeName, InnerTargetKind kind, params Type[] argumentTypes)
			: this(typeName, null, kind, argumentTypes) { }

		/// <summary>An annotation that specifies a literal to patch (a non-null string, int, long, float or double)</summary>
		/// <param name="constant">The exact value of the literal. Its CLR type decides which kind of IL literal Harmony searches for</param>
		///
		public HarmonyInfix(object constant)
		{
			info.methodType = (MethodType)int.MinValue;
			innerTargetKind = bodyInnerTargetKind = InnerTargetKind.Constant;
			innerConstant = constant;
		}
	}

	/// <summary>Annotation to make an injection of an inner patch method refer to the outer method instead of the inner operation</summary>
	///
	[AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = true)]
	public sealed class HarmonyOuter : Attribute { }

	/// <summary>Annotation to allow Harmony to copy the body of an inner patch method into the patched method (a body that cannot be inlined keeps its normal call)</summary>
	///
	[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
	public sealed class HarmonyInline : Attribute
	{
		/// <summary>True if Harmony may inline the body of the inner patch method</summary>
		///
		public bool Enabled { get; }

		/// <summary>An annotation that allows or forbids the inlining of an inner patch method</summary>
		/// <param name="enabled">True allows inlining, false keeps the normal call</param>
		///
		public HarmonyInline(bool enabled = true) => Enabled = enabled;
	}

	/// <summary>Annotation to define a category for use with PatchCategory</summary>
	///
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
	public class HarmonyPatchCategory : HarmonyAttribute
	{
		/// <summary>Annotation specifying the category</summary>
		/// <param name="category">Name of patch category</param>
		///
		public HarmonyPatchCategory(string category) => info.category = category;
	}

	/// <summary>Annotation to define your Harmony patch methods</summary>
	///
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Delegate | AttributeTargets.Method, AllowMultiple = true)]
	public class HarmonyPatch : HarmonyAttribute
	{
		/// <summary>An empty annotation can be used together with TargetMethod(s)</summary>
		///
		public HarmonyPatch()
		{
		}

		/// <summary>An annotation that specifies a class to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		///
		public HarmonyPatch(Type declaringType) => info.declaringType = declaringType;

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="argumentTypes">The argument types of the method or constructor to patch</param>
		///
		public HarmonyPatch(Type declaringType, Type[] argumentTypes)
		{
			info.declaringType = declaringType;
			info.argumentTypes = argumentTypes;
		}

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		///
		public HarmonyPatch(Type declaringType, string methodName)
		{
			info.declaringType = declaringType;
			info.methodName = methodName;
		}

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		///
		public HarmonyPatch(Type declaringType, string methodName, params Type[] argumentTypes)
		{
			info.declaringType = declaringType;
			info.methodName = methodName;
			info.argumentTypes = argumentTypes;
		}

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		/// <param name="argumentVariations">Array of <see cref="ArgumentType"/></param>
		///
		public HarmonyPatch(Type declaringType, string methodName, Type[] argumentTypes, ArgumentType[] argumentVariations)
		{
			info.declaringType = declaringType;
			info.methodName = methodName;
			ParseSpecialArguments(argumentTypes, argumentVariations);
		}

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodType">The <see cref="MethodType"/></param>
		///
		public HarmonyPatch(Type declaringType, MethodType methodType)
		{
			info.declaringType = declaringType;
			info.methodType = methodType;
		}

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodType">The <see cref="MethodType"/></param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		///
		public HarmonyPatch(Type declaringType, MethodType methodType, params Type[] argumentTypes)
		{
			info.declaringType = declaringType;
			info.methodType = methodType;
			info.argumentTypes = argumentTypes;
		}

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodType">The <see cref="MethodType"/></param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		/// <param name="argumentVariations">Array of <see cref="ArgumentType"/></param>
		///
		public HarmonyPatch(Type declaringType, MethodType methodType, Type[] argumentTypes, ArgumentType[] argumentVariations)
		{
			info.declaringType = declaringType;
			info.methodType = methodType;
			ParseSpecialArguments(argumentTypes, argumentVariations);
		}

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		/// <param name="methodType">The <see cref="MethodType"/></param>
		///
		public HarmonyPatch(Type declaringType, string methodName, MethodType methodType)
		{
			info.declaringType = declaringType;
			info.methodName = methodName;
			info.methodType = methodType;
		}

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		///
		public HarmonyPatch(string methodName) => info.methodName = methodName;

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		///
		public HarmonyPatch(string methodName, params Type[] argumentTypes)
		{
			info.methodName = methodName;
			info.argumentTypes = argumentTypes;
		}

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		/// <param name="argumentVariations">An array of <see cref="ArgumentType"/></param>
		///
		public HarmonyPatch(string methodName, Type[] argumentTypes, ArgumentType[] argumentVariations)
		{
			info.methodName = methodName;
			ParseSpecialArguments(argumentTypes, argumentVariations);
		}

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		/// <param name="methodType">The <see cref="MethodType"/></param>
		///
		public HarmonyPatch(string methodName, MethodType methodType)
		{
			info.methodName = methodName;
			info.methodType = methodType;
		}

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="methodType">The <see cref="MethodType"/></param>
		///
		public HarmonyPatch(MethodType methodType) => info.methodType = methodType;

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="methodType">The <see cref="MethodType"/></param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		///
		public HarmonyPatch(MethodType methodType, params Type[] argumentTypes)
		{
			info.methodType = methodType;
			info.argumentTypes = argumentTypes;
		}

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="methodType">The <see cref="MethodType"/></param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		/// <param name="argumentVariations">An array of <see cref="ArgumentType"/></param>
		///
		public HarmonyPatch(MethodType methodType, Type[] argumentTypes, ArgumentType[] argumentVariations)
		{
			info.methodType = methodType;
			ParseSpecialArguments(argumentTypes, argumentVariations);
		}

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		///
		public HarmonyPatch(Type[] argumentTypes) => info.argumentTypes = argumentTypes;

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		/// <param name="argumentVariations">An array of <see cref="ArgumentType"/></param>
		///
		public HarmonyPatch(Type[] argumentTypes, ArgumentType[] argumentVariations) => ParseSpecialArguments(argumentTypes, argumentVariations);

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="typeName">The full name of the declaring class/type</param>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		/// <param name="methodType">The <see cref="MethodType"/></param>
		///
		public HarmonyPatch(string typeName, string methodName, MethodType methodType = MethodType.Normal)
		{
			info.declaringType = AccessTools.TypeByName(typeName);
			info.methodName = methodName;
			info.methodType = methodType;
		}

		void ParseSpecialArguments(Type[] argumentTypes, ArgumentType[] argumentVariations)
		{
			if (argumentVariations is null || argumentVariations.Length == 0)
			{
				info.argumentTypes = argumentTypes;
				return;
			}

			if (argumentTypes.Length < argumentVariations.Length)
				throw new ArgumentException("argumentVariations contains more elements than argumentTypes", nameof(argumentVariations));

			var types = new List<Type>();
			for (var i = 0; i < argumentTypes.Length; i++)
			{
				var type = argumentTypes[i];
				switch (argumentVariations[i])
				{
					case ArgumentType.Normal:
						break;
					case ArgumentType.Ref:
					case ArgumentType.Out:
						type = type.MakeByRefType();
						break;
					case ArgumentType.Pointer:
						type = type.MakePointerType();
						break;
				}
				types.Add(type);
			}
			info.argumentTypes = [.. types];
		}
	}

	/// <summary>Annotation to define the original method for delegate injection</summary>
	///
	[AttributeUsage(AttributeTargets.Delegate, AllowMultiple = true)]
	public class HarmonyDelegate : HarmonyPatch
	{
		/// <summary>An annotation that specifies a class to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		///
		public HarmonyDelegate(Type declaringType)
			: base(declaringType) { }

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="argumentTypes">The argument types of the method or constructor to patch</param>
		///
		public HarmonyDelegate(Type declaringType, Type[] argumentTypes)
			: base(declaringType, argumentTypes) { }

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		///
		public HarmonyDelegate(Type declaringType, string methodName)
			: base(declaringType, methodName) { }

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		///
		public HarmonyDelegate(Type declaringType, string methodName, params Type[] argumentTypes)
			: base(declaringType, methodName, argumentTypes) { }

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		/// <param name="argumentVariations">Array of <see cref="ArgumentType"/></param>
		///
		public HarmonyDelegate(Type declaringType, string methodName, Type[] argumentTypes, ArgumentType[] argumentVariations)
			: base(declaringType, methodName, argumentTypes, argumentVariations) { }

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodDispatchType">The <see cref="MethodDispatchType"/></param>
		///
		public HarmonyDelegate(Type declaringType, MethodDispatchType methodDispatchType)
			: base(declaringType, MethodType.Normal) => info.nonVirtualDelegate = methodDispatchType == MethodDispatchType.Call;

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodDispatchType">The <see cref="MethodDispatchType"/></param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		///
		public HarmonyDelegate(Type declaringType, MethodDispatchType methodDispatchType, params Type[] argumentTypes)
			: base(declaringType, MethodType.Normal, argumentTypes) => info.nonVirtualDelegate = methodDispatchType == MethodDispatchType.Call;

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodDispatchType">The <see cref="MethodDispatchType"/></param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		/// <param name="argumentVariations">Array of <see cref="ArgumentType"/></param>
		///
		public HarmonyDelegate(Type declaringType, MethodDispatchType methodDispatchType, Type[] argumentTypes, ArgumentType[] argumentVariations)
			: base(declaringType, MethodType.Normal, argumentTypes, argumentVariations) => info.nonVirtualDelegate = methodDispatchType == MethodDispatchType.Call;

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="declaringType">The declaring class/type</param>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		/// <param name="methodDispatchType">The <see cref="MethodDispatchType"/></param>
		///
		public HarmonyDelegate(Type declaringType, string methodName, MethodDispatchType methodDispatchType)
			: base(declaringType, methodName, MethodType.Normal) => info.nonVirtualDelegate = methodDispatchType == MethodDispatchType.Call;

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		///
		public HarmonyDelegate(string methodName)
			: base(methodName) { }

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		///
		public HarmonyDelegate(string methodName, params Type[] argumentTypes)
			: base(methodName, argumentTypes) { }

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		/// <param name="argumentVariations">An array of <see cref="ArgumentType"/></param>
		///
		public HarmonyDelegate(string methodName, Type[] argumentTypes, ArgumentType[] argumentVariations)
			: base(methodName, argumentTypes, argumentVariations) { }

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="methodName">The name of the method, property or constructor to patch</param>
		/// <param name="methodDispatchType">The <see cref="MethodDispatchType"/></param>
		///
		public HarmonyDelegate(string methodName, MethodDispatchType methodDispatchType)
			: base(methodName, MethodType.Normal) => info.nonVirtualDelegate = methodDispatchType == MethodDispatchType.Call;

		/// <summary>An annotation that specifies call dispatching mechanics for the delegate</summary>
		/// <param name="methodDispatchType">The <see cref="MethodDispatchType"/></param>
		///
		public HarmonyDelegate(MethodDispatchType methodDispatchType) => info.nonVirtualDelegate = methodDispatchType == MethodDispatchType.Call;

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="methodDispatchType">The <see cref="MethodDispatchType"/></param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		///
		public HarmonyDelegate(MethodDispatchType methodDispatchType, params Type[] argumentTypes)
			: base(MethodType.Normal, argumentTypes) => info.nonVirtualDelegate = methodDispatchType == MethodDispatchType.Call;

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="methodDispatchType">The <see cref="MethodDispatchType"/></param>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		/// <param name="argumentVariations">An array of <see cref="ArgumentType"/></param>
		///
		public HarmonyDelegate(MethodDispatchType methodDispatchType, Type[] argumentTypes, ArgumentType[] argumentVariations)
			: base(MethodType.Normal, argumentTypes, argumentVariations) => info.nonVirtualDelegate = methodDispatchType == MethodDispatchType.Call;

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		///
		public HarmonyDelegate(Type[] argumentTypes)
			: base(argumentTypes) { }

		/// <summary>An annotation that specifies a method, property or constructor to patch</summary>
		/// <param name="argumentTypes">An array of argument types to target overloads</param>
		/// <param name="argumentVariations">An array of <see cref="ArgumentType"/></param>
		///
		public HarmonyDelegate(Type[] argumentTypes, ArgumentType[] argumentVariations)
			: base(argumentTypes, argumentVariations) { }
	}

	/// <summary>Annotation to define your standin methods for reverse patching</summary>
	///
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method, AllowMultiple = true)]
	public class HarmonyReversePatch : HarmonyAttribute
	{
		/// <summary>An annotation that specifies the type of reverse patching</summary>
		/// <param name="type">The <see cref="HarmonyReversePatchType"/> of the reverse patch</param>
		///
		public HarmonyReversePatch(HarmonyReversePatchType type = HarmonyReversePatchType.Original) => info.reversePatchType = type;
	}

	/// <summary>A Harmony annotation to define that all methods in a class are to be patched</summary>
	///
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
	public class HarmonyPatchAll : HarmonyAttribute
	{
	}

	/// <summary>A Harmony annotation</summary>
	///
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method)]
	public class HarmonyPriority : HarmonyAttribute
	{
		/// <summary>A Harmony annotation to define patch priority</summary>
		/// <param name="priority">The priority</param>
		///
		public HarmonyPriority(int priority) => info.priority = priority;
	}

	/// <summary>A Harmony annotation</summary>
	///
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method)]
	public class HarmonyBefore : HarmonyAttribute
	{
		/// <summary>A Harmony annotation to define that a patch comes before another patch</summary>
		/// <param name="before">The array of harmony IDs of the other patches</param>
		///
		public HarmonyBefore(params string[] before) => info.before = before;
	}

	/// <summary>A Harmony annotation</summary>
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method)]
	public class HarmonyAfter : HarmonyAttribute
	{
		/// <summary>A Harmony annotation to define that a patch comes after another patch</summary>
		/// <param name="after">The array of harmony IDs of the other patches</param>
		///
		public HarmonyAfter(params string[] after) => info.after = after;
	}

	/// <summary>A Harmony annotation</summary>
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method)]
	public class HarmonyDebug : HarmonyAttribute
	{
		/// <summary>A Harmony annotation to debug a patch (output uses <see cref="FileLog"/> to log to your Desktop)</summary>
		///
		public HarmonyDebug() => info.debug = true;
	}

	/// <summary>Annotation to turn off the type checks of reference types for the injections of one patch method (including values that get boxed)</summary>
	/// <remarks>Harmony adds no conversions, and the checks for storage, for value versus address and for each patch type still apply. Harmony rejects this annotation on a transpiler</remarks>
	///
	[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
	public sealed class HarmonyUncheckedReferenceBinding : HarmonyAttribute
	{
		/// <summary>An annotation that turns the type checks of reference types off or on for this patch method or patch factory</summary>
		/// <param name="enabled">True to skip the type checks of reference types</param>
		///
		public HarmonyUncheckedReferenceBinding(bool enabled = true) => info.uncheckedReferenceBinding = enabled;
	}

	/// <summary>Specifies the Prepare function in a patch class</summary>
	///
	[AttributeUsage(AttributeTargets.Method)]
	public class HarmonyPrepare : Attribute
	{
	}

	/// <summary>Specifies the Cleanup function in a patch class</summary>
	///
	[AttributeUsage(AttributeTargets.Method)]
	public class HarmonyCleanup : Attribute
	{
	}

	/// <summary>Specifies the TargetMethod function in a patch class</summary>
	///
	[AttributeUsage(AttributeTargets.Method)]
	public class HarmonyTargetMethod : Attribute
	{
	}

	/// <summary>Specifies the TargetMethods function in a patch class</summary>
	///
	[AttributeUsage(AttributeTargets.Method)]
	public class HarmonyTargetMethods : Attribute
	{
	}

	/// <summary>Specifies the Prefix function in a patch class</summary>
	///
	[AttributeUsage(AttributeTargets.Method)]
	public class HarmonyPrefix : Attribute
	{
	}

	/// <summary>Specifies the Postfix function in a patch class</summary>
	///
	[AttributeUsage(AttributeTargets.Method)]
	public class HarmonyPostfix : Attribute
	{
	}

	/// <summary>Specifies the Transpiler function in a patch class</summary>
	///
	[AttributeUsage(AttributeTargets.Method)]
	public class HarmonyTranspiler : Attribute
	{
	}

	/// <summary>Specifies the Finalizer function in a patch class</summary>
	///
	[AttributeUsage(AttributeTargets.Method)]
	public class HarmonyFinalizer : Attribute
	{
	}

	/// <summary>A Harmony annotation</summary>
	///
	[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Method | AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true)]
	public class HarmonyArgument : Attribute
	{
		// Older Harmony versions copy the existing fields and reject this name instead of silently treating the argument as a special injection
		const string LEGACY_REJECTION_NAME = "__HarmonyArgumentOriginal";

		/// <summary>The name of the original argument</summary>
		///
		public string OriginalName { get; private set; }

		/// <summary>The index of the original argument</summary>
		///
		public int Index { get; private set; }

		/// <summary>The new name of the original argument</summary>
		///
		public string NewName { get; private set; }

		internal ArgumentMode Mode { get; private set; }

		/// <summary>An annotation to declare injected arguments by name</summary>
		/// <param name="originalName">Name of the original argument</param>
		///
		public HarmonyArgument(string originalName) : this(originalName, null)
		{
		}

		/// <summary>An annotation to declare an injected argument using the selected name handling</summary>
		/// <param name="originalName">Name of the original argument</param>
		/// <param name="mode">How Harmony resolves the argument name</param>
		/// <remarks>For every mode except <see cref="ArgumentMode.Default"/>, the name is in <see cref="NewName"/>.
		/// <see cref="OriginalName"/> then contains a marker that makes older Harmony versions reject the annotation</remarks>
		///
		public HarmonyArgument(string originalName, ArgumentMode mode) : this(originalName)
		{
			Mode = mode;
			if (mode is ArgumentMode.Original or ArgumentMode.Captured or ArgumentMode.Persistent)
			{
				OriginalName = LEGACY_REJECTION_NAME;
				Index = int.MinValue;
				NewName = originalName;
			}
			else if (mode != ArgumentMode.Default)
				throw new ArgumentOutOfRangeException(nameof(mode));
		}

		/// <summary>An annotation to declare injected arguments by index</summary>
		/// <param name="index">Zero-based index</param>
		///
		public HarmonyArgument(int index) : this(index, null)
		{
		}

		/// <summary>An annotation to declare injected arguments by renaming them</summary>
		/// <param name="originalName">Name of the original argument</param>
		/// <param name="newName">New name</param>
		///
		public HarmonyArgument(string originalName, string newName)
		{
			OriginalName = originalName;
			Index = -1;
			NewName = newName;
		}

		/// <summary>An annotation to declare injected arguments by index and renaming them</summary>
		/// <param name="index">Zero-based index</param>
		/// <param name="name">New name</param>
		///
		public HarmonyArgument(int index, string name)
		{
			OriginalName = null;
			Index = index;
			NewName = name;
		}
	}
}
