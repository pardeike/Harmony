namespace Basics
{
	// <import>
	using HarmonyLib;
	// </import>

	using System.Reflection;

	public class Example
	{
		static void Main_Example()
		{
			// <create>
			var harmony = new Harmony("com.company.project.product");
			// </create>

			// <debug>
			Harmony.DEBUG = true;
			// </debug>

			// <log>
			FileLog.Log("something");
			// or buffered:
			FileLog.LogBuffered("A");
			FileLog.LogBuffered("B");
			FileLog.FlushBuffer(); /* don't forget to flush */
			// </log>

			// <patch_annotation>
			var assembly = Assembly.GetExecutingAssembly();
			harmony.PatchAll(assembly);
			// </patch_annotation>

			void PatchManual()
			{
				// <patch_manual>
				// add null checks to the following lines, they are omitted for clarity
				// when possible, don't use string and instead use nameof(...)
				var original = typeof(TheClass).GetMethod("TheMethod");
				var prefix = typeof(MyPatchClass1).GetMethod("SomeMethod");
				var postfix = typeof(MyPatchClass2).GetMethod("SomeMethod");

				harmony.Patch(original, new HarmonyMethod(prefix), new HarmonyMethod(postfix));

				// You can use named arguments to specify certain patch types only, for example:
				// harmony.Patch(original, postfix: new HarmonyMethod(postfix));
				// harmony.Patch(original, prefix: new HarmonyMethod(prefix), transpiler: new HarmonyMethod(transpiler));
				// </patch_manual>

				// <patch_method>
				var harmonyPostfix = new HarmonyMethod(postfix)
				{
					priority = Priority.Low,
					before = ["that.other.harmony.user"]
				};
				// </patch_method>
			}
			PatchManual();

			// <patch_getall>
			var originalMethods = Harmony.GetAllPatchedMethods();
			foreach (var method in originalMethods) { }
			// </patch_getall>

			// <patch_get>
			var myOriginalMethods = harmony.GetPatchedMethods();
			foreach (var method in myOriginalMethods) { }
			// </patch_get>

			void PatchInfo()
			{
				// <patch_info>
				// get the MethodBase of the original
				var original = typeof(TheClass).GetMethod("TheMethod");

				// retrieve all patches
				var patches = Harmony.GetPatchInfo(original);
				if (patches is null) return; // not patched

				// get a summary of all different Harmony ids involved
				FileLog.Log("all owners: " + string.Join(", ", [.. patches.Owners]));

				// get info about all Prefixes (same for Postfixes, Transpilers and Finalizers)
				foreach (var patch in patches.Prefixes)
				{
					FileLog.Log("index: " + patch.index);
					FileLog.Log("owner: " + patch.owner);
					FileLog.Log("patch method: " + patch.PatchMethod);
					FileLog.Log("priority: " + patch.priority);
					FileLog.Log("before: " + string.Join(", ", patch.before));
					FileLog.Log("after: " + string.Join(", ", patch.after));
				}
				// </patch_info>
			}
			PatchInfo();

			// <patch_has>
			if (Harmony.HasAnyPatches("their.harmony.id")) { }
			// </patch_has>

			// <version>
			var dict = Harmony.VersionInfo(out var myVersion);
			FileLog.Log("My version: " + myVersion);
			foreach (var entry in dict)
			{
				var id = entry.Key;
				var version = entry.Value;
				FileLog.Log("Mod " + id + " references Harmony version " + version);
			}
			// </version>
		}

		void Unpatch()
		{
			// <unpatch>
			// use the same id that you applied your patches with
			var harmony = new Harmony("com.company.project.product");

			// only the patches that one specific Harmony id did (here: your own):
			harmony.UnpatchAll(harmony.Id);

			// or every patch on every method ever patched (including others patches):
			// harmony.UnpatchAll();
			// </unpatch>

			// <unpatch_one>
			var original = typeof(TheClass).GetMethod("TheMethod");

			// all your prefixes on the original method:
			harmony.Unpatch(original, HarmonyPatchType.Prefix, harmony.Id);

			// or only one specific patch:
			// var patch = typeof(MyPatchClass1).GetMethod("SomeMethod");
			// harmony.Unpatch(original, patch);

			// all patches from another Harmony user on the original method:
			// harmony.Unpatch(original, HarmonyPatchType.All, "their.harmony.id");

			// all prefixes on the original method, no matter who added them:
			// harmony.Unpatch(original, HarmonyPatchType.Prefix);
			// </unpatch_one>
		}

		// <target_method>
		[HarmonyPatch] // at least one Harmony annotation makes Harmony not skip this patch class when calling PatchAll()
		class MyPatch
		{
			// here, inside the patch class, you can place the auxiliary patch methods
			// for example TargetMethod:

			public static MethodBase TargetMethod()
			{
				// use normal reflection or helper methods in <AccessTools> to find the method/constructor
				// you want to patch and return its MethodInfo/ConstructorInfo
				//
				var type = AccessTools.FirstInner(typeof(TheClass), t => t.Name.Contains("Stuff"));
				return AccessTools.FirstMethod(type, method => method.Name.Contains("SomeMethod"));
			}

			// your patches
			public static void Prefix()
			{
				// ...
			}
		}
		// </target_method>

		class TheClass { }
		class MyPatchClass1 { }
		class MyPatchClass2 { }

		public static MethodInfo transpiler;
	}
}
