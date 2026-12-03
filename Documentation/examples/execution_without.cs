namespace Execution_Without
{
	class Code
	{
		// <example>

		// while patching, the method ModifiedOriginal is created by chaining
		// all transpilers. This happens only once when you patch, not during runtime
		//
		// var codes = GetCodeFromOriginal(originalMethod);
		// codes = Transpiler1(codes);
		// codes = Transpiler2(codes);
		// codes = Transpiler3(codes);
		// static ModifiedOriginal = GenerateDynamicMethod(codes);

		static R ReplacementMethod(T optionalThisArgument, params object[] arguments)
		{
			R result = default;
			var run = true;

			// Harmony separates all Prefix patches into those that can change the
			// result or the execution of the original and those that cannot.
			// Lets call the second group "SimplePrefix" and add a number to
			// all prefixes that indicates their sort order after applying
			// priorities to them:

			SimplePrefix1(arguments);
			if (run) run = Prefix2();
			SimplePrefix3(arguments);
			SimplePrefix4(arguments);
			// Prefix5 returns void, but its ref parameters could affect the original
			if (run) Prefix5(ref someArgument, ref result);
			// ...

			if (run) result = ModifiedOriginal(arguments);

			// postfixes that return void run first, pass-through postfixes after them
			Postfix1(ref result);
			Postfix3();
			result = Postfix2(result, arguments);
			// ...

			return result;
		}
		// </example>

		class T { }
		class R { }
		static int someArgument;

		static void SimplePrefix1(params object[] arguments) { }
		static bool Prefix2() => true;
		static void SimplePrefix3(params object[] arguments) { }
		static void SimplePrefix4(params object[] arguments) { }
		static void Prefix5(ref int i, ref R r) { }
		static R ModifiedOriginal(params object[] arguments) => null;
		static void Postfix1(ref R r) { }
		static R Postfix2(R r, params object[] arguments) => r;
		static void Postfix3() { }
	}
}
