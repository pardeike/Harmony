#if NET11_0_OR_GREATER
using HarmonyLib;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using System.Threading;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Threading.Tasks.Sources;
using TestLibrary;

namespace HarmonyLibTests.Patching
{
	[TestFixture, NonParallelizable]
	public class RuntimeAsync : TestLogger
	{
		static void Postfix(ref Task<int> __result) => __result = Task.FromResult(42);
		static void Prefix() { }
		[MethodImpl(MethodImplOptions.NoInlining)]
		static async Task<int> CompilerAsync(int value) { await Task.Yield(); return value + 1; }
		[MethodImpl(MethodImplOptions.NoInlining)]
		static Task<int> TaskReturning(int value) => Task.FromResult(value + 1);
		[MethodImpl(MethodImplOptions.NoInlining)]
		static Task<int> Standin(int value) => throw new NotImplementedException();

		static MethodInfo Target(string name) => AccessTools.DeclaredMethod(typeof(RuntimeAsyncTarget), name);
		// The host tests load TestLibrary twice. Select an operation with one module identity.
		static readonly MethodInfo absoluteValue = typeof(Math).GetMethod(nameof(Math.Abs), [typeof(int)]);
		static HarmonyMethod Fix(string name) => new(typeof(RuntimeAsync), name);
		static Task<int> supplied;
		static int callbacks, transforms;
		static bool Skip(ref Task<int> __result) { __result = supplied; return false; }
		static void Count(Task<int> __result) { Assert.That(__result, Is.Not.Null); callbacks++; }
		static void Increase(ref int __result) => __result++;
		static void Persist(ref int __result, [HarmonyOuter, HarmonyArgument("sum", ArgumentMode.Persistent)] ref int sum)
		{
			sum += __result;
			__result += sum;
		}
		static IEnumerable<CodeInstruction> Transform(IEnumerable<CodeInstruction> codes, MethodBase original)
		{
			transforms++;
			Assert.That(original, Is.EqualTo(Target(nameof(RuntimeAsyncTarget.TwoSites))));
			var list = codes.ToList();
			Assert.That(list.Count(code => code.Calls(absoluteValue)), Is.EqualTo(2));
			return list;
		}
		static HarmonyMethod Site(string name) => new(Fix(name).method)
		{ innerMethod = new InnerMethod(absoluteValue), infixOuterBody = InfixOuterBody.Auto };

		[Test]
		public void Native_skip_returns_the_exact_task_and_reaches_both_callers()
		{
			var original = Target(nameof(RuntimeAsyncTarget.TwoSites));
			Assert.That(original.GetMethodImplementationFlags().HasFlag(MethodImplAttributes.Async), Is.True);
			var h = new Harmony("test.runtime.async.skip");
			var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			supplied = gate.Task;
			try
			{
				var replacement = h.Patch(original, prefix: Fix(nameof(Skip)));
				Assert.That(replacement.CreateDelegate<Func<int, Task, Task<int>>>()(1, Task.CompletedTask), Is.SameAs(supplied));
				Assert.That(RuntimeAsyncTarget.TwoSites(2, Task.CompletedTask), Is.SameAs(supplied));
				var native = RuntimeAsyncTarget.NativeCaller(3, Task.CompletedTask);
				Assert.That(native.IsCompleted, Is.False);
				gate.SetResult(41);
				Assert.That(native.GetAwaiter().GetResult(), Is.EqualTo(41));
			}
			finally { h.UnpatchAll(h.Id); supplied = null; }
		}

