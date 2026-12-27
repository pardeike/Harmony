using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

#nullable enable annotations

namespace HarmonyLib
{
	/// <summary>The Harmony instance is the main entry to Harmony. After creating one with an unique identifier, it is used to patch and query the current application domain</summary>
	///
	public class Harmony
	{
		/// <summary>The unique identifier</summary>
		///
		public string Id { get; private set; }

		/// <summary>Set to true before instantiating Harmony to debug Harmony or use an environment variable to set HARMONY_DEBUG to '1' like this: cmd /C "set HARMONY_DEBUG=1 &amp;&amp; game.exe"</summary>
		/// <remarks>This is for full debugging. To debug only specific patches, use the <see cref="HarmonyDebug"/> attribute</remarks>
		///
		public static bool DEBUG;

		static readonly bool? validateStackFromEnvironment = ParseSwitch(ReadEnvironment("HARMONY_VALIDATE_STACK"));
		static bool validateStack = true;

		/// <summary>Set to false to stop Harmony from checking the stack depth of the methods it builds, or set the environment variable HARMONY_VALIDATE_STACK to '0'</summary>
		/// <value>True by default</value>
		/// <remarks>
		/// <para>With the check on, Harmony rejects a method in which two paths reach the same instruction with different stack depths, or in which an instruction takes more from the stack than the stack holds.
		/// ECMA-335 forbids both, but some runtimes accept such IL. Mono accepts a depth difference at a <c>leave</c>, and other runtimes accept more.
		/// If you set this to false, the runtime decides and Harmony sizes the stack for the deepest path.</para>
		/// <para>The environment variable HARMONY_VALIDATE_STACK overrides this property when it is set to 1, 0, true or false.</para>
		/// <para>Harmony only checks the stack on .NET Core and .NET 5 or later, where it writes the method body itself. On .NET Framework and Mono the runtime checks the IL.</para>
		/// <para>A jump to a label that no instruction carries is always rejected, because that jump has no target.</para>
		/// </remarks>
		///
		public static bool ValidateStack
		{
			get => validateStackFromEnvironment ?? validateStack;
			set => validateStack = value;
		}

		internal static bool? ParseSwitch(string value)
		{
			value = value?.Trim();
			if (value == "1") return true;
			if (value == "0") return false;
			return bool.TryParse(value, out var result) ? result : null;
		}

		static string ReadEnvironment(string name)
		{
			try { return Environment.GetEnvironmentVariable(name); }
			catch { return null; }
		}

		/// <summary>Creates a new Harmony instance</summary>
		/// <param name="id">A unique identifier (you choose your own)</param>
		/// <returns>A Harmony instance</returns>
		///
		public Harmony(string id)
		{
			if (string.IsNullOrEmpty(id)) throw new ArgumentException($"{nameof(id)} cannot be null or empty");

			try
			{
				var envDebug = Environment.GetEnvironmentVariable("HARMONY_DEBUG");
				if (envDebug is not null && envDebug.Length > 0)
				{
					envDebug = envDebug.Trim();
					DEBUG = envDebug == "1" || bool.Parse(envDebug);
				}
			}
			catch
			{
			}

			if (DEBUG)
			{
				var assembly = typeof(Harmony).Assembly;
				var version = assembly.GetName().Version;
				var location = assembly.Location;
				var environment = Environment.Version.ToString();
				var platform = Environment.OSVersion.Platform.ToString();
#if !NET5_0_OR_GREATER
				if (string.IsNullOrEmpty(location)) location = new Uri(assembly.CodeBase).LocalPath;
#endif
				FileLog.Log($"### Harmony id={id}, version={version}, location={location}, env/clr={environment}, platform={platform}");
				var callingMethod = AccessTools.GetOutsideCaller();
				if (callingMethod.DeclaringType is not null)
				{
					var callingAssembly = callingMethod.DeclaringType.Assembly;
					location = callingAssembly.Location;
#if !NET5_0_OR_GREATER
					if (string.IsNullOrEmpty(location)) location = new Uri(callingAssembly.CodeBase).LocalPath;
#endif
					FileLog.Log($"### Started from {callingMethod.FullDescription()}, location {location}");
					FileLog.Log($"### At {DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture)}");
				}
			}

			Id = id;

			// FOR TESTING: enable switch to building methods with CECIL
			// Switches.SetSwitchValue(Switches.DMDType, "cecil");
		}

