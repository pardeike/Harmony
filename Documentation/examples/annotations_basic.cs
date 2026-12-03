namespace Annotations_Basics
{
	// <example>
	using HarmonyLib;

	// the original, somewhere in the game
	public class Player
	{
		public int health = 100;

		public void TakeDamage(int amount)
		{
			health -= amount;
		}
	}

	[HarmonyPatch(typeof(Player))]
	[HarmonyPatch("TakeDamage")] // if possible use nameof() here
	class MyPatches
	{
		static void Postfix(Player __instance, int amount)
		{
			FileLog.Log("damage " + amount + ", health is now " + __instance.health);
		}
	}
	// </example>
}