		[TestCase(true)]
		[TestCase(false)]
		public void Owners_compose_at_call_and_body_and_unpatch_in_either_order(bool removeCallFirst)
		{
			var target = Target(nameof(RuntimeAsyncTarget.TwoSites));
			var call = new Harmony("test.native.call");
			var body = new Harmony("test.native.body");
			transforms = callbacks = 0;
			var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			try
			{
				var native = body.CreateProcessor(target).AddTranspiler(Fix(nameof(Transform))).AddInnerPostfix(Site(nameof(Persist))).Patch();
				Assert.That(native.GetMethodImplementationFlags().HasFlag(MethodImplAttributes.Async), Is.True);
				call.Patch(target, postfix: Fix(nameof(Count)));
				Assert.That(transforms, Is.EqualTo(2));
				var pending = RuntimeAsyncTarget.NativeCaller(5, gate.Task);
				Assert.That(callbacks, Is.EqualTo(1));
				Assert.That(pending.IsCompleted, Is.False);
				HarmonyLib.MethodBodyPatching.Rebuild(target);
				(removeCallFirst ? call : body).UnpatchAll(removeCallFirst ? call.Id : body.Id);
				Assert.That(Harmony.GetPatchInfo(target).Owners, Is.EquivalentTo(new[] { removeCallFirst ? body.Id : call.Id }));
				Assert.That(RuntimeAsyncTarget.TwoSites(3, Task.CompletedTask).Result, Is.EqualTo(removeCallFirst ? 15 : 3));
				gate.SetResult();
				Assert.That(pending.Result, Is.EqualTo(25));
				Assert.That(callbacks, Is.EqualTo(removeCallFirst ? 1 : 2));
			}
			finally { gate.TrySetResult(); call.UnpatchAll(call.Id); body.UnpatchAll(body.Id); }
			Assert.That(RuntimeAsyncTarget.TwoSites(4, Task.CompletedTask).Result, Is.EqualTo(4));
		}

		// dotnet/runtime#138991: the JIT must save both reference and value locals at suspension.
		[Test]
		public void Live_locals_survive_two_suspensions_in_the_original_and_patched_body()
		{
			static int Run()
			{
				var first = new TaskCompletionSource<int>();
				var second = new SingleUse();
				var pending = RuntimeAsyncTarget.LiveLocals(-4, first.Task, second.Value);
				Assert.That(pending.IsCompleted, Is.False);
				first.SetResult(3);
				Assert.That(second.registered.Task.Wait(TimeSpan.FromSeconds(5)), Is.True);
				Assert.That(pending.IsCompleted, Is.False);
				second.Complete(7);
				return pending.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
			}

			Assert.That(Run(), Is.EqualTo(49));
			var harmony = new Harmony("test.native.locals");
			try
			{
				var target = Target(nameof(RuntimeAsyncTarget.LiveLocals));
				harmony.CreateProcessor(target).AddInnerPostfix(Site(nameof(Increase))).Patch();
				Assert.That(Run(), Is.EqualTo(57));
			}
			finally { harmony.UnpatchAll(harmony.Id); }
			Assert.That(Run(), Is.EqualTo(49));
		}

		[Test]
		public void Native_inline_hint_falls_back_to_call()
		{
			var callback = AccessTools.DeclaredMethod(typeof(NativeInlineCallback), nameof(NativeInlineCallback.Constant));
			Assert.That(callback.GetMethodImplementationFlags().HasFlag(MethodImplAttributes.Async), Is.True);
			Assert.That(HarmonyLib.InfixInlining.TryInline(callback, PatchProcessor.CreateILGenerator(), out _), Is.False);
		}

		[Test]
		public void Awaitable_shapes_and_executing_assembly_survive_real_suspension()
		{
			var h = new Harmony("test.native.shapes");
			var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			try
			{
				foreach (var name in new[] { nameof(RuntimeAsyncTarget.Wait), nameof(RuntimeAsyncTarget.WaitValue), nameof(RuntimeAsyncTarget.Value), nameof(RuntimeAsyncTarget.AssemblyAfter) })
					h.Patch(Target(name), prefix: Fix(nameof(Prefix)));
				var task = RuntimeAsyncTarget.Wait(gate.Task);
				var value = RuntimeAsyncTarget.WaitValue(gate.Task);
				var result = RuntimeAsyncTarget.Value(gate.Task);
				var assembly = RuntimeAsyncTarget.AssemblyAfter(gate.Task);
				Assert.That(task.IsCompleted || value.IsCompleted || result.IsCompleted || assembly.IsCompleted, Is.False);
				gate.SetResult();
				task.GetAwaiter().GetResult();
				value.GetAwaiter().GetResult();
				Assert.That(result.GetAwaiter().GetResult(), Is.EqualTo(13));
				Assert.That(assembly.Result, Is.SameAs(typeof(RuntimeAsyncTarget).Assembly));
			}
			finally { gate.TrySetResult(); h.UnpatchAll(h.Id); }
		}

