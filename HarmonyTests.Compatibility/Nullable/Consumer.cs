using HarmonyLib;
using System.Linq.Expressions;
using System.Reflection;

static class Consumer
{
#if CHECK_NULL_INFIX
	[HarmonyInfix(null, "Read")]
	static void AmbiguousType() { }
#endif

	static void Check(Type? type, string? name, MethodInfo known, HarmonyMethod patch)
	{
		var method = AccessTools.Method(type, name, null, null);
		if (method != null)
			_ = Harmony.GetPatchInfo(method)?.Owners;
		_ = type.Field(name)?.Name;
		_ = AccessTools.GetDeclaredMethods(type).Count;
		_ = AccessTools.GetTypes([null, "item"]).Length;
		_ = AccessTools.FindIncludingBaseTypes(typeof(string), t => t.GetMethod("Missing"))?.Name;
		_ = new HarmonyMethod(known, 0, null, null).method?.Name;
		_ = SymbolExtensions.GetConstructorInfo(() => new List<int>()).Name;
#if CHECK_WARNINGS
		_ = AccessTools.Method(typeof(string), "Missing").Name;
		_ = typeof(string).Property("Missing").Name;
		_ = Harmony.GetPatchInfo(known).Owners;
		_ = patch.method.Name;
		_ = new Harmony("example").Patch(known, prefix: patch).Name;
		_ = new Harmony("example").CreateProcessor(known).Patch().Name;
		_ = AccessTools.Constructor(typeof(string)).Name;
		_ = AccessTools.FindIncludingBaseTypes(typeof(string), t => t.GetMethod("Missing")).Name;
#endif
		Expression<Func<string, int>> selector = text => text.Length;
		_ = SymbolExtensions.GetPropertyInfo((LambdaExpression)selector);
		_ = SymbolExtensions.GetPropertyInfoFor(selector);
#if CHECK_BINDING
		_ = SymbolExtensions.GetPropertyInfo(selector);
#endif
	}
}