		/// <summary>Searches the current assembly for Harmony annotations and uses them to create patches</summary>
		/// <remarks>This method can pick the wrong assembly when its caller gets inlined or uses a tail call. Use <see cref="PatchAll(Assembly)"/> and pass the assembly yourself</remarks>
		///
		[Obsolete("Automatic assembly detection can fail after inlining or tail calls. Use PatchAll(Assembly) with an explicit assembly.")]
		[MethodImpl(MethodImplOptions.NoInlining)]
		public void PatchAll() => PatchAll(Assembly.GetCallingAssembly());

		/// <summary>Creates a empty patch processor for an original method</summary>
		/// <param name="original">The original method/constructor</param>
		/// <returns>A new <see cref="PatchProcessor"/> instance</returns>
		///
		public PatchProcessor CreateProcessor(MethodBase original) => new(this, original);

		/// <summary>Creates a patch class processor from a class</summary>
		/// <param name="type">The class/type</param>
		/// <returns>A new <see cref="PatchClassProcessor"/> instance</returns>
		///
		public PatchClassProcessor CreateClassProcessor(Type type) => new(this, type);

		/// <summary>Creates a reverse patcher for one of your stub methods</summary>
		/// <param name="original">The original method/constructor</param>
		/// <param name="standin">The stand-in stub method as <see cref="HarmonyMethod"/></param>
		/// <returns>A new <see cref="ReversePatcher"/> instance</returns>
		///
		public ReversePatcher CreateReversePatcher(MethodBase original, HarmonyMethod standin) => new(this, original, standin);

		/// <summary>Searches an assembly for HarmonyPatch-annotated classes/structs and uses them to create patches</summary>
		/// <param name="assembly">The assembly</param>
		///
		public void PatchAll(Assembly assembly) => AccessTools.GetTypesFromAssembly(assembly).DoIf(type => type.HasHarmonyAttribute(), type => CreateClassProcessor(type).Patch());

		/// <summary>Searches the current assembly for HarmonyPatch-annotated classes/structs without category annotations and uses them to create patches</summary>
		/// <remarks>This method can pick the wrong assembly when its caller gets inlined or uses a tail call. Use <see cref="PatchAllUncategorized(Assembly)"/> and pass the assembly yourself</remarks>
		///
		[Obsolete("Automatic assembly detection can fail after inlining or tail calls. Use PatchAllUncategorized(Assembly) with an explicit assembly.")]
		[MethodImpl(MethodImplOptions.NoInlining)]
		public void PatchAllUncategorized() => PatchAllUncategorized(Assembly.GetCallingAssembly());

		/// <summary>Searches an assembly for HarmonyPatch-annotated classes/structs without category annotations and uses them to create patches</summary>
		/// <param name="assembly">The assembly</param>
		///
		public void PatchAllUncategorized(Assembly assembly)
		{
			var patchClasses = AccessTools.GetTypesFromAssembly(assembly).Where(type => type.HasHarmonyAttribute()).Select(CreateClassProcessor).ToArray();
			patchClasses.DoIf(patchClass => string.IsNullOrEmpty(patchClass.Category), patchClass => patchClass.Patch());
		}

