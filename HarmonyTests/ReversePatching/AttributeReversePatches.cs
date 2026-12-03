using HarmonyLib;
using HarmonyLibTests.Assets;
using NUnit.Framework;

namespace HarmonyLibTests.ReversePatching
{
	[TestFixture, NonParallelizable]
	public class AttributeReversePatches : TestLogger
	{
		[Test]
		public void Test_ReversePatchingWithAttributes()
		{
			var test = new Class1Reverse();

			var result1 = test.Method("Foo", 123);
			Assert.AreEqual("FooExtra123", result1);

			var instance = new Harmony("test");
			Assert.NotNull(instance);

			var processor = instance.CreateClassProcessor(typeof(Class1ReversePatch));
			Assert.NotNull(processor);
			Assert.NotNull(processor.Patch());

			var result2 = test.Method("Bar", 456);
			Assert.AreEqual("PrefixedExtra456Bar", result2);
		}

		[Test]
		public void Test_ReversePatchTypeOfAttributeIsUsed()
		{
			var instance = new Harmony("test-reverse-snapshot");
			var original = AccessTools.DeclaredMethod(typeof(Class2Reverse), nameof(Class2Reverse.Method));
			try
			{
				// Without patch info, a snapshot has no transpilers to apply.
				Assert.IsNull(Harmony.GetPatchInfo(original));
				_ = instance.CreateClassProcessor(typeof(Class2ReversePatch)).Patch();
				Assert.AreEqual(5, Class2ReversePatch.Snapshot());
				Assert.AreEqual(5, Class2ReversePatch.Original());

				_ = instance.Patch(original, transpiler: new HarmonyMethod(typeof(Class2ReverseTranspiler), nameof(Class2ReverseTranspiler.RaiseResult)));
				Assert.AreEqual(8, Class2Reverse.Method());

				_ = instance.CreateClassProcessor(typeof(Class2ReversePatch)).Patch();
				Assert.AreEqual(8, Class2ReversePatch.Snapshot());
				Assert.AreEqual(5, Class2ReversePatch.Original());
			}
			finally { instance.UnpatchAll(instance.Id); }
		}
	}
}