		static bool SkipBody() => false;
		static void ThrowFromCall() => throw new ApplicationException("postfix");
		static Exception callFailure;
		static Exception CatchCall(Exception __exception) { callFailure = __exception; return null; }

		[Test]
		public void Defaults_and_callback_exceptions_follow_the_ordinary_call_contract()
		{
			var h = new Harmony("test.native.defaults");
			try
			{
				h.Patch(Target(nameof(RuntimeAsyncTarget.Value)), prefix: Fix(nameof(SkipBody)));
				Assert.That(RuntimeAsyncTarget.Value(Task.CompletedTask).Result, Is.Zero);
				h.Patch(Target(nameof(RuntimeAsyncTarget.TwoSites)), prefix: Fix(nameof(SkipBody)));
				Assert.That(RuntimeAsyncTarget.TwoSites(5, Task.CompletedTask), Is.Null);
				h.Patch(Target(nameof(RuntimeAsyncTarget.WaitValue)), postfix: Fix(nameof(ThrowFromCall)), finalizer: Fix(nameof(CatchCall)));
				RuntimeAsyncTarget.WaitValue(Task.CompletedTask).GetAwaiter().GetResult();
				Assert.That(callFailure, Is.TypeOf<ApplicationException>());
			}
			finally { h.UnpatchAll(h.Id); callFailure = null; }
		}

		[Test]
		public void Native_body_keeps_the_callers_execution_context_on_resume()
		{
			var h = new Harmony("test.native.context");
			var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var ambient = new AsyncLocal<int> { Value = 9 };
			try
			{
				h.Patch(Target(nameof(RuntimeAsyncTarget.ReadContext)), prefix: Fix(nameof(Prefix)));
				var pending = RuntimeAsyncTarget.ReadContext(gate.Task, ambient);
				ambient.Value = 12;
				gate.SetResult();
				Assert.That(pending.Result, Is.EqualTo(9));
				Assert.That(ambient.Value, Is.EqualTo(12));
			}
			finally { gate.TrySetResult(); h.UnpatchAll(h.Id); }
		}

		static void StatePrefix(out int __state) => __state = 17;
		static void ReadOuterState([HarmonyOuter] int __state) { }
		static int finalizers;
		static Exception Finalizer(Exception __exception, int __state)
		{
			Assert.That(__state, Is.EqualTo(17));
			finalizers++;
			return __exception;
		}

		[Test]
		public void Finalizers_observe_call_outcomes_and_nested_tasks_stay_nested()
		{
			var h = new Harmony("test.native.fault");
			var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			finalizers = 0;
			try
			{
				h.Patch(Target(nameof(RuntimeAsyncTarget.Protected)), prefix: Fix(nameof(StatePrefix)), finalizer: Fix(nameof(Finalizer)));
				var later = RuntimeAsyncTarget.Protected(gate.Task, false);
				var early = RuntimeAsyncTarget.Protected(Task.CompletedTask, true);
				Assert.That(finalizers, Is.EqualTo(2));
				Assert.That(Assert.Throws<InvalidOperationException>(() => early.GetAwaiter().GetResult()).Message, Is.EqualTo("early"));
				var token = new CancellationToken(true);
				gate.SetCanceled(token);
				Assert.That(Assert.Throws<TaskCanceledException>(() => later.GetAwaiter().GetResult()).CancellationToken, Is.EqualTo(token));
				Assert.That(RuntimeAsyncTarget.Protected(Task.FromException(new ArgumentException()), false).Result, Is.EqualTo(-1));
				Assert.That(finalizers, Is.EqualTo(3));

				h.Patch(Target(nameof(RuntimeAsyncTarget.Nested)), prefix: Fix(nameof(Prefix)));
				var inner = new TaskCompletionSource<int>();
				Assert.That(RuntimeAsyncTarget.Nested(Task.CompletedTask, inner.Task).Result, Is.SameAs(inner.Task));
			}
			finally { gate.TrySetResult(); h.UnpatchAll(h.Id); }
		}