		/// <summary>Searches the current assembly for Harmony annotations with a specific category and uses them to create patches</summary>
		/// <param name="category">Name of patch category</param>
		/// <remarks>This method can pick the wrong assembly when its caller gets inlined or uses a tail call. Use <see cref="PatchCategory(Assembly, string)"/> and pass the assembly yourself</remarks>
		///
		[Obsolete("Automatic assembly detection can fail after inlining or tail calls. Use PatchCategory(Assembly, string) with an explicit assembly.")]
		[MethodImpl(MethodImplOptions.NoInlining)]
		public void PatchCategory(string category) => PatchCategory(Assembly.GetCallingAssembly(), category);

		private static readonly ConditionalWeakTable<Assembly, Dictionary<string, List<Type>>> AssemblyCachedCategories = new();

		/// <summary>Searches an assembly for HarmonyPatch-annotated classes/structs with a specific category and uses them to create patches</summary>
		/// <param name="assembly">The assembly</param>
		/// <param name="category">Name of patch category</param>
		///
		public void PatchCategory(Assembly assembly, string category)
		{
			var categoryCache = AssemblyCachedCategories.GetValue(assembly, BuildCategoryCache);
			if (categoryCache.TryGetValue(category, out var toPatch))
			{
				toPatch.Do(type => CreateClassProcessor(type).Patch());
			}
		}

		private static Dictionary<string, List<Type>> BuildCategoryCache(Assembly assembly)
		{
			Dictionary<string, List<Type>> toBuild = [];
			foreach (var type in AccessTools.GetTypesFromAssembly(assembly))
			{
				var harmonyAttributes = HarmonyMethodExtensions.GetFromType(type);
				if (harmonyAttributes.Count == 0) continue;
				var containerAttributes = HarmonyMethod.Merge(harmonyAttributes);
				var category = containerAttributes.category;
				if (!string.IsNullOrEmpty(category))
				{
					if (!toBuild.TryGetValue(category, out var typeList))
					{
						typeList ??= [];
					}
					typeList.Add(type);
					toBuild[category] = typeList;
				}
			}
			return toBuild;
		}

		/// <summary>Creates patches by manually specifying the methods</summary>
		/// <param name="original">The original method/constructor</param>
		/// <param name="prefix">An optional prefix method wrapped in a <see cref="HarmonyMethod"/> object</param>
		/// <param name="postfix">An optional postfix method wrapped in a <see cref="HarmonyMethod"/> object</param>
		/// <param name="transpiler">An optional transpiler method wrapped in a <see cref="HarmonyMethod"/> object</param>
		/// <param name="finalizer">An optional finalizer method wrapped in a <see cref="HarmonyMethod"/> object</param>
		/// <returns>The replacement method that was created to patch the original method</returns>
		/// <remarks>If a runtime host installs the method through a generic definition with its <see cref="MethodBodyPatching"/> installer, there is no replacement method. You then get the original that you passed, or null for a constructor</remarks>
		///
		public MethodInfo? Patch(MethodBase original, HarmonyMethod? prefix = null, HarmonyMethod? postfix = null, HarmonyMethod? transpiler = null, HarmonyMethod? finalizer = null/*, HarmonyMethod infix = null*/)
		{
			var processor = CreateProcessor(original);
			_ = processor.AddPrefix(prefix);
			_ = processor.AddPostfix(postfix);
			_ = processor.AddTranspiler(transpiler);
			_ = processor.AddFinalizer(finalizer);
			//_ = processor.AddInfix(infix);
			return processor.Patch();
		}

		/// <summary>Patches a foreign method onto a stub method of yours and optionally applies transpilers during the process</summary>
		/// <param name="original">The original method/constructor you want to duplicate</param>
		/// <param name="standin">Your stub method as <see cref="HarmonyMethod"/> that will become the original. Needs to have the correct signature (either original or whatever your transpilers generates)</param>
		/// <param name="transpiler">An optional transpiler as method that will be applied during the process</param>
		/// <returns>The replacement method that was created to patch the stub method</returns>
		///
		public static MethodInfo ReversePatch(MethodBase original, HarmonyMethod standin, MethodInfo? transpiler = null) => PatchFunctions.ReversePatch(standin, original, transpiler);

