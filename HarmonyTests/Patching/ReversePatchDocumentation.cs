using HarmonyLib;
using NUnit.Framework;
using Reverse_Patching;
using System;

namespace HarmonyLibTests.Patching
{
	[TestFixture, NonParallelizable]
	public class ReversePatchDocumentation : TestLogger
	{
		[Test]
		public void Compiled_snapshot_example_contains_the_transpilers_of_that_moment()
		{
			var harmony = new Harmony("test.reverse.docs.snapshot." + Guid.NewGuid());
			var original = AccessTools.Method(typeof(SnapshotExample.Shop), nameof(SnapshotExample.Shop.Price));
			try
			{
				// Nobody has patched the original, so the snapshot equals the original.
				Assert.That(Harmony.GetPatchInfo(original), Is.Null);
				_ = harmony.CreateClassProcessor(typeof(SnapshotExample.Snapshot)).Patch();
				Assert.AreEqual(5, SnapshotExample.Snapshot.PriceSnapshot());

				_ = harmony.Patch(original, transpiler: new HarmonyMethod(typeof(SnapshotExample), nameof(SnapshotExample.RaisePrice)));
				Assert.AreEqual(8, SnapshotExample.Shop.Price());

				_ = harmony.CreateClassProcessor(typeof(SnapshotExample.Snapshot)).Patch();
				Assert.AreEqual(8, SnapshotExample.Snapshot.PriceSnapshot());

				// A reverse patcher that you create yourself takes the type from its Patch argument.
				var stub = new HarmonyMethod(typeof(SnapshotExample.Snapshot), nameof(SnapshotExample.Snapshot.PriceSnapshot));
				_ = harmony.CreateReversePatcher(original, stub).Patch();
				Assert.AreEqual(5, SnapshotExample.Snapshot.PriceSnapshot());
				_ = harmony.CreateReversePatcher(original, stub).Patch(HarmonyReversePatchType.Snapshot);
				Assert.AreEqual(8, SnapshotExample.Snapshot.PriceSnapshot());
			}
			finally { harmony.UnpatchAll(harmony.Id); }
		}
	}
}
