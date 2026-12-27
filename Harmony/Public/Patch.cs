using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;

#if NET5_0_OR_GREATER
using System.Text.Json.Serialization;
#endif

namespace HarmonyLib
{
	/// <summary>A serializable patch</summary>
	///
#if NET5_0_OR_GREATER
	[JsonConverter(typeof(PatchJsonConverter))]
#endif
	[Serializable]
	public class Patch : IComparable
	{
		/// <summary>Zero-based index</summary>
		///
		public readonly int index;

		/// <summary>The owner (Harmony ID)</summary>
		///
		public readonly string owner;

		/// <summary>The priority, see <see cref="Priority"/></summary>
		///
		public readonly int priority;

		/// <summary>Keep this patch before the patches indicated in the list of Harmony IDs</summary>
		///
		public readonly string[] before;

		/// <summary>Keep this patch after the patches indicated in the list of Harmony IDs</summary>
		///
		public readonly string[] after;

		/// <summary>A flag that will log the replacement method via <see cref="FileLog"/> every time this patch is used to build the replacement, even in the future</summary>
		///
		public readonly bool debug;

		/// <summary>A flag that turns off the type checks of reference types for the injections of this patch (including values that get boxed)</summary>
		///
		[OptionalField]
		public readonly bool uncheckedReferenceBinding;

		// Registered by the current operation, as opposed to a survivor read back from shared state.
		[NonSerialized]
		internal bool candidate;

		[NonSerialized]
		private MethodInfo patchMethod;
		private int methodToken;
		private string moduleGUID;

#nullable enable annotations
		/// <summary>For an infix patch, this defines the inner method that we will apply the patch to</summary>
		///
		[OptionalField]
		public readonly InnerMethod? innerMethod;

		/// <summary>For an infix patch on a field access, an object construction or a literal, this defines the operation that we will apply the patch to</summary>
		/// <remarks>For a method call or a property accessor this field is null and <see cref="innerMethod"/> defines the target</remarks>
		///
		[OptionalField]
		public readonly InnerTarget? innerTarget;

#nullable restore annotations
		internal InnerTarget Target => innerTarget ?? (innerMethod is null ? null : new InnerTarget(innerMethod));
		bool IsInfix => innerMethod is not null || innerTarget is not null;

		/// <summary>The method of the static patch method</summary>
		///
#if NET5_0_OR_GREATER
		[JsonIgnore]
#endif
		public MethodInfo PatchMethod
		{
			get
			{
				patchMethod ??= innerMethod is null && innerTarget is null
					? AccessTools.GetMethodByModuleAndToken(moduleGUID, methodToken)
					: GetValidatedInfixPatchMethod();
				return patchMethod;
			}
			set
			{
				patchMethod = value;
				methodToken = patchMethod.MetadataToken;
				moduleGUID = patchMethod.Module.ModuleVersionId.ToString();
			}
		}

		/// <summary>Creates a patch</summary>
		/// <param name="patch">The method of the patch</param>
		/// <param name="index">Zero-based index</param>
		/// <param name="owner">An owner (Harmony ID)</param>
		/// <param name="priority">The priority, see <see cref="Priority"/></param>
		/// <param name="before">A list of Harmony IDs for patches that should run after this patch</param>
		/// <param name="after">A list of Harmony IDs for patches that should run before this patch</param>
		/// <param name="debug">A flag that will log the replacement method via <see cref="FileLog"/> every time this patch is used to build the replacement, even in the future</param>
		///
		public Patch(MethodInfo patch, int index, string owner, int priority, string[] before, string[] after, bool debug)
		{
			if (patch is DynamicMethod) throw new Exception($"Cannot directly reference dynamic method \"{patch.FullDescription()}\" in Harmony. Use a factory method instead that will return the dynamic method.");

			this.index = index;
			this.owner = owner;
			this.priority = priority == -1 ? Priority.Normal : priority;
			this.before = before ?? [];
			this.after = after ?? [];
			this.debug = debug;
			PatchMethod = patch;
		}

