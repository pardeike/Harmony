using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

#nullable enable annotations

namespace HarmonyLib
{

	/// <summary>A wrapper around a method to use it as a patch (for example a Prefix)</summary>
	/// 
	public class HarmonyMethod
	{
		/// <summary>The patch method, or null until one is assigned</summary>
		/// 
		public MethodInfo? method; // need to be called 'method'

		/// <summary>For an Infix, the method call inside the outer method that the patch applies to, see <see cref="InnerMethod"/></summary>
		/// 
		public InnerMethod? innerMethod;

		/// <summary>For an Infix, the operation inside the outer method that the patch applies to (a call, a property or field access, a construction or a literal), see <see cref="InnerTarget"/></summary>
		/// <remarks>If <see cref="innerMethod"/> or a <see cref="HarmonyInfix"/> annotation defines a target too, all of them must define the same operation and the same positions.
		/// Otherwise patching throws an ArgumentException</remarks>
		/// 
		public InnerTarget? innerTarget;

		/// <summary>For an Infix, the method body in which Harmony searches for the target (null means the declared method), see <see cref="HarmonyInfix.OuterBody"/></summary>
		/// 
		public InfixOuterBody? infixOuterBody;

		/// <summary>Patch Category</summary>
		/// 
		public string? category = null;

		/// <summary>Class/type declaring this patch</summary>
		/// 
		public Type? declaringType;

		/// <summary>Patch method name</summary>
		/// 
		public string? methodName;

		/// <summary>Optional patch <see cref="MethodType"/></summary>
		/// 
		public MethodType? methodType;

		/// <summary>Array of argument types of the patch method</summary>
		/// 
		public Type[]? argumentTypes;

		/// <summary><see cref="Priority"/> of the patch</summary>
		/// 
		public int priority = -1;

		/// <summary>Install this patch before patches with these Harmony IDs</summary>
		/// 
		public string[]? before;

		/// <summary>Install this patch after patches with these Harmony IDs</summary>
		/// 
		public string[]? after;

		/// <summary>Reverse patch type, see <see cref="HarmonyReversePatchType"/></summary>
		/// 
		public HarmonyReversePatchType? reversePatchType;

		/// <summary>Create debug output for this patch</summary>
		/// 
		public bool? debug;

		/// <summary>Turns off the type checks of reference types for the injections of this patch (including values that get boxed)</summary>
		/// <remarks>All checks that are not about the type of a reference still apply. Harmony rejects this setting on a transpiler</remarks>
		/// 
		public bool? uncheckedReferenceBinding;

		/// <summary>Whether to use <see cref="MethodDispatchType.Call"/> (<c>true</c>) or <see cref="MethodDispatchType.VirtualCall"/> (<c>false</c>) mechanics
		/// for <see cref="HarmonyDelegate"/>-attributed delegate</summary>
		/// 
		public bool nonVirtualDelegate;

		/// <summary>Default constructor</summary>
		/// 
		public HarmonyMethod()
		{
		}

		void ImportMethod(MethodInfo theMethod)
		{
			method = theMethod;
			if (method is not null)
			{
				var infos = HarmonyMethodExtensions.GetFromMethod(method);
				if (infos is not null)
					Merge(infos).CopyTo(this);
			}
		}

		/// <summary>Creates a patch from a given method</summary>
		/// <param name="method">The original method</param>
		///
		public HarmonyMethod(MethodInfo method)
		{
			if (method is null)
				throw new ArgumentNullException(nameof(method));
			ImportMethod(method);
		}

		/// <summary>Creates a patch from a given method</summary>
		/// <param name="delegate">The original method</param>
		///
		public HarmonyMethod(Delegate @delegate)
			: this(@delegate.Method)
		{ }

		/// <summary>Creates a patch from a given method</summary>
		/// <param name="method">The original method</param>
		/// <param name="priority">The patch <see cref="Priority"/></param>
		/// <param name="before">A list of harmony IDs that should come after this patch</param>
		/// <param name="after">A list of harmony IDs that should come before this patch</param>
		/// <param name="debug">Set to true to generate debug output</param>
		///
		public HarmonyMethod(MethodInfo method, int priority = -1, string[]? before = null, string[]? after = null, bool? debug = null)
		{
			if (method is null)
				throw new ArgumentNullException(nameof(method));
			ImportMethod(method);
			this.priority = priority;
			this.before = before;
			this.after = after;
			this.debug = debug;
		}