		sealed class SingleUse : IValueTaskSource<int>
		{
			ManualResetValueTaskSourceCore<int> source = new() { RunContinuationsAsynchronously = true };
			internal ValueTask<int> Value => new(this, source.Version);
			internal int reads;
			internal readonly TaskCompletionSource registered = new(TaskCreationOptions.RunContinuationsAsynchronously);
			internal void Complete(int result = 45) => source.SetResult(result);
			public int GetResult(short token) { Assert.That(++reads, Is.EqualTo(1)); return source.GetResult(token); }
			public ValueTaskSourceStatus GetStatus(short token) => source.GetStatus(token);
			public void OnCompleted(Action<object> continuation, object state, short token, ValueTaskSourceOnCompletedFlags flags)
			{
				source.OnCompleted(continuation, state, token, flags);
				registered.SetResult();
			}
		}
		static SingleUse singleUse;
		static ValueTask<int> ReplaceValue(ValueTask<int> value) => singleUse.Value;
		[Test]
		public void Passthrough_returns_the_single_use_ValueTask_untouched()
		{
			var h = new Harmony("test.native.value");
			try
			{
				h.Patch(Target(nameof(RuntimeAsyncTarget.Value)), postfix: Fix(nameof(ReplaceValue)));
				singleUse = new();
				var plain = RuntimeAsyncTarget.Value(Task.CompletedTask);
				Assert.That(plain.Equals(singleUse.Value), Is.True);
				singleUse.Complete();
				Assert.That(plain.GetAwaiter().GetResult(), Is.EqualTo(45));
				singleUse = new();
				var native = RuntimeAsyncTarget.CallValue(Task.CompletedTask);
				Assert.That(native.IsCompleted, Is.False);
				singleUse.Complete();
				Assert.That(native.AsTask().Result, Is.EqualTo(45));
				Assert.That(singleUse.reads, Is.EqualTo(1));
			}
			finally { h.UnpatchAll(h.Id); singleUse = null; }
		}

		[Test]
		public void Native_instance_targets_keep_their_receiver_across_suspension()
		{
			var h = new Harmony("test.native.receivers");
			var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			try
			{
				INativeReceiver instance = new NativeReceiver(19);
				var value = new NativeValueReceiver(27);
				foreach (var type in new[] { typeof(NativeReceiver), typeof(NativeValueReceiver) })
				{
					var method = AccessTools.DeclaredMethod(type, "Run");
					Assert.That(method.GetMethodImplementationFlags().HasFlag(MethodImplAttributes.Async), Is.True, type.Name);
					h.Patch(method, prefix: Fix(nameof(Prefix)));
				}
				var first = instance.Run(gate.Task);
				var second = value.Run(gate.Task);
				Assert.That(first.IsCompleted || second.IsCompleted, Is.False);
				gate.SetResult();
				Assert.That(first.Result, Is.EqualTo(19));
				Assert.That(second.Result, Is.EqualTo(27));
			}
			finally { gate.TrySetResult(); h.UnpatchAll(h.Id); }
		}

		static void Borrow([HarmonyOuter] ref Span<int> __var_buffer) { }
		[Test]
		public void Native_body_rejects_synthetic_slots_that_cannot_survive_suspension()
		{
			var h = new Harmony("test.native.borrow");
			var target = Target(nameof(RuntimeAsyncTarget.TwoSites));
			try
			{
				var ex = Assert.Catch(() => h.CreateProcessor(target).AddInnerPostfix(Site(nameof(Borrow))).Patch());
				StringAssert.Contains("suspension", ex.ToString());
				Assert.That(Harmony.GetPatchInfo(target)?.Owners.AsEnumerable() ?? [], Does.Not.Contain(h.Id));
			}
			finally { h.UnpatchAll(h.Id); }
		}

