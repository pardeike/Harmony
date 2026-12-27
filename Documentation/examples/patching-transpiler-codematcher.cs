namespace patching_transpiler_codematcher
{
	using HarmonyLib;
	using System.Collections.Generic;
	using System.Reflection;
	using System.Reflection.Emit;

	public class SimpleMatching
	{
		// <selection>
		static void FindInventoryCode(CodeMatcher matcher)
		{
			var constructor = SymbolExtensions.GetConstructorInfo(() => new List<string>(10));
			var getter = SymbolExtensions.GetPropertyGetter<List<string>, string>(items => items[0]);

			matcher.MatchStartForward(CodeMatch.Calls(constructor))
				.MatchStartForward(CodeMatch.Calls(getter));
		}
		// </selection>

		// <replacement>
		[HarmonyPatch]
		public static class DamageHandler_Apply_Patch
		{
			// See "Auxiliary methods"
			static IEnumerable<MethodBase> TargetMethods()
			{
				var result = new List<MethodBase>();
				// ... (targeting all DamageHandler.Apply derived)
				return result;
			}

			static void MyDeathHandler(DamageHandler handler, Player player)
			{
				// ...
			}

			static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions /*, ILGenerator generator*/)
			{
				// Without ILGenerator, the CodeMatcher will not be able to create labels
				var codeMatcher = new CodeMatcher(instructions /*, ILGenerator generator*/);

				codeMatcher.MatchStartForward(
						CodeMatch.Calls(() => default(DamageHandler).Kill(default))
					)
					.ThrowIfInvalid("Could not find call to DamageHandler.Kill")
					.Set(OpCodes.Call, SymbolExtensions.GetMethodInfo(() => MyDeathHandler(default, default)));

				return codeMatcher.Instructions();
			}
		}
		// </replacement>

		[HarmonyPatch]
		public static class DamageHandler_Apply_Patch_Alternative
		{
			static IEnumerable<MethodBase> TargetMethods() => [];

			static void MyDeathHandler(DamageHandler handler, Player player) { }

			static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions /*, ILGenerator generator*/)
			{
				var codeMatcher = new CodeMatcher(instructions /*, ILGenerator generator*/);

				//  <replacement_alt>
				codeMatcher.Start().ThrowIfNotMatchForward("Could not find call to DamageHandler.Kill",
						CodeMatch.Calls(() => default(DamageHandler).Kill(default))
					)
					.MatchStartForward(CodeMatch.Calls(() => default(DamageHandler).Kill(default)))
					.Set(OpCodes.Call, SymbolExtensions.GetMethodInfo(() => MyDeathHandler(default, default)));
				// </replacement_alt>
				return codeMatcher.Instructions();
			}
		}

		class Player { }

		class DamageHandler
		{
			public void Apply(Player player) { }

			public void Kill(Player player) { }
		}

	}

	public class CheckMatcherMatching
	{
		// <check_matcher>
		[HarmonyPatch]
		public static class DamageHandler_Apply_Patch
		{
			static IEnumerable<MethodBase> TargetMethods()
			{
				var result = new List<MethodBase>();
				// ... (targeting all DamageHandler.Apply derived)
				return result;
			}

			static void MyDeathHandler(DamageHandler handler, Player player)
			{
				// ...
			}

			static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions /*, ILGenerator generator*/)
			{
				var codeMatcher = new CodeMatcher(instructions /*, ILGenerator generator*/);
				codeMatcher.MatchStartForward(
						CodeMatch.Calls(() => default(DamageHandler).Kill(default))
					);

				if (codeMatcher.IsValid)
				{
					codeMatcher.Set(OpCodes.Call, SymbolExtensions.GetMethodInfo(() => MyDeathHandler(default, default)));
				}

				codeMatcher.Start();
				// Other match...

				return codeMatcher.Instructions();
			}
		}
		// </check_matcher>

		class Player { }

		class DamageHandler
		{
			public void Apply(Player player) { }

			public void Kill(Player player) { }
		}

	}

	public class RepeatMatching
	{
		// <repeat>
		[HarmonyPatch]
		public static class DamageHandler_Apply_Patch
		{
			static IEnumerable<MethodBase> TargetMethods()
			{
				var result = new List<MethodBase>();
				// ... (targeting all DamageHandler.Apply derived)
				return result;
			}

			static void MyDeathHandler(DamageHandler handler, Player player)
			{
				// ...
			}

			static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions /*, ILGenerator generator*/)
			{
				var codeMatcher = new CodeMatcher(instructions /*, ILGenerator generator*/);
				codeMatcher.MatchStartForward(
						CodeMatch.Calls(() => default(DamageHandler).Kill(default))
					)
					// Only take the last Matching condition.
					.Repeat(matchAction: cm =>
					{
						cm.SetAndAdvance(OpCodes.Call, SymbolExtensions.GetMethodInfo(() => MyDeathHandler(default, default)));
					});

				return codeMatcher.Instructions();
			}
		}
		// </repeat>

		class Player { }

		class DamageHandler
		{
			public void Apply(Player player) { }

			public void Kill(Player player) { }
		}

	}
}