		/// <summary>Unpatches methods by patching them with zero patches. Fully unpatching is not supported. Be careful, unpatching is global</summary>
		/// <param name="harmonyID">The optional Harmony ID to restrict unpatching to a specific Harmony instance</param>
		/// <remarks>This method could be static if it wasn't for the fact that unpatching creates a new replacement method that contains your harmony ID</remarks>
		///
		public void UnpatchAll(string? harmonyID = null)
		{
			var originals = GetAllPatchedMethods().ToList(); // keep as is to avoid "Collection was modified"
			foreach (var original in originals)
			{
				var info = GetPatchInfo(original);
				if (info is not null && (harmonyID is null ? info.Owners.Count > 0 : info.Owners.Contains(harmonyID)))
					Unpatch(original, HarmonyPatchType.All, harmonyID ?? "*");
			}
		}

		/// <summary>Unpatches a method by patching it with zero patches. Fully unpatching is not supported. Be careful, unpatching is global</summary>
		/// <param name="original">The original method/constructor</param>
		/// <param name="type">The <see cref="HarmonyPatchType"/></param>
		/// <param name="harmonyID">The optional Harmony ID to restrict unpatching to a specific Harmony instance</param>
		///
		public void Unpatch(MethodBase original, HarmonyPatchType type, string harmonyID = "*")
		{
			var processor = CreateProcessor(original);
			_ = processor.Unpatch(type, harmonyID);
		}

		/// <summary>Unpatches a method by patching it with zero patches. Fully unpatching is not supported. Be careful, unpatching is global</summary>
		/// <param name="original">The original method/constructor</param>
		/// <param name="patch">The patch method as method to remove</param>
		///
		public void Unpatch(MethodBase original, MethodInfo patch)
		{
			var processor = CreateProcessor(original);
			_ = processor.Unpatch(patch);
		}

		/// <summary>Searches the current assembly for types with a specific category annotation and uses them to unpatch existing patches. Fully unpatching is not supported. Be careful, unpatching is global</summary>
		/// <param name="category">Name of patch category</param>
		/// <remarks>This method can pick the wrong assembly when its caller gets inlined or uses a tail call. Use <see cref="UnpatchCategory(Assembly, string)"/> and pass the assembly yourself</remarks>
		///
		[Obsolete("Automatic assembly detection can fail after inlining or tail calls. Use UnpatchCategory(Assembly, string) with an explicit assembly.")]
		[MethodImpl(MethodImplOptions.NoInlining)]
		public void UnpatchCategory(string category) => UnpatchCategory(Assembly.GetCallingAssembly(), category);

		/// <summary>Searches an assembly for HarmonyPatch-annotated classes/structs with a specific category annotation and uses them to unpatch existing patches. Fully unpatching is not supported. Be careful, unpatching is global</summary>
		/// <param name="assembly">The assembly</param>
		/// <param name="category">Name of patch category</param>
		///
		public void UnpatchCategory(Assembly assembly, string category)
		{
			var categoryCache = AssemblyCachedCategories.GetValue(assembly, BuildCategoryCache);
			if (categoryCache.TryGetValue(category, out var toPatch))
			{
				toPatch.Do(type => CreateClassProcessor(type).Unpatch());
			}
		}

		/// <summary>Test for patches from a specific Harmony ID</summary>
		/// <param name="harmonyID">The Harmony ID</param>
		/// <returns>True if patches for this ID exist</returns>
		///
		public static bool HasAnyPatches(string harmonyID)
		{
			return GetAllPatchedMethods()
				.Select(GetPatchInfo)
				.Any(info => info.Owners.Contains(harmonyID));
		}

		/// <summary>Gets patch information for a given original method</summary>
		/// <param name="method">The original method/constructor</param>
		/// <returns>The patch information, or null if Harmony has no patch information for the method</returns>
		///
		public static Patches? GetPatchInfo(MethodBase method) => PatchProcessor.GetPatchInfo(method);