		/// <summary>Creates a patch</summary>
		/// <param name="method">The method of the patch</param>
		/// <param name="index">Zero-based index</param>
		/// <param name="owner">An owner (Harmony ID)</param>
		public Patch(HarmonyMethod method, int index, string owner)
			: this(method.method, index, owner, method.priority, method.before, method.after, method.debug ?? false)
		{
			if (method.innerTarget is not null && method.innerMethod is not null && !method.innerTarget.EquivalentTo(new InnerTarget(method.innerMethod)))
				throw new ArgumentException("Explicit innerMethod and innerTarget selectors disagree");
			uncheckedReferenceBinding = method.uncheckedReferenceBinding ?? false;
			var target = method.innerTarget ?? (method.innerMethod is null ? null : new InnerTarget(method.innerMethod));
			if (target?.Kind == InnerTargetKind.Method) innerMethod = target.MethodSelector.Snapshot();
			else innerTarget = target?.Snapshot();
		}

		internal string MethodIdentity => $"{moduleGUID}:0x{methodToken:X8}";
		internal int MethodToken => methodToken;
		internal string ModuleGUID => moduleGUID;

		internal bool MatchesInfixMethod(MethodInfo method) => method is not null && method is not DynamicMethod
			&& method.MetadataToken == methodToken && method.Module.ModuleVersionId.ToString() == moduleGUID;

		internal MethodInfo GetValidatedInfixPatchMethod()
		{
			// A cached MethodInfo cannot make an ambiguous durable identity safe for a later rebuild.
			var module = InnerMethod.ResolveModule(moduleGUID);
			return patchMethod ??= module.ResolveMethod(methodToken) as MethodInfo
				?? throw new SerializationException($"Infix patch {MethodIdentity} does not identify a method");
		}

		internal Patch(int index, string owner, int priority, string[] before, string[] after, bool debug, int methodToken, string moduleGUID, InnerMethod innerMethod = null, InnerTarget innerTarget = null, bool uncheckedReferenceBinding = false)
		{
			this.index = index;
			this.owner = owner;
			this.priority = priority == -1 ? Priority.Normal : priority;
			this.before = before ?? [];
			this.after = after ?? [];
			this.debug = debug;
			this.methodToken = methodToken;
			this.moduleGUID = moduleGUID;
			this.innerMethod = innerMethod;
			this.innerTarget = innerTarget;
			this.uncheckedReferenceBinding = uncheckedReferenceBinding;
		}

		internal void ValidateTargetRepresentation()
		{
			if (innerTarget is not null && (innerMethod is not null || innerTarget.Kind == InnerTargetKind.Method))
				throw new SerializationException("Stored Infix targets require exactly one canonical representation; methods use innerMethod");
		}

		/// <summary>Get the patch method or a DynamicMethod if original patch method is a patch factory</summary>
		/// <param name="original">The original method/constructor</param>
		/// <returns>The method of the patch</returns>
		///
		public MethodInfo GetMethod(MethodBase original)
		{
			var method = PatchMethod;
			return IsFactory(method) ? method.Invoke(null, [original]) as MethodInfo : method;
		}

		internal static bool IsFactory(MethodInfo method)
		{
			if (!method.IsStatic || (method.ReturnType != typeof(DynamicMethod) && method.ReturnType != typeof(MethodInfo))) return false;
			var parameters = method.GetParameters();
			return parameters.Length == 1 && parameters[0].ParameterType == typeof(MethodBase);
		}

		/// <summary>Determines whether patches are equal</summary>
		/// <remarks>Two patches are equal if they have the same patch method. The owner and the inner target are not compared.
		/// An infix patch never equals an ordinary patch. It is compared by its stored module and method, without loading the patch method</remarks>
		/// <param name="obj">The other patch</param>
		/// <returns>true if equal</returns>
		///
		public override bool Equals(object obj)
		{
			if (obj is not Patch other || IsInfix != other.IsInfix) return false;
			return IsInfix ? methodToken == other.methodToken && moduleGUID == other.moduleGUID : PatchMethod == other.PatchMethod;
		}

		/// <summary>Determines how patches sort</summary>
		/// <param name="obj">The other patch</param>
		/// <returns>integer to define sort order (-1, 0, 1)</returns>
		///
		public int CompareTo(object obj) => PatchInfoSerialization.PriorityComparer(obj, index, priority);

		/// <summary>Hash function</summary>
		/// <returns>A hash code</returns>
		///
		public override int GetHashCode() => IsInfix ? unchecked(methodToken * 397 ^ (moduleGUID?.GetHashCode() ?? 0)) : PatchMethod.GetHashCode();
	}
}
