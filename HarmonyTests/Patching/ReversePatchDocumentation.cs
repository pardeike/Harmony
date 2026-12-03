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
			// The stub of the example has no NoInlining attribute, so the test calls it through reflection.
			var stubMethod = AccessTools.Method(typeof(SnapshotExample.Snapshot), nameof(SnapshotExample.Snapshot.PriceSnapshot));
			try
			{
				Assert.That(Harmony.GetPatchInfo(original), Is.Null);
				_ = Assert.Throws<NullReferenceException>(() => SnapshotExample.Snapshot.Apply(harmony));

				_ = harmony.Patch(original, transpiler: new HarmonyMethod(typeof(SnapshotExample), nameof(SnapshotExample.RaisePrice)));
				Assert.AreEqual(8, SnapshotExample.Shop.Price());

				SnapshotExample.Snapshot.Apply(harmony);
				Assert.AreEqual(8, stubMethod.Invoke(null, null));

				_ = harmony.CreateReversePatcher(original, new HarmonyMethod(stubMethod)).Patch();
				Assert.AreEqual(5, stubMethod.Invoke(null, null));
			}
			finally { harmony.UnpatchAll(harmony.Id); }
		}
	}
}
