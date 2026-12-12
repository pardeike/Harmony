#if NET11_0_OR_GREATER
using HarmonyLib;
using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TestLibrary;

public static class RuntimeAsyncTarget
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<int> Original(int value)
	{
		await Task.Yield();
		return value + 1;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<int> Call(int value) => await Original(value);

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<int> TwoSites(int value, Task gate)
	{
		var first = Math.Abs(value);
		await gate.ConfigureAwait(false);
		return Math.Abs(first);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<int> LiveLocals(int input, Task<int> first, ValueTask<int> second)
	{
		var number = Math.Abs(input);
		var text = new string('x', number);
		var pair = (number, input);
		var delta = await first.ConfigureAwait(false);
		var scale = await second.ConfigureAwait(false);
		return (pair.number + delta) * scale + pair.input + text.Length;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<int> NativeCaller(int value, Task gate) => await TwoSites(value, gate);

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task Wait(Task gate) => await gate;
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async ValueTask WaitValue(Task gate) => await gate;
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async ValueTask<int> Value(Task gate) { await gate; return 13; }
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<Assembly> AssemblyAfter(Task gate) { await gate; return Assembly.GetExecutingAssembly(); }
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<T> Generic<T>(Task<T> gate) => await gate;
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<int> Protected(Task gate, bool failEarly)
	{
		if (failEarly) throw new InvalidOperationException("early");
		try { await gate; return 5; }
		catch (ArgumentException) { return -1; }
		finally { GC.KeepAlive(gate); }
	}
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<Task<int>> Nested(Task gate, Task<int> inner) { await gate; return inner; }
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async ValueTask<int> CallValue(Task gate) => await Value(gate);
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task HostOnly(Task gate) => await gate;
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<int> ReadContext(Task gate, AsyncLocal<int> ambient) { await gate; return ambient.Value; }
}

public interface INativeReceiver
{
	Task<int> Run(Task gate);
}

public static class NativeGenericReceiver<T>
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<T> Run(Task<T> gate) => await gate;
}

public class NativeReceiver(int number) : INativeReceiver
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public virtual async Task<int> Run(Task gate) { await gate; return number; }
}

public struct NativeValueReceiver(int number)
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public readonly async Task<int> Run(Task gate) { await gate; return number; }
}

public static class NativeInlineCallback
{
#pragma warning disable CS1998
	[HarmonyInline]
	public static async Task<int> Constant(Task<int> previous) => 731;
#pragma warning restore CS1998
}

public static class OrdinaryTaskTarget
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static Task<int> Ordinary(int value) => Task.FromResult(value + 1);

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<int> NativeCaller(int value) => await Ordinary(value);

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<int> NativeCallerConfigureAwait(int value) => await Ordinary(value).ConfigureAwait(false);
}

// Nothing calls these before a patch is installed, so the runtime compiles the async variant after the detour.
public static class ColdTaskTarget
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static Task<int> Ordinary(int value) => Task.FromResult(value + 1);

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<int> NativeCaller(int value) => await Ordinary(value);
}

public class OrdinaryVirtualBase
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public virtual Task<int> Compute(int value) => Task.FromResult(value + 1);
}

public sealed class OrdinaryVirtualDerived : OrdinaryVirtualBase
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public override Task<int> Compute(int value) => Task.FromResult(value + 2);
}

public static class OrdinaryVirtualCaller
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static async Task<int> NativeVirtualCaller(OrdinaryVirtualBase target, int value) => await target.Compute(value);
}
#endif
