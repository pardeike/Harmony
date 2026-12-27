using HarmonyLib;
using HarmonyLib.BUTR.Extensions;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

static class Program
{
	interface ITarget { int Virtual(int x); }
	class Target(int n) : ITarget
	{
		[MethodImpl(MethodImplOptions.NoInlining)]
		public static int Static(int x) => x + 1;
		[MethodImpl(MethodImplOptions.NoInlining)]
		public int Add(int x) => n + x;
		[MethodImpl(MethodImplOptions.NoInlining)]
		public virtual int Virtual(int x) => x + 3;
		[MethodImpl(MethodImplOptions.NoInlining)]
		public static int Update(ref int x, out int y) { y = ++x + 1; return y + 1; }
	}
	sealed class Child() : Target(2)
	{
		[MethodImpl(MethodImplOptions.NoInlining)]
		public override int Virtual(int x) => x + 4;
	}
	struct Value
	{
		[MethodImpl(MethodImplOptions.NoInlining)]
		public int Add(int x) => x + 5;
	}
	delegate int Update(ref int x, out int y);

	static readonly Func<long> Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
		typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread") ?? throw new NotSupportedException("No allocation counter"));
	const int Samples = 7, Builds = 200, Calls = 500000;
	static Delegate retained;
	static long checksum;

	static int Main()
	{
		try { Run(); return 0; }
		catch (Exception error) { Console.Error.WriteLine(error); return 1; }
	}

	static void Run()
	{
		CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
		if (IntPtr.Size != 8) throw new InvalidOperationException("Run the x64 benchmark.");
		Console.WriteLine($"runtime={Environment.Version} mono={Type.GetType("Mono.Runtime") != null} bits={IntPtr.Size * 8} samples={Samples} builds={Builds} calls={Calls}");
		Console.WriteLine("case,strategy,build_ns,build_bytes,call_ns,call_bytes");
		var obj = new Child();
		var add = typeof(Target).GetMethod(nameof(Target.Add));
		var virt = typeof(Target).GetMethod(nameof(Target.Virtual));
		Method<Func<int, int>>("static", typeof(Target).GetMethod(nameof(Target.Static)), null, (f, i) => f(i), 8);
		Method<Func<Target, int, int>>("open", add, null, (f, i) => f(obj, i), 9);
		Method<Func<int, int>>("bound", add, obj, (f, i) => f(i), 9);
		Method<Func<Target, int, int>>("virtual", virt, null, (f, i) => f(obj, i), 11);
		Method<Func<int, int>>("bound-virtual", virt, obj, (f, i) => f(i), 11);
		Method<Func<ITarget, int, int>>("interface", typeof(ITarget).GetMethod(nameof(ITarget.Virtual)), null, (f, i) => f(obj, i), 11);
		var valueMethod = typeof(Value).GetMethod(nameof(Value.Add));
		Method<Func<Value, int, int>>("struct", valueMethod, null, (f, i) => f(default, i), 12);
		Method<Update>("ref-out", typeof(Target).GetMethod(nameof(Target.Update)), null, (f, i) => f(ref i, out var y) + i + y, 27);
		var ctor = typeof(Target).GetConstructor([typeof(int)]);
		Compare<Func<int, Target>>("constructor", () => AccessTools.ConstructorDelegate<Func<int, Target>>(ctor),
			() => AccessTools2.GetDelegate<Func<int, Target>>(ctor, false), (f, i) => f(i).Add(0), 7);

		// An expression call still dispatches to Child. It cannot replace a non-virtual call.
		var direct = AccessTools.MethodDelegate<Func<int, int>>(virt, obj, false, null);
		var compiled = AccessTools2.GetDelegate<Func<int, int>>(obj, virt, false);
		if (direct(7) != 10 || compiled(7) != 11) throw new InvalidOperationException("Check non-virtual dispatch again.");
		var invalid = typeof(Target).GetMethod(nameof(Target.Static));
		try
		{
			AccessTools.MethodDelegate<Func<string>>(invalid);
			throw new InvalidOperationException("Expected incompatible signature rejection");
		}
		catch (ArgumentException) { }
		if (AccessTools2.GetDelegate<Func<string>>(invalid, false) != null) throw new InvalidOperationException("Expected null");
		GC.KeepAlive(retained);
		Console.WriteLine($"verified checksum={checksum}");
	}

	static void Method<T>(string name, MethodInfo method, object target, Func<T, int, int> invoke, int expected) where T : Delegate
		=> Compare(name, () => AccessTools.MethodDelegate<T>(method, target), () => AccessTools2.GetDelegate<T>(target, method, false), invoke, expected);

	static void Compare<T>(string name, Func<T> harmony, Func<T> expression, Func<T, int, int> invoke, int expected) where T : Delegate
	{
		var a = harmony();
		var b = expression();
		if (a == null || b == null || invoke(a, 7) != expected || invoke(b, 7) != expected)
			throw new InvalidOperationException("Behavior mismatch for " + name);
		foreach (var pair in new[] { harmony, expression })
		{
			var cached = pair();
			void Build(int count) { for (var i = 0; i < count; i++) retained = pair(); }
			void Call(int count)
			{
				long sum = 0;
				for (var i = 0; i < count; i++) sum += invoke(cached, i);
				checksum += sum;
			}
			Build(20);
			Call(50000);
			Console.WriteLine($"{name},{(pair == harmony ? "Harmony" : "BUTR")},{Measure(Build, Builds)},{Measure(Call, Calls)}");
		}
	}

	static string Measure(Action<int> run, int count)
	{
		var times = new double[Samples];
		var bytes = new double[Samples];
		for (var sample = 0; sample < Samples; sample++)
		{
			var before = Allocated();
			var start = Stopwatch.GetTimestamp();
			run(count);
			var ticks = Stopwatch.GetTimestamp() - start;
			bytes[sample] = (Allocated() - before) / (double)count;
			times[sample] = ticks * 1e9 / Stopwatch.Frequency / count;
		}
		Array.Sort(times);
		Array.Sort(bytes);
		return $"{times[Samples / 2]:F2},{bytes[Samples / 2]:F2}";
	}
}
