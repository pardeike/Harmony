using MonoMod.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace HarmonyLib
{
	/// <summary>Lets a runtime host install patched methods itself, instead of Harmony's detour</summary>
	/// <remarks>
	/// This class is for the maintainer of a runtime, a game engine or a mod loader that can replace the IL body of a method. A patch author does not need it.
	/// The host registers up to three parts, each one once during startup and before any patching: the check for the methods it owns (<see cref="SetEligibility"/>), the reader of their unpatched body (<see cref="SetBodySource"/>) and the installer (<see cref="SetInstaller"/>).
	/// A part that is not registered keeps Harmony's default, and null registers nothing. Without <see cref="SetEligibility"/> the other two parts have no effect.
	/// Registering the same part a second time throws an InvalidOperationException. So does registering a part after Harmony has assigned a method to the host.
	/// Methods that already use the default detour do not prevent a registration, and they keep the detour.
	/// The host reads the body without its own installed patches, imports values as tokens of the method's own module and installs while Harmony holds its patch lock.
	/// Discovery, installation and recovery are the job of the host. Harmony never retries a failed installation in another way, and a method keeps the way of installation it started with. Unpatching installs a rebuilt body.
	/// Only Harmony copies that implement this protocol can work together on methods that the host owns.
	/// The article "Host Harmony in a runtime" describes the complete contract.
	/// </remarks>
	///
	public static class MethodBodyPatching
	{
		// BCL-only v1 prefix: append optional slots, tolerate shorter records, and never resize or replace a shared record.
		// Separately loaded Harmony copies share the registered parts and the installer choice per target.
		static readonly object[] shared = Shared();
		internal static object[] Shared()
		{
			// Plain body readers must not initialize Harmony's generated shared-state assembly.
			lock (AppDomain.CurrentDomain)
			{
				const string key = "Harmony.MethodBodyPatching.v1";
				if (AppDomain.CurrentDomain.GetData(key) is object existing)
				{
					if (existing is object[] { Length: >= 2 } data && data[1] is Dictionary<MethodBase, bool>)
						return data;
					throw new NotSupportedException("An incompatible method-body patching protocol is already loaded.");
				}
				// The delivered 20261104 prototype validates both the third slot and its BCL list type.
				var value = new object[] { null, new Dictionary<MethodBase, bool>(), new List<Func<MethodBase, bool>>() };
				AppDomain.CurrentDomain.SetData(key, value);
				return value;
			}
		}
		// True selects the provider, false the default detour. Both installers pin their choice here.
		static Dictionary<MethodBase, bool> Targets => (Dictionary<MethodBase, bool>)shared[1];
		// Slot 0 holds the registered parts: eligibility, body source, installer. Null keeps the default for that part.
		static readonly string[] partNames = ["eligibility check", "body source", "installer"];
		static object[] Parts => (object[])shared[0];
		static Func<MethodBase, bool> Accepts => (Func<MethodBase, bool>)Parts?[0];
		static Func<MethodBase, MethodBody> BodySource => (Func<MethodBase, MethodBody>)Parts?[1];
		static Action<MethodBase, MethodInfo, Func<Func<object, int>, byte[]>> Installer
			=> (Action<MethodBase, MethodInfo, Func<Func<object, int>, byte[]>>)Parts?[2];
		// Harmony's own parts have the same shapes. They stay per Harmony copy and never enter the shared record.
		static readonly Func<MethodBase, MethodBody> reflectionBodySource = method => method.GetMethodBody();
		static readonly Action<MethodBase, MethodInfo, Func<Func<object, int>, byte[]>> defaultInstaller = DetourDefault;
		// Every patch operation, in every participating Harmony copy, serializes on the shared record.
		internal static object ProtocolLock => shared;
		// Test support: observes each constructed body before its installer runs. The callback generates a callable copy on demand.
		internal static Action<MethodBase, Func<MethodInfo>> observeBody;

		/// <summary>Registers the check that decides which methods the host owns</summary>
		/// <param name="accepts">A check without side effects. If it returns false for a method, Harmony patches that method in its ordinary way. Null keeps the default, which is that the host owns no method</param>
		/// <remarks>
		/// With an installer, generic methods work differently. If the host accepts a fully open generic definition, Harmony installs one body for all its instantiations.
		/// For a closed instantiation, Harmony asks the check about the definition and not about the instantiation, and installs through that definition.
		/// The prefixes, postfixes and finalizers of an instantiation run under a type guard in the body of the definition.
		/// An instantiation with a transpiler or an Infix patch gets a closed body of its own. Harmony builds it from the patches of the definition and its own patches, and the body of the definition calls it under that guard.
		/// A definition cannot join instantiations that already use Harmony's ordinary detour.
		/// If the host accepts a partially open method, Harmony throws a NotSupportedException before it assigns the method to the host.
		/// Without an installer, generic methods keep Harmony's ordinary behavior and the check can receive a closed instantiation directly.
		/// The check runs while Harmony holds its shared patch lock. It must not wait for another thread that uses Harmony.
		/// </remarks>
		///
		public static void SetEligibility(Func<MethodBase, bool> accepts) => Register(0, accepts);

		/// <summary>Registers the reader for the unpatched body of a method that the host owns</summary>
		/// <param name="readBody">Returns the latest body without the installed replacement. Its tokens belong to the module of the method. Null keeps reflection</param>
		/// <remarks>
		/// If reflection returns the installed body in your runtime, read your pipeline input or the original assembly image instead.
		/// The reader can receive a constructed view of a generic definition that the host owns. Return the body in the generic context of that view.
		/// Harmony calls the reader under its shared patch lock while it builds a patched method. Other body reads can call it outside of that lock, at the same time as an installation.
		/// The reader must support those concurrent calls. While Harmony holds its lock, the reader must not wait for another thread that uses Harmony.
		/// </remarks>
		///
		public static void SetBodySource(Func<MethodBase, MethodBody> readBody) => Register(1, readBody);

		/// <summary>Registers the installer for the replacement of a method that the host owns</summary>
		/// <param name="install">Installs the replacement. It receives the original, a callable replacement method and a writer that returns the complete CLI body. Null keeps Harmony's ordinary detour</param>
		/// <remarks>
		/// The callable replacement is a copy of the patched body. An open generic definition has no such copy, so the replacement is null and the installer must write the body.
		/// The writer takes the token importer of the host. The importer receives Type, MethodBase (also DynamicMethod), FieldInfo, string and standalone signature byte[] values. It returns a token, or zero for a value it cannot import.
		/// A KeyValuePair&lt;Type, bool&gt; or a KeyValuePair&lt;MemberInfo, bool&gt; with true asks for a generic definition or member that is instantiated over its own generic parameters.
		/// The writer returns a complete CLI body with its header, code and exception sections. Call it at most once, synchronously on the installation thread, and complete the export before you change the runtime body.
		/// The net35 and netstandard2.0 builds of Harmony cannot export a body, whatever runtime loads them. Their writer throws a NotSupportedException. An installer can still use a callable replacement that is not null.
		/// Harmony holds its shared patch lock while the installer, the writer and the importer run. The installer must not wait for another thread that uses Harmony.
		/// The installer must not patch, unpatch, reverse patch or rebuild. Re-entering the same method or generic family throws an InvalidOperationException. <see cref="Instantiations"/> stays available.
		/// If the installer fails, Harmony does not record the new patches, but the method and its generic family stay assigned to the host. If a failure leaves an unknown state, the installer must refuse further updates to that method.
		/// A runtime-async method needs Harmony's ordinary detour. If the host owns such a method and has an installer, Harmony rejects the patch before the installation.
		/// The article "Host Harmony in a runtime" describes the rest of the contract: token import in detail, stand-ins for refused calls, generic helpers and access checks.
		/// </remarks>
		///
		public static void SetInstaller(Action<MethodBase, MethodInfo, Func<Func<object, int>, byte[]>> install) => Register(2, install);

		/// <summary>Lists the closed instantiations that are installed through a generic definition</summary>
		/// <param name="definition">A generic definition that the host owns</param>
		/// <returns>The instantiations that use the installer of the definition, including one that is being installed right now. Instantiations that use Harmony's ordinary detour are not included</returns>
		/// <remarks>An installer can compile each of them after it has written the body of the definition</remarks>
		///
		public static IEnumerable<MethodBase> Instantiations(MethodBase definition)
		{
			if (definition is null) throw new ArgumentNullException(nameof(definition));
			lock (shared)
				return [.. Targets.Where(target => target.Value && !target.Key.ContainsGenericParameters && GenericMethodContext.SameDefinition(definition, target.Key)).Select(target => target.Key)];
		}

		/// <summary>Builds the body of a method again from Harmony's current patches and installs it with the installer of that method</summary>
		/// <param name="method">A patched method, or the stub of a reverse patch</param>
		/// <remarks>
		/// A host calls this after it changed the unpatched body of a method. Do not call it from an installer. Harmony holds its shared patch lock while it builds and installs.
		/// A generic definition without patches of its own is rebuilt from the patches of its instantiations. If Harmony has no rebuild information for the method, this throws an InvalidOperationException.
		/// A reverse patch is rebuilt from its active recipe, also when it uses the default detour. A successful ordinary installation replaces that recipe.
		/// A failed installation keeps the recipe. This Harmony copy refuses to rebuild a newer reverse patch that another Harmony copy installed.
		/// Reverse patches into generic stubs that the host owns are not supported, including closed instantiations.
		/// </remarks>
		///
		public static void Rebuild(MethodBase method)
		{
			if (method is null) throw new ArgumentNullException(nameof(method));
			lock (shared)
			{
				var declared = Declared(method);
				ThrowIfInstalling(declared);
				if (!Targets.ContainsKey(declared)) throw new InvalidOperationException("Harmony has not installed a body for " + method.FullDescription());
				if (PatchFunctions.RebuildReverse(declared)) return;
				var patchInfo = HarmonySharedState.GetPatchInfo(declared);
				if (patchInfo is null && IsDefinitionWide(declared))
				{
					// A definition pinned by an instantiation need not have a patch record of its own.
					var member = Instantiations(declared).FirstOrDefault(item => HarmonySharedState.GetPatchInfo(item) is not null);
					if (member is not null) { declared = member; patchInfo = HarmonySharedState.GetPatchInfo(member); }
				}
				if (patchInfo is null) throw new InvalidOperationException("Harmony has no rebuild information for " + method.FullDescription());
				PatchFunctions.UpdateWrapper(declared, patchInfo);
			}
		}

		static void Register(int part, Delegate value)
		{
			if (value is null) return;
			lock (shared)
			{
				var parts = Parts ?? new object[3];
				if (parts[part] is not null) throw new InvalidOperationException($"A method-body patching {partNames[part]} is already registered.");
				if (Targets.Values.Any(accepted => accepted))
					throw new InvalidOperationException("Method-body patching parts cannot be registered after a host-owned target has been pinned.");
				parts[part] = value;
				shared[0] = parts;
			}
		}

		// Test support: forgets the registered parts and every pinned installer choice.
		internal static void ClearProvider()
		{
			lock (shared)
			{
				shared[0] = null;
				observeBody = null;
				Targets.Clear();
			}
		}

		/// <summary>Reads the unpatched body of a method that the host owns, or uses ordinary reflection for any other method</summary>
		/// <param name="method">The method whose body is read</param>
		/// <returns>The unpatched body, or null if the method has no managed body</returns>
		internal static MethodBody GetMethodBody(MethodBase method)
		{
			if (method is null) throw new ArgumentNullException(nameof(method));
			return ProviderBodyOwner(method) is null ? reflectionBodySource(method) : (BodySource ?? reflectionBodySource)(Declared(method));
		}

		internal static Patches GetPatchInfoForBody(MethodBase method)
		{
			var owner = ProviderBodyOwner(method);
			if (owner is null) return Harmony.GetPatchInfo(method);
			var ownerInfo = Harmony.GetPatchInfo(owner);
			// An instantiation installed through its definition carries the definition's transpilers and Infix patches, then its own.
			if (owner == Declared(method) || Harmony.GetPatchInfo(Declared(method)) is not Patches own) return ownerInfo;
			if (ownerInfo is null) return own;
			return new Patches([.. ownerInfo.Prefixes, .. own.Prefixes], [.. ownerInfo.Postfixes, .. own.Postfixes], [.. ownerInfo.Transpilers, .. own.Transpilers],
				[.. ownerInfo.Finalizers, .. own.Finalizers], [.. ownerInfo.InnerPrefixes, .. own.InnerPrefixes], [.. ownerInfo.InnerPostfixes, .. own.InnerPostfixes],
				[.. ownerInfo.InnerFinalizers, .. own.InnerFinalizers]);
		}

		static MethodBase ProviderBodyOwner(MethodBase method)
		{
			if (Accepts is null) return null;
			method = Declared(method);
			lock (shared)
			{
				var generic = method.IsGenericMethod || method.DeclaringType?.IsGenericType == true;
				// An installed instantiation and a constructed view both belong to their definition under definition-wide installation.
				if (Targets.TryGetValue(method, out var accepted) && accepted)
					return Installer is not null && generic && !method.ContainsGenericParameters ? method.Module.ResolveMethod(method.MetadataToken) : method;
				if (Installer is null || !generic) return null;
				var definition = method.Module.ResolveMethod(method.MetadataToken);
				return Targets.TryGetValue(definition, out accepted) && accepted ? definition : null;
			}
		}

		/// <summary>The definition whose installed body contains the patches of this closed instantiation, or null</summary>
		internal static MethodBase FamilyOwner(MethodBase method)
		{
			if (Installer is null || method.ContainsGenericParameters || !method.IsGenericMethod && method.DeclaringType?.IsGenericType != true) return null;
			var owner = method.Module.ResolveMethod(method.MetadataToken);
			return IsProviderTarget(method) && IsDefinitionWide(owner) ? owner : null;
		}

		/// <summary>Assigns a method to its installer before Harmony builds the replacement</summary>
		/// <returns>True if this call made the assignment. A failure before the host installer runs must release it</returns>
		internal static bool Prepare(MethodBase method, bool reverse = false)
		{
			method = Declared(method);
			lock (shared)
			{
				if (Targets.TryGetValue(method, out var accepted))
				{
					RejectGenericReverse(method, reverse && accepted);
					return false;
				}
				MethodBase owner = null;
				accepted = Accepts is Func<MethodBase, bool> accepts && Accept(method, accepts, out owner);
				RejectGenericReverse(method, reverse && accepted);
				if (owner is not null) Targets.Add(owner, true);
				Targets.Add(method, accepted);
				return true;
			}
		}

		static void RejectGenericReverse(MethodBase method, bool reverse)
		{
			if (reverse && (method.IsGenericMethod || method.DeclaringType?.IsGenericType == true))
				throw new NotSupportedException("Reverse patches into host-owned generic targets are not supported: " + method.FullDescription());
		}

		static bool Accept(MethodBase method, Func<MethodBase, bool> accepts, out MethodBase family)
		{
			family = null;
			// Targets installed by Harmony copies without this protocol stay on the default path.
			if (HarmonySharedState.GetPatchInfo(method) is not null) return false;
			// Definition-wide installation needs an installer. Without one, generic targets keep Harmony's ordinary behavior.
			var definitionWide = Installer is not null;
			var definition = GenericMethodContext.IsDefinition(method);
			var generic = method.IsGenericMethod || method.DeclaringType?.IsGenericType == true;
			if (definitionWide && generic && !definition && !method.ContainsGenericParameters)
			{
				// A closed instantiation installs through its definition. The host decides about the definition, and both share its installer.
				var owner = method.Module.ResolveMethod(method.MetadataToken);
				if (Targets.TryGetValue(owner, out var ownerAccepted)) return ownerAccepted;
				// A sibling that Harmony's detour already holds keeps the whole family on the detour.
				if (Targets.Any(target => !target.Value && GenericMethodContext.SameDefinition(owner, target.Key))) return false;
				if (HarmonySharedState.GetPatchInfo(owner) is not null || !accepts(owner)) return false;
				family = owner;
				return true;
			}
			if (!accepts(method)) return false;
			if (!definitionWide) return true;
			if (method.ContainsGenericParameters && !definition)
				throw new NotSupportedException("Definition-wide installation requires the fully open generic definition: " + method.FullDescription());
			// A definition cannot join instantiations that the default detour already holds.
			if (definition && Targets.Any(target => !target.Value && GenericMethodContext.SameDefinition(method, target.Key))) throw Conflict(method);
			return true;
		}

		static NotSupportedException Conflict(MethodBase method)
			=> new("Definition-wide and constructed generic targets cannot use different installers: " + method.FullDescription());

		/// <summary>Releases the assignment of a method whose first installation failed before anything was installed</summary>
		internal static void Release(MethodBase method)
		{
			lock (shared)
			{
				method = Declared(method);
				Targets.Remove(method);
				// A definition pinned only for this instantiation is released with it.
				if (method.ContainsGenericParameters || !method.IsGenericMethod && method.DeclaringType?.IsGenericType != true) return;
				var owner = method.Module.ResolveMethod(method.MetadataToken);
				if (Targets.TryGetValue(owner, out var accepted) && accepted && HarmonySharedState.GetPatchInfo(owner) is null
					&& !Targets.Any(target => target.Value && GenericMethodContext.SameDefinition(owner, target.Key)))
					Targets.Remove(owner);
			}
		}

		/// <summary>Assigns the default detour to a method that is installed without preparation, such as the stub of a reverse patch</summary>
		internal static void PinDefault(MethodBase declared)
		{
			lock (shared) if (!Targets.ContainsKey(declared)) Targets.Add(declared, false);
		}

		// Separate BCL state preserves the identity and length of an existing v1 record.
		static HashSet<MethodBase> Installing => (HashSet<MethodBase>)HarmonySharedState.GetOrCreateSharedData(
			"Harmony.MethodBodyPatching.Installing.v1", () => new HashSet<MethodBase>());

		internal static void ThrowIfInstalling(MethodBase method)
		{
			method = Declared(method);
			if (Installing.Contains(method)
				|| (method.IsGenericMethod || method.DeclaringType?.IsGenericType == true)
				&& Installing.Contains(method.Module.ResolveMethod(method.MetadataToken)))
				throw new InvalidOperationException("Cannot re-enter Harmony while installing a body for the same target or generic family: " + method.FullDescription());
		}

		/// <summary>Installs a replacement with the installer that the method is assigned to (the registered one if the host owns the method, otherwise Harmony's detour)</summary>
		/// <remarks>For an open generic definition the replacement is null. Its body is installed into the definition itself</remarks>
		internal static void Install(MethodBase method, MethodInfo replacement, DynamicMethodDefinition body, ref bool keepPin)
		{
			lock (shared)
			{
				method = Declared(method);
				ThrowIfInstalling(method);
				var install = Targets.TryGetValue(method, out var accepted) && accepted ? Installer ?? defaultInstaller : defaultInstaller;
				observeBody?.Invoke(method, () => MethodBodyGenerator.Generate(body));
				var active = true;
				var used = false;
				var owner = Thread.CurrentThread.ManagedThreadId;
				Installing.Add(method);
				List<Action> publish = null;
				try
				{
					// The host may mutate before throwing. Keep its selection even when recovery fails.
					keepPin = install != defaultInstaller;
					install(method, replacement, import =>
					{
						if (!active || used || Thread.CurrentThread.ManagedThreadId != owner)
							throw new InvalidOperationException("The body writer permits one synchronous call during installation.");
						used = true;
						return MethodBodyGenerator.GenerateBody(body, replacement ?? method, import, publish ??= []);
					});
					keepPin = true;
					if (publish is not null) foreach (var update in publish) update();
				}
				finally { active = false; Installing.Remove(method); }
			}
		}

		static void DetourDefault(MethodBase method, MethodInfo replacement, Func<Func<object, int>, byte[]> _)
		{
			if (replacement is null) throw new InvalidOperationException("Harmony's detour needs a callable replacement: " + method.FullDescription());
			PatchTools.DetourMethodDefault(method, replacement);
		}

		internal static bool HasCustomInstaller(MethodBase method) => Installer is not null && IsProviderTarget(method);

		internal static bool IsProviderTarget(MethodBase method)
		{
			if (Accepts is null) return false;
			lock (shared) return Targets.TryGetValue(Declared(method), out var accepted) && accepted;
		}

		// Only an installer installs an open generic definition once for all instantiations. The default detour keeps Harmony 2 behavior.
		internal static bool IsDefinitionWide(MethodBase method) => method.ContainsGenericParameters && HasCustomInstaller(method);

		internal static MethodBase Declared(MethodBase method)
		{
			var declared = method.GetDeclaredMember();
			if (declared != method && method is MethodInfo { IsGenericMethod: true, IsGenericMethodDefinition: false } constructed
				&& declared is MethodInfo { IsGenericMethodDefinition: true } definition)
				return definition.MakeGenericMethod(constructed.GetGenericArguments());
			return declared;
		}
	}
}