		/// <summary>Creates a patch from a given method</summary>
		/// <param name="delegate">The original method</param>
		/// <param name="priority">The patch <see cref="Priority"/></param>
		/// <param name="before">A list of harmony IDs that should come after this patch</param>
		/// <param name="after">A list of harmony IDs that should come before this patch</param>
		/// <param name="debug">Set to true to generate debug output</param>
		///
		public HarmonyMethod(Delegate @delegate, int priority = -1, string[]? before = null, string[]? after = null, bool? debug = null)
			: this(@delegate.Method, priority, before, after, debug)
		{ }

		/// <summary>Creates a patch from a given method</summary>
		/// <param name="methodType">The patch class/type</param>
		/// <param name="methodName">The patch method name</param>
		/// <param name="argumentTypes">The optional argument types of the patch method (for overloaded methods)</param>
		///
		public HarmonyMethod(Type methodType, string methodName, Type[]? argumentTypes = null)
		{
			var result = AccessTools.Method(methodType, methodName, argumentTypes);
			if (result is null)
				throw new ArgumentException($"Cannot not find method for type {methodType} and name {methodName} and parameters {argumentTypes?.Description()}");
			ImportMethod(result);
		}

		/// <summary>Gets the names of all internal patch info fields</summary>
		/// <returns>A list of field names</returns>
		///
		public static List<string> HarmonyFields()
		{
			return [.. AccessTools
				.GetFieldNames(typeof(HarmonyMethod))
				.Where(s => s != "method")];
		}

		/// <summary>Merges annotations</summary>
		/// <param name="attributes">The list of <see cref="HarmonyMethod"/> to merge</param>
		/// <returns>The merged <see cref="HarmonyMethod"/></returns>
		///
		public static HarmonyMethod Merge(List<HarmonyMethod>? attributes)
		{
			var result = new HarmonyMethod();
			if (attributes is null || attributes.Count == 0)
				return result;
			var resultTrv = Traverse.Create(result);
			attributes.ForEach(attribute =>
			{
				var trv = Traverse.Create(attribute);
				HarmonyFields().ForEach(f =>
				{
					var val = trv.Field(f).GetValue();
					// The second half of this if is needed because priority defaults to -1
					// This causes the value of a HarmonyPriority attribute to be overriden by the next attribute if it is not merged last
					// should be removed by making priority nullable and default to null at some point
					if (val is not null && (f != nameof(priority) || (int)val != -1))
						HarmonyMethodExtensions.SetValue(resultTrv, f, val);
				});
			});
			return result;
		}

		/// <summary>Returns a string that represents the annotation</summary>
		/// <returns>A string representation</returns>
		///
		public override string ToString()
		{
			var result = "";
			var trv = Traverse.Create(this);
			HarmonyFields().ForEach(f =>
			{
				if (result.Length > 0)
					result += ", ";
				result += $"{f}={trv.Field(f).GetValue()}";
			});
			return $"HarmonyMethod[{result}]";
		}

		// used for error reporting
		internal string Description()
		{
			var cName = declaringType is not null ? declaringType.FullName : "undefined";
			var mName = methodName ?? "undefined";
			var tName = methodType.HasValue ? methodType.Value.ToString() : "undefined";
			var aName = argumentTypes is not null ? argumentTypes.Description() : "undefined";
			return $"(class={cName}, methodname={mName}, type={tName}, args={aName})";
		}

		/// <summary>Creates a patch from a given method</summary>
		/// <param name="method">The original method</param>
		/// <returns>A <see cref="HarmonyMethod"/> wrapping the method</returns>
		///
		public static implicit operator HarmonyMethod(MethodInfo method) => new(method);

		/// <summary>Creates a patch from a given method</summary>
		/// <param name="delegate">The original method</param>
		/// <returns>A <see cref="HarmonyMethod"/> wrapping the delegate's method</returns>
		///
		public static implicit operator HarmonyMethod(Delegate @delegate) => new(@delegate);
	}

	/// <summary>Annotation extensions</summary>
	/// 
	public static class HarmonyMethodExtensions
	{
		internal static void SetValue(Traverse trv, string name, object val)
		{
			if (val is null)
				return;
			var fld = trv.Field(name);
			if (name == nameof(HarmonyMethod.methodType) || name == nameof(HarmonyMethod.reversePatchType) || name == nameof(HarmonyMethod.infixOuterBody))
			{
				var enumType = Nullable.GetUnderlyingType(fld.GetValueType());
				val = Enum.ToObject(enumType, (int)val);
			}
			_ = fld.SetValue(val);
		}

