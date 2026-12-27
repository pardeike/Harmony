namespace Utilities
{
	using HarmonyLib;
	using System;

	class Example
	{
		// <diagnostics>
		static void PatchGame(Harmony harmony)
		{
			using var subscription = FileLog.Subscribe(entry =>
			{
				Console.Error.WriteLine($"{entry.Owner} could not patch {entry.Original}");
				Console.Error.WriteLine(entry.Exception);
			}, HarmonyLogLevel.Error);

			harmony.PatchAll(typeof(Example).Assembly);
		}
		// </diagnostics>

		// <constructor>
		class Item
		{
			public readonly string Name;

			private Item(string name) => Name = name;
		}

		static readonly Func<string, Item> CreateItem =
			AccessTools.ConstructorDelegate<Func<string, Item>>(typeof(Item), [typeof(string)]);

		void GiveItems()
		{
			var sword = CreateItem("Sword");
			var shield = CreateItem("Shield");
			Console.WriteLine(sword.Name + " and " + shield.Name); // Sword and Shield
		}
		// </constructor>

		// <example>
		class Foo
		{
			struct Bar
			{
				static string secret = "hello";

				public string ModifiedSecret() => secret.ToUpper();
			}

			Bar MyBar
			{
				get
				{
					return new Bar();
				}
			}

			public string GetSecret() => MyBar.ModifiedSecret();

			Foo()
			{
			}

			static Foo MakeFoo() => new();
		}

		void Test()
		{
			var foo = Traverse.Create<Foo>().Method("MakeFoo").GetValue<Foo>();
			Traverse.Create(foo).Property("MyBar").Field("secret").SetValue("world");
			Console.WriteLine(foo.GetSecret()); // outputs WORLD
		}
		// </example>
	}
}
