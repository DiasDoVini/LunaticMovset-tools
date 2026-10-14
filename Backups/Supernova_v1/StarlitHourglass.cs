using LunaticMovset.Content.Players;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace LunaticMovset.Content.Items
{
	// Testing aid: carried anywhere in the inventory, it keeps the supernova off cooldown.
	public class StarlitHourglass : ModItem
	{
		public override string Texture => $"Terraria/Images/Item_{ItemID.FallenStar}";

		public override void SetDefaults()
		{
			Item.width = 22;
			Item.height = 24;
			Item.maxStack = 1;
			Item.value = 0;
			Item.rare = ItemRarityID.Red;
		}

		public override void UpdateInventory(Player player)
		{
			player.GetModPlayer<LunaticFormPlayer>().ResetSupernovaCooldown();
		}

		public override void AddRecipes()
		{
			// Free to craft anywhere, since it only exists for testing.
			CreateRecipe()
				.AddIngredient(ItemID.DirtBlock)
				.Register();
		}
	}
}
