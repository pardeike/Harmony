using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public static class SharedStateProbe
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static int Target(int value) => value * 2;
	public static void Prefix(ref int value) => value++;
	public static void Postfix(ref int __result) => __result += 10;

	public static void Run()
	{
		var path = Environment.GetEnvironmentVariable("CURRENT_HARMONY");
		if (Environment.GetEnvironmentVariable("HARMONY_THIN") == "1")
			AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
			{
				var file = Path.Combine(Path.GetDirectoryName(path), new AssemblyName(args.Name).Name + ".dll");
				return File.Exists(file) ? Assembly.LoadFrom(file) : null;
			};
		var bytes = File.ReadAllBytes(path);
		var a = Assembly.Load(bytes);
		var b = Assembly.Load(bytes);
		if (a == b) throw new Exception("Unity unified the two copies.");
		using var gate = new Barrier(2);
		Task<object> Start(Assembly assembly) => Task.Factory.StartNew(() =>
		{
			if (!gate.SignalAndWait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Startup barrier");
			return State(assembly);
		}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
		var left = Start(a);
		var right = Start(b);
		if (!Task.WaitAll(new Task[] { left, right }, TimeSpan.FromSeconds(30))) throw new TimeoutException("Shared state startup");
		var first = left.Result;
		var second = right.Result;
		if (!ReferenceEquals(first, second) || first == null) throw new Exception("Independent patch dictionaries.");
		var third = Assembly.Load(bytes);
		if (third == a || third == b || !ReferenceEquals(first, State(third))) throw new Exception("Late copy failed.");
		if (AppDomain.CurrentDomain.GetAssemblies().Count(item => item.GetName().Name == "HarmonySharedState") != 1)
			throw new Exception("Expected exactly one shared assembly.");
		Debug.Log("SharedStateProbe: three engines share one dictionary");
		var target = typeof(SharedStateProbe).GetMethod(nameof(Target));
		Check(6);
		Install(a, "first", target, nameof(Prefix), true);
		Check(8);
		Install(b, "second", target, nameof(Postfix), false);
		Check(18);
		Debug.Log("SharedStateProbe: passed");
	}

	static object State(Assembly assembly)
	{
		var type = assembly.GetType("HarmonyLib.HarmonySharedState", true);
		return type.GetField("state", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
	}

	static void Install(Assembly assembly, string owner, MethodInfo target, string name, bool prefix)
	{
		var harmony = assembly.GetType("HarmonyLib.Harmony", true);
		var instance = Activator.CreateInstance(harmony, owner);
		var method = assembly.GetType("HarmonyLib.HarmonyMethod", true);
		var patch = Activator.CreateInstance(method, typeof(SharedStateProbe).GetMethod(name));
		harmony.GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5)
			.Invoke(instance, new[] { target, prefix ? patch : null, prefix ? null : patch, null, null });
	}

	static void Check(int expected)
	{
		var result = Target(3);
		if (result != expected) throw new Exception($"Expected {expected}, got {result}.");
	}
}
