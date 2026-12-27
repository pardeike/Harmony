using HarmonyLib;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;

namespace HarmonyLibTests.Tools
{
	[TestFixture, NonParallelizable]
	public class Test_Diagnostics
	{
		[Test]
		public void FilterDisposeAndReentryPreserveWriter()
		{
			var previousWriter = FileLog.LogWriter;
			var debug = Harmony.DEBUG;
			using var output = new MemoryStream();
			using var writer = new StreamWriter(output);
			try
			{
				FileLog.LogWriter = writer;
				Harmony.DEBUG = false;
				var all = new List<HarmonyDiagnostic>();
				var info = new List<HarmonyDiagnostic>();
				using var untrusted = FileLog.Subscribe(_ => throw new InvalidOperationException());
				using var nested = FileLog.Subscribe(_ => FileLog.Log("nested"));
				using var filtered = FileLog.Subscribe(info.Add, HarmonyLogLevel.Info);
				using (FileLog.Subscribe(all.Add))
				{
					FileLog.Debug("disabled");
					Harmony.DEBUG = true;
					FileLog.Debug("enabled");
					FileLog.Log("info");
				}
				FileLog.Log("after");
				CollectionAssert.AreEqual(new[] { "enabled", "info" }, all.Select(entry => entry.Message));
				Assert.AreEqual(HarmonyLogLevel.Debug, all[0].Level);
				Assert.AreEqual(HarmonyLogLevel.Info, all[1].Level);
				CollectionAssert.AreEqual(new[] { "info", "after" }, info.Select(entry => entry.Message));
				writer.Flush();
				var text = System.Text.Encoding.UTF8.GetString(output.ToArray());
				StringAssert.Contains("nested", text);
				StringAssert.DoesNotContain("disabled", text);
			}
			finally
			{
				FileLog.LogWriter = previousWriter;
				Harmony.DEBUG = debug;
			}
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static int Target(int x) => x + 1;
		static void InvalidPrefix(string __missing) { }

		[Test]
		public void PatchFailureIncludesTheOriginalExceptionAndOwner()
		{
			var harmony = new Harmony("test.diagnostics");
			var target = AccessTools.Method(typeof(Test_Diagnostics), nameof(Target));
			var invalid = new HarmonyMethod(typeof(Test_Diagnostics), nameof(InvalidPrefix));
			var errors = new List<HarmonyDiagnostic>();
			using var bad = FileLog.Subscribe(_ => throw new Exception("consumer failed"));
			using var subscription = FileLog.Subscribe(errors.Add, HarmonyLogLevel.Error);
			var thrown = Assert.Catch(() => harmony.Patch(target, prefix: invalid));
			var error = errors.Single();
			Assert.AreSame(thrown, error.Exception);
			Assert.AreEqual(target, error.Original);
			Assert.AreEqual(harmony.Id, error.Owner);
			Assert.AreEqual(3, Target(2));
		}

		[HarmonyPatch(typeof(Test_Diagnostics), nameof(Target))]
		class InvalidClass
		{
			static void Prefix(string __missing) { }
		}

		[Test]
		public void PatchClassReportsOnlyTheEscapingError()
		{
			var harmony = new Harmony("test.diagnostics.class");
			var errors = new List<HarmonyDiagnostic>();
			using var subscription = FileLog.Subscribe(errors.Add, HarmonyLogLevel.Error);
			var thrown = Assert.Catch(() => harmony.CreateClassProcessor(typeof(InvalidClass)).Patch());
			var error = errors.Single();
			Assert.AreSame(thrown, error.Exception);
			Assert.AreEqual(typeof(Test_Diagnostics).GetMethod(nameof(Target), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static), error.Original);
			Assert.AreEqual(harmony.Id, error.Owner);
		}

		[Test]
		public void SubscriptionCanDisposeItselfAndAnotherThreadCanStillReport()
		{
			var count = 0;
			IDisposable subscription = null;
			subscription = FileLog.Subscribe(_ =>
			{
				Interlocked.Increment(ref count);
				subscription.Dispose();
			});
			using var cleanup = subscription;
			var buffer = FileLog.GetBuffer(true);
			try
			{
				var worker = new Thread(() => FileLog.LogBuffered("first"));
				worker.Start();
				Assert.True(worker.Join(5000));
				FileLog.LogBuffered("second");
				Assert.AreEqual(1, count);
			}
			finally { FileLog.SetBuffer(buffer); }
		}
	}
}
