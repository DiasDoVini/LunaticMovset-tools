using System;
using LunaticMovset.Content.Buffs;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader;

namespace LunaticMovset.Content.Players
{
	// Seals turning behind the player for as long as a ward buff lasts.
	public class BuffAuraLayer : PlayerDrawLayer
	{
		// The cultist sprite is taller than the hitbox and sits on its feet, so its
		// visual centre is a little above the hitbox centre.
		private const float BodyCentreOffset = 8f;

		private static readonly Color RenewalColor = new Color(110, 255, 150);
		private static readonly Color FrenzyColor = new Color(255, 140, 60);
		private static readonly Color FrenzyCoreColor = new Color(255, 210, 90);
		private static readonly Color TeleportEchoColor = new Color(150, 210, 255);

		private Asset<Texture2D> outerSeal;
		private Asset<Texture2D> innerSeal;
		private Asset<Texture2D> centerSeal;
		private Asset<Texture2D> teleportSeal;

		public override Position GetDefaultPosition()
		{
			return PlayerDrawLayers.BeforeFirstVanillaLayer;
		}

		public override bool GetDefaultVisibility(PlayerDrawSet drawInfo)
		{
			Player player = drawInfo.drawPlayer;

			if (player.GetModPlayer<LunaticFormPlayer>().CastingSupernova)
			{
				return false;
			}

			return player.HasBuff<LunarRenewal>() || player.HasBuff<LunarFrenzy>() || player.GetModPlayer<LunaticFormPlayer>().TeleportGlow > 0;
		}

		protected override void Draw(ref PlayerDrawSet drawInfo)
		{
			if (drawInfo.shadow != 0f)
			{
				return;
			}

			outerSeal ??= ModContent.Request<Texture2D>("LunaticMovset/Content/Assets/Utils/Lunatic_Outer_Magic_Circle", AssetRequestMode.ImmediateLoad);
			innerSeal ??= ModContent.Request<Texture2D>("LunaticMovset/Content/Assets/Utils/Lunatic-Inner_Magic_Circle", AssetRequestMode.ImmediateLoad);
			centerSeal ??= ModContent.Request<Texture2D>("LunaticMovset/Content/Assets/Utils/Lunatic_Center_Seal", AssetRequestMode.ImmediateLoad);
			teleportSeal ??= ModContent.Request<Texture2D>("LunaticMovset/Content/Assets/Utils/Lunatic_Teleport_Seal", AssetRequestMode.ImmediateLoad);

			Player player = drawInfo.drawPlayer;
			Vector2 center = player.Center - Main.screenPosition - new Vector2(0f, BodyCentreOffset);
			center = new Vector2((int)center.X, (int)center.Y);
			float time = Main.GameUpdateCount;

			if (player.HasBuff<LunarRenewal>())
			{
				// A slow, breathing seal: calm, like the healing it represents.
				float pulse = 0.75f + 0.25f * (float)Math.Sin(time * 0.08f);
				Add(ref drawInfo, outerSeal.Value, center, RenewalColor * (0.55f * pulse), time * 0.012f, 120f * (0.95f + 0.05f * pulse));
				Add(ref drawInfo, centerSeal.Value, center, RenewalColor * (0.45f * pulse), 0f, 48f);
			}

			int glow = player.GetModPlayer<LunaticFormPlayer>().TeleportGlow;

			if (glow > 0)
			{
				// The seal snaps open behind the cultist on arrival, then fades while a
				// fainter echo keeps expanding outward.
				float remaining = glow / (float)LunaticFormPlayer.TeleportGlowMax;
				float opened = 1f - remaining;
				float size = MathHelper.Lerp(70f, 120f, 1f - (1f - opened) * (1f - opened));

				Add(ref drawInfo, teleportSeal.Value, center, Color.White * remaining, 0f, size);
				Add(ref drawInfo, teleportSeal.Value, center, TeleportEchoColor * (remaining * 0.45f), 0f, size * (1f + opened * 0.9f));
			}

			if (player.HasBuff<LunarFrenzy>())
			{
				// Two seals spinning hard against each other, flickering like a flame.
				float flicker = 0.7f + 0.3f * (float)Math.Sin(time * 0.35f);
				Add(ref drawInfo, innerSeal.Value, center, FrenzyColor * (0.6f * flicker), time * 0.06f, 96f);
				Add(ref drawInfo, innerSeal.Value, center, FrenzyCoreColor * (0.4f * flicker), -time * 0.09f, 68f);
			}
		}

		private static void Add(ref PlayerDrawSet drawInfo, Texture2D texture, Vector2 position, Color color, float rotation, float diameter)
		{
			drawInfo.DrawDataCache.Add(new DrawData(texture, position, null, color, rotation, texture.Size() / 2f, diameter / texture.Width, SpriteEffects.None, 0f));
		}
	}
}