		static Task<int> ReturnedTask() => Task.FromResult(1);
		static IEnumerable<CodeInstruction> ReturnTask(IEnumerable<CodeInstruction> _) =>
			[new(OpCodes.Call, AccessTools.DeclaredMethod(typeof(RuntimeAsync), nameof(ReturnedTask))), new(OpCodes.Ret)];

		[Test]
		public void A_transpiler_cannot_return_the_declared_task_from_an_integer_body()
		{
			var h = new Harmony("test.native.return");
			try
			{
				var error = Assert.Catch(() => h.Patch(Target(nameof(RuntimeAsyncTarget.TwoSites)), transpiler: Fix(nameof(ReturnTask))));
				StringAssert.Contains(nameof(ReturnTask), error.ToString());
			}
			finally { h.UnpatchAll(h.Id); }
		}

		static IEnumerable<CodeInstruction> UnreachableTaskReturn(IEnumerable<CodeInstruction> _) =>
			[new(OpCodes.Ldc_I4_8), new(OpCodes.Ret), .. ReturnTask([])];

		[Test]
		public void Unreachable_task_returns_do_not_reject_a_valid_body()
		{
			var h = new Harmony("test.native.unreachable");
			try
			{
				h.Patch(Target(nameof(RuntimeAsyncTarget.TwoSites)), transpiler: Fix(nameof(UnreachableTaskReturn)));
				Assert.That(RuntimeAsyncTarget.TwoSites(0, Task.CompletedTask).Result, Is.EqualTo(8));
			}
			finally { h.UnpatchAll(h.Id); }
		}

		[Test]
		public void A_task_is_a_valid_logical_result_of_a_nested_task()
		{
			var h = new Harmony("test.native.nested");
			try
			{
				h.Patch(Target(nameof(RuntimeAsyncTarget.Nested)), transpiler: Fix(nameof(ReturnTask)));
				Assert.That(RuntimeAsyncTarget.Nested(Task.CompletedTask, null).Result.Result, Is.EqualTo(1));
			}
			finally { h.UnpatchAll(h.Id); }
		}

		static IEnumerable<CodeInstruction> MissingResult(IEnumerable<CodeInstruction> _) => [new(OpCodes.Ret)];
		[Test]
		public void Invalid_transform_and_cross_frame_state_preserve_the_installed_owner()
		{
			var target = Target(nameof(RuntimeAsyncTarget.TwoSites));
			var h = new Harmony("test.native.valid");
			var other = new Harmony("test.native.invalid");
			try
			{
				h.Patch(target, prefix: Fix(nameof(StatePrefix)));
				var invalid = Assert.Catch(() => other.Patch(target, transpiler: Fix(nameof(MissingResult))));
				StringAssert.Contains(nameof(MissingResult), invalid.ToString());
				var state = Assert.Catch(() => other.CreateProcessor(target).AddInnerPostfix(Site(nameof(ReadOuterState))).Patch());
				StringAssert.Contains("__state", state.ToString());
				Assert.That(Harmony.GetPatchInfo(target).Owners, Is.EqualTo(new[] { h.Id }));
				Assert.That(RuntimeAsyncTarget.TwoSites(5, Task.CompletedTask).Result, Is.EqualTo(5));
			}
			finally { h.UnpatchAll(h.Id); other.UnpatchAll(other.Id); }
		}

		static Task<int> PassThrough(Task<int> __state) => __state;

		[Test]
		public void Passthrough_parameter_names_do_not_bind_call_state()
		{
			var h = new Harmony("test.native.passthrough.state");
			try
			{
				h.CreateProcessor(Target(nameof(RuntimeAsyncTarget.TwoSites))).AddPostfix(Fix(nameof(PassThrough)))
					.AddInnerPostfix(Site(nameof(ReadOuterState))).Patch();
				Assert.That(RuntimeAsyncTarget.TwoSites(5, Task.CompletedTask).Result, Is.EqualTo(5));
			}
			finally { h.UnpatchAll(h.Id); }
		}