		/// <summary>Gets the methods this instance has patched</summary>
		/// <returns>An enumeration of original methods/constructors</returns>
		///
		public IEnumerable<MethodBase> GetPatchedMethods()
		{
			return GetAllPatchedMethods()
				.Where(original => GetPatchInfo(original).Owners.Contains(Id));
		}

		/// <summary>Gets all patched original methods in the appdomain</summary>
		/// <returns>An enumeration of patched original methods/constructors</returns>
		///
		public static IEnumerable<MethodBase> GetAllPatchedMethods() => PatchProcessor.GetAllPatchedMethods();

		/// <summary>Gets the original method from a given replacement method</summary>
		/// <param name="replacement">A replacement method (patched original method)</param>
		/// <returns>The original method/constructor or <c>null</c> if not found</returns>
		///
		public static MethodBase GetOriginalMethod(MethodInfo replacement)
		{
			if (replacement == null) throw new ArgumentNullException(nameof(replacement));
			return HarmonySharedState.GetRealMethod(replacement, useReplacement: false);
		}

		/// <summary>Tries to get the method from a stackframe including dynamic replacement methods</summary>
		/// <param name="frame">The <see cref="StackFrame"/></param>
		/// <returns>For normal frames, <c>frame.GetMethod()</c> is returned. For frames containing patched methods, the replacement method is returned or <c>null</c> if no method can be found</returns>
		///
		public static MethodBase? GetMethodFromStackframe(StackFrame frame)
		{
			if (frame == null) throw new ArgumentNullException(nameof(frame));
			return HarmonySharedState.GetStackFrameMethod(frame, useReplacement: true);
		}

		/// <summary>Gets the original method from the stackframe and uses original if method is a dynamic replacement</summary>
		/// <param name="frame">The <see cref="StackFrame"/></param>
		/// <returns>The original method from that stackframe</returns>
		public static MethodBase? GetOriginalMethodFromStackframe(StackFrame frame)
		{
			if (frame == null) throw new ArgumentNullException(nameof(frame));
			return HarmonySharedState.GetStackFrameMethod(frame, useReplacement: false);
		}

		/// <summary>Gets Harmony version for all active Harmony instances</summary>
		/// <param name="currentVersion">[out] The current Harmony version</param>
		/// <returns>A dictionary containing assembly versions keyed by Harmony IDs</returns>
		///
		public static Dictionary<string, Version> VersionInfo(out Version currentVersion)
			=> PatchProcessor.VersionInfo(out currentVersion);

#nullable restore annotations

		/// <summary>Sets a MonoMod switch value (e.g., "DMDDebug", "DMDDumpTo")</summary>
		/// <param name="name">The switch name</param>
		/// <param name="value">The value to set (bool, string, etc.)</param>
		///
		public static void SetSwitch(string name, object value)
			=> MonoMod.Switches.SetSwitchValue(name, value);

		/// <summary>Clears a MonoMod switch value</summary>
		/// <param name="name">The switch name</param>
		///
		public static void ClearSwitch(string name)
			=> MonoMod.Switches.ClearSwitchValue(name);

		/// <summary>Tries to get a MonoMod switch value</summary>
		/// <param name="name">The switch name</param>
		/// <param name="value">The switch value if found</param>
		/// <returns>True if the switch was found, false otherwise</returns>
		///
		public static bool TryGetSwitch(string name, out object value)
			=> MonoMod.Switches.TryGetSwitchValue(name, out value);

		/// <summary>Tries to determine if a MonoMod switch is enabled</summary>
		/// <param name="name">The switch name</param>
		/// <param name="isEnabled">True if the switch is enabled, false otherwise</param>
		/// <returns>True if the switch enablement state could be determined, false otherwise</returns>
		///
		public static bool TryIsSwitchEnabled(string name, out bool isEnabled)
			=> MonoMod.Switches.TryGetSwitchEnabled(name, out isEnabled);
	}
}