		/// <summary>Copies annotation information</summary>
		/// <param name="from">The source <see cref="HarmonyMethod"/></param>
		/// <param name="to">The destination <see cref="HarmonyMethod"/></param>
		///
		public static void CopyTo(this HarmonyMethod from, HarmonyMethod to)
		{
			if (to is null)
				return;
			var fromTrv = Traverse.Create(from);
			var toTrv = Traverse.Create(to);
			HarmonyMethod.HarmonyFields().ForEach(f =>
			{
				var val = fromTrv.Field(f).GetValue();
				if (val is not null)
					SetValue(toTrv, f, val);
			});
		}

		/// <summary>Clones an annotation</summary>
		/// <param name="original">The <see cref="HarmonyMethod"/> to clone</param>
		/// <returns>A copied <see cref="HarmonyMethod"/></returns>
		///
		public static HarmonyMethod Clone(this HarmonyMethod original)
		{
			var result = new HarmonyMethod();
			original.CopyTo(result);
			return result;
		}

		/// <summary>Merges annotations</summary>
		/// <param name="master">The master <see cref="HarmonyMethod"/></param>
		/// <param name="detail">The detail <see cref="HarmonyMethod"/></param>
		/// <returns>A new, merged <see cref="HarmonyMethod"/></returns>
		///
		public static HarmonyMethod Merge(this HarmonyMethod master, HarmonyMethod? detail)
		{
			if (detail is null)
				return master;
			var result = new HarmonyMethod();
			var resultTrv = Traverse.Create(result);
			var masterTrv = Traverse.Create(master);
			var detailTrv = Traverse.Create(detail);
			HarmonyMethod.HarmonyFields().ForEach(f =>
			{
				var baseValue = masterTrv.Field(f).GetValue();
				var detailValue = detailTrv.Field(f).GetValue();
				if (f != nameof(HarmonyMethod.priority))
					SetValue(resultTrv, f, detailValue ?? baseValue);
				else
				{
					// This if is needed because priority defaults to -1
					// This causes the value of a HarmonyPriority attribute to be overriden by the next attribute if it is not merged last
					// should be removed by making priority nullable and default to null at some point

					var baseInt = (int)baseValue;
					var detailInt = (int)detailValue;
					var priority = Math.Max(baseInt, detailInt);
					if (baseInt == -1 && detailInt != -1)
						priority = detailInt;
					if (baseInt != -1 && detailInt == -1)
						priority = baseInt;
					SetValue(resultTrv, f, priority);
				}
			});
			return result;
		}

		static HarmonyMethod GetHarmonyMethodInfo(object attribute)
		{
			var f_info = attribute.GetType().GetField(nameof(HarmonyAttribute.info), AccessTools.all);
			if (f_info is null)
				return null;
			if (f_info.FieldType.FullName != PatchTools.harmonyMethodFullName)
				return null;
			var info = f_info.GetValue(attribute);
			return AccessTools.MakeDeepCopy<HarmonyMethod>(info);
		}

		/// <summary>Gets all annotations on a class/type</summary>
		/// <param name="type">The class/type</param>
		/// <returns>A list of all <see cref="HarmonyMethod"/></returns>
		///
		public static List<HarmonyMethod> GetFromType(Type type)
		{
			return [.. type.GetCustomAttributes(true)
						.Select(GetHarmonyMethodInfo)
						.Where(info => info is not null)];
		}

		/// <summary>Gets merged annotations on a class/type</summary>
		/// <param name="type">The class/type</param>
		/// <returns>The merged <see cref="HarmonyMethod"/></returns>
		///
		public static HarmonyMethod GetMergedFromType(Type type) => HarmonyMethod.Merge(GetFromType(type));

		/// <summary>Gets all annotations on a method</summary>
		/// <param name="method">The method/constructor</param>
		/// <returns>A list of <see cref="HarmonyMethod"/></returns>
		///
		public static List<HarmonyMethod> GetFromMethod(MethodBase method)
		{
			var attributes = method.GetCustomAttributes(true);
			var infos = attributes
						.Select(GetHarmonyMethodInfo)
						.Where(info => info is not null).ToList();
			foreach (var info in infos) AttributePatch.ClearInfixMarker(info, attributes, method);
			return infos;
		}

		/// <summary>Gets merged annotations on a method</summary>
		/// <param name="method">The method/constructor</param>
		/// <returns>The merged <see cref="HarmonyMethod"/></returns>
		///
		public static HarmonyMethod GetMergedFromMethod(MethodBase method) => HarmonyMethod.Merge(GetFromMethod(method));
	}
}