		[HarmonyPatch(typeof(RuntimeAsyncTarget), nameof(RuntimeAsyncTarget.Original), MethodType.Async)]
		static class RequiresMoveNext { static void Prefix() { } }
		[Test]
		public void Native_targets_explain_unsupported_operations_before_installation()
		{
			var h = new Harmony("test.native.guards");
			var host = Target(nameof(RuntimeAsyncTarget.HostOnly));
			try
			{
				Assert.That(AccessTools.AsyncMoveNext(host), Is.Null);
				StringAssert.Contains("no MoveNext", Assert.Catch(() => h.CreateClassProcessor(typeof(RequiresMoveNext)).Patch()).ToString());
				var closed = Target(nameof(RuntimeAsyncTarget.Generic)).MakeGenericMethod(typeof(int));
				Assert.Throws<NotSupportedException>(() => h.Patch(closed, prefix: Fix(nameof(Prefix))));
				var member = typeof(NativeGenericReceiver<int>).GetMethod(nameof(NativeGenericReceiver<int>.Run));
				Assert.Throws<NotSupportedException>(() => h.Patch(member, prefix: Fix(nameof(Prefix))));
				var intrinsic = PatchProcessor.GetOriginalInstructions(host).Select(code => code.operand).OfType<MethodInfo>()
					.First(method => method.DeclaringType == typeof(AsyncHelpers));
				Assert.Throws<NotSupportedException>(() => h.Patch(intrinsic, prefix: Fix(nameof(Prefix))));
				var atAwait = new HarmonyMethod(Fix(nameof(Prefix)).method) { innerMethod = new InnerMethod(intrinsic) };
				StringAssert.Contains("await intrinsic", Assert.Catch(() => h.CreateProcessor(host).AddInnerPrefix(atAwait).Patch()).ToString());
				HarmonyLib.MethodBodyPatching.SetEligibility(method => method == host);
				HarmonyLib.MethodBodyPatching.SetInstaller((_, _, _) => Assert.Fail("Installer invoked for an unsupported body"));
				StringAssert.Contains("host installer", Assert.Throws<NotSupportedException>(() => h.Patch(host, prefix: Fix(nameof(Prefix)))).Message);
				Assert.That(Harmony.GetPatchInfo(host), Is.Null);
				HarmonyLib.MethodBodyPatching.ClearProvider();
				var reads = 0;
				HarmonyLib.MethodBodyPatching.SetEligibility(method => method == host);
				HarmonyLib.MethodBodyPatching.SetBodySource(method => { reads++; return method.GetMethodBody(); });
				h.Patch(host, prefix: Fix(nameof(Prefix)));
				RuntimeAsyncTarget.HostOnly(Task.CompletedTask).GetAwaiter().GetResult();
				Assert.That(reads, Is.EqualTo(1));
			}
			finally { h.UnpatchAll(h.Id); HarmonyLib.MethodBodyPatching.ClearProvider(); }
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference InstallSite(Harmony harmony, string callback)
		{
			var replacement = harmony.CreateProcessor(Target(nameof(RuntimeAsyncTarget.TwoSites))).AddInnerPostfix(Site(callback)).Patch();
			return new WeakReference(AssemblyLoadContext.GetLoadContext(replacement.Module.Assembly));
		}

		static void CollectRetired()
		{
			for (var i = 0; i < 10; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
		}

		[Test]
		public void Suspended_generations_retire_independently_after_public_unpatch()
		{
			var a = new Harmony("test.native.generation.a");
			var b = new Harmony("test.native.generation.b");
			var firstGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var lastGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			try
			{
				var firstBody = InstallSite(a, nameof(Persist));
				var first = RuntimeAsyncTarget.TwoSites(5, firstGate.Task);
				a.UnpatchAll(a.Id);
				var lastBody = InstallSite(b, nameof(Increase));
				var last = RuntimeAsyncTarget.TwoSites(5, lastGate.Task);
				b.UnpatchAll(b.Id);
				Assert.That(RuntimeAsyncTarget.TwoSites(5, Task.CompletedTask).Result, Is.EqualTo(5));
				CollectRetired();
				Assert.That(firstBody.IsAlive && lastBody.IsAlive, Is.True);
				lastGate.SetResult();
				Assert.That(last.Result, Is.EqualTo(7));
				CollectRetired();
				Assert.That(lastBody.IsAlive, Is.False);
				Assert.That(firstBody.IsAlive, Is.True);
				firstGate.SetResult();
				Assert.That(first.Result, Is.EqualTo(25));
				CollectRetired();
				Assert.That(firstBody.IsAlive, Is.False);
			}
			finally { firstGate.TrySetResult(); lastGate.TrySetResult(); a.UnpatchAll(a.Id); b.UnpatchAll(b.Id); }
		}

		static void ModifyArgs(object[] __args) => __args[0] = 8;
		static Exception InnerFinalizer(Exception __exception) => __exception;
		[TestCase("cecil")]
		[TestCase("dm")]
		public void Both_generator_settings_support_a_wrapped_body_and_inner_finalizer(string generator)
		{
			var target = Target(nameof(RuntimeAsyncTarget.TwoSites));
			var h = new Harmony("test.native.generator");
			Harmony.TryGetSwitch("DMDType", out var previous);
			Harmony.SetSwitch("DMDType", generator);
			try
			{
				var replacement = h.CreateProcessor(target).AddPrefix(Fix(nameof(ModifyArgs)))
					.AddInnerFinalizer(Site(nameof(InnerFinalizer))).Patch();
				Assert.That(Harmony.GetOriginalMethod(replacement), Is.EqualTo(target));
				Assert.That(RuntimeAsyncTarget.NativeCaller(1, Task.CompletedTask).Result, Is.EqualTo(8));
				Assert.That(PatchProcessor.GetCurrentInstructions(target).Count(code => code.Calls(absoluteValue)), Is.EqualTo(2));
			}
			finally { h.UnpatchAll(h.Id); Harmony.SetSwitch("DMDType", previous); }
		}

		[TestCase(nameof(CompilerAsync))]
		[TestCase(nameof(TaskReturning))]
		public void Ordinary_task_methods_remain_supported(string name)
		{
			var original = AccessTools.DeclaredMethod(typeof(RuntimeAsync), name);
			Assert.That((int)original.GetMethodImplementationFlags() & 0x2000, Is.Zero);
			var harmony = new Harmony("test.ordinary.async");
			try
			{
				harmony.Patch(original, postfix: new HarmonyMethod(typeof(RuntimeAsync), nameof(Postfix)));
				Assert.That((name == nameof(CompilerAsync) ? CompilerAsync(5) : TaskReturning(5)).GetAwaiter().GetResult(), Is.EqualTo(42));
			}
			finally { harmony.UnpatchAll(harmony.Id); }
			Assert.That((name == nameof(CompilerAsync) ? CompilerAsync(5) : TaskReturning(5)).GetAwaiter().GetResult(), Is.EqualTo(6));
		}

		[Test]
		public void Reverse_patch_rejects_native_async_source_and_standin()
		{
			var native = AccessTools.DeclaredMethod(typeof(RuntimeAsyncTarget), nameof(RuntimeAsyncTarget.Original));
			var ordinary = AccessTools.DeclaredMethod(typeof(RuntimeAsync), nameof(Standin));
			Assert.Throws<NotSupportedException>(() => Harmony.ReversePatch(native, new HarmonyMethod(ordinary)));
			Assert.Throws<NotSupportedException>(() => Harmony.ReversePatch(ordinary, new HarmonyMethod(native)));
			Assert.That(RuntimeAsyncTarget.Call(5).GetAwaiter().GetResult(), Is.EqualTo(6));
		}

		// A runtime-async caller enters the async variant of an ordinary Task-returning method. MonoMod detours that variant too.
		[MethodImpl(MethodImplOptions.NoInlining)]
		static async Task<int> CompilerCaller(int value) => await OrdinaryTaskTarget.Ordinary(value);

		static void AssertUnpatched()
		{
			Assert.That(OrdinaryTaskTarget.Ordinary(5).GetAwaiter().GetResult(), Is.EqualTo(6));
			Assert.That(CompilerCaller(5).GetAwaiter().GetResult(), Is.EqualTo(6));
			Assert.That(OrdinaryTaskTarget.NativeCaller(5).GetAwaiter().GetResult(), Is.EqualTo(6));
			Assert.That(OrdinaryTaskTarget.NativeCallerConfigureAwait(5).GetAwaiter().GetResult(), Is.EqualTo(6));
		}

		[Test]
		public void Ordinary_task_method_patch_reaches_runtime_async_callers()
		{
			var original = AccessTools.DeclaredMethod(typeof(OrdinaryTaskTarget), nameof(OrdinaryTaskTarget.Ordinary));
			var nativeCaller = AccessTools.DeclaredMethod(typeof(OrdinaryTaskTarget), nameof(OrdinaryTaskTarget.NativeCaller));
			AssertUnpatched();
			Assert.That((int)original.GetMethodImplementationFlags() & 0x2000, Is.Zero);
			Assert.That((int)nativeCaller.GetMethodImplementationFlags() & 0x2000, Is.EqualTo(0x2000));
			var harmony = new Harmony("test.runtime.async.ordinary");
			try
			{
				harmony.Patch(original, postfix: new HarmonyMethod(typeof(RuntimeAsync), nameof(Postfix)));
				Assert.That(OrdinaryTaskTarget.Ordinary(5).GetAwaiter().GetResult(), Is.EqualTo(42));
				Assert.That(CompilerCaller(5).GetAwaiter().GetResult(), Is.EqualTo(42));
				Assert.That(OrdinaryTaskTarget.NativeCaller(5).GetAwaiter().GetResult(), Is.EqualTo(42));
				Assert.That(OrdinaryTaskTarget.NativeCallerConfigureAwait(5).GetAwaiter().GetResult(), Is.EqualTo(42));
			}
			finally { harmony.UnpatchAll(harmony.Id); }
			AssertUnpatched();
		}

		[Test]
		public void Patch_installed_before_the_first_runtime_async_call_reaches_the_caller()
		{
			var original = AccessTools.DeclaredMethod(typeof(ColdTaskTarget), nameof(ColdTaskTarget.Ordinary));
			var harmony = new Harmony("test.runtime.async.cold");
			try
			{
				harmony.Patch(original, postfix: new HarmonyMethod(typeof(RuntimeAsync), nameof(Postfix)));
				Assert.That(ColdTaskTarget.NativeCaller(5).GetAwaiter().GetResult(), Is.EqualTo(42));
				Assert.That(ColdTaskTarget.Ordinary(5).GetAwaiter().GetResult(), Is.EqualTo(42));
			}
			finally { harmony.UnpatchAll(harmony.Id); }
			Assert.That(ColdTaskTarget.NativeCaller(5).GetAwaiter().GetResult(), Is.EqualTo(6));
			Assert.That(ColdTaskTarget.Ordinary(5).GetAwaiter().GetResult(), Is.EqualTo(6));
		}

		[Test]
		public void Ordinary_virtual_override_patch_reaches_runtime_async_callers()
		{
			var original = AccessTools.DeclaredMethod(typeof(OrdinaryVirtualDerived), nameof(OrdinaryVirtualDerived.Compute));
			var derived = new OrdinaryVirtualDerived();
			Assert.That(derived.Compute(5).GetAwaiter().GetResult(), Is.EqualTo(7));
			Assert.That(OrdinaryVirtualCaller.NativeVirtualCaller(derived, 5).GetAwaiter().GetResult(), Is.EqualTo(7));
			var harmony = new Harmony("test.runtime.async.ordinary");
			try
			{
				harmony.Patch(original, postfix: new HarmonyMethod(typeof(RuntimeAsync), nameof(Postfix)));
				Assert.That(derived.Compute(5).GetAwaiter().GetResult(), Is.EqualTo(42));
				Assert.That(OrdinaryVirtualCaller.NativeVirtualCaller(derived, 5).GetAwaiter().GetResult(), Is.EqualTo(42));
			}
			finally { harmony.UnpatchAll(harmony.Id); }
			Assert.That(derived.Compute(5).GetAwaiter().GetResult(), Is.EqualTo(7));
			Assert.That(OrdinaryVirtualCaller.NativeVirtualCaller(derived, 5).GetAwaiter().GetResult(), Is.EqualTo(7));
		}
	}
}
#endif
