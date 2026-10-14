using System;
using LunaticMovset.Common;
using LunaticMovset.Content.Players;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.Graphics.CameraModifiers;
using Terraria.ID;
using Terraria.ModLoader;

namespace LunaticMovset.Content.Projectiles
{
	// The cultist's ultimate. He becomes a star that swells while drinking in the space
	// around it, then is his to steer at speed for a few seconds, burning what it touches.
	// Finally it collapses to a point and goes supernova: a white flash, a moment of
	// inverted colour and a shockwave that sweeps the whole screen.
	public class Supernova : ModProjectile
	{
		public const int GatherTicks = 110;
		public const int RoamTicks = 300;
		public const int ImplodeTicks = 18;
		public const int BlastTicks = 70;

		private const int TotalTicks = GatherTicks + RoamTicks + ImplodeTicks + BlastTicks;
		private const int RoamHitCooldown = 12;
		private const float RoamDamageRatio = 0.2f;
		private const float RoamHitDiameter = 190f;
		private const int TrailLength = 12;
		private const float BlastReach = 1500f;
		private const float GatherReach = 760f;
		private const float PullStrength = 0.9f;
		private const float StarDiameter = 34f;
		private const float PeakStarDiameter = 130f;
		private const int ExplosionFrames = 7;
		private const int InvertTicks = 14;

		private static readonly Rectangle HaloFrame = new Rectangle(0, 0, 176, 144);
		private static readonly Vector2 HaloOrigin = new Vector2(88f, 92f);
		private const float HaloContentDiameter = 78f;

		private static readonly Color CoreColor = new Color(255, 250, 235);
		private static readonly Color HotColor = new Color(255, 190, 110);
		private static readonly Color CoolColor = new Color(140, 190, 255);

		private Asset<Texture2D> burst;
		private Asset<Texture2D> spark;
		private Asset<Texture2D> explosion;

		private Vector2[] trail;

		public override string Texture => "LunaticMovset/Content/Assets/Utils/Sun";

		private int Age => (int)Projectile.localAI[0];

		private bool Gathering => Age < GatherTicks;

		private bool Roaming => Age >= GatherTicks && Age < ImplodeStart;

		private bool Imploding => Age >= ImplodeStart && Age < BlastStart;

		private bool Blasting => Age >= BlastStart;

		private const int ImplodeStart = GatherTicks + RoamTicks;

		private const int BlastStart = ImplodeStart + ImplodeTicks;

		private float GatherProgress => MathHelper.Clamp(Age / (float)GatherTicks, 0f, 1f);

		private float ImplodeProgress => MathHelper.Clamp((Age - ImplodeStart) / (float)ImplodeTicks, 0f, 1f);

		private float BlastProgress => MathHelper.Clamp((Age - BlastStart) / (float)BlastTicks, 0f, 1f);

		// The wave races out and slows as it spreads.
		private float WaveRadius => BlastReach * (1f - (1f - BlastProgress) * (1f - BlastProgress));

		private float StarSize
		{
			get
			{
				if (Gathering)
				{
					float eased = GatherProgress * GatherProgress;
					return MathHelper.Lerp(StarDiameter, PeakStarDiameter, eased);
				}

				if (Roaming)
				{
					return PeakStarDiameter * (0.92f + 0.08f * (float)Math.Sin(Age * 0.3f));
				}

				if (Imploding)
				{
					return MathHelper.Lerp(PeakStarDiameter, 6f, ImplodeProgress * ImplodeProgress);
				}

				return 0f;
			}
		}

		public override void SetDefaults()
		{
			Projectile.width = 2;
			Projectile.height = 2;
			Projectile.friendly = false;
			Projectile.hostile = false;
			Projectile.DamageType = DamageClass.Magic;
			Projectile.penetrate = -1;
			Projectile.timeLeft = TotalTicks;
			Projectile.tileCollide = false;
			Projectile.ignoreWater = true;
			// One hit per enemy as the wave passes over it.
			Projectile.usesLocalNPCImmunity = true;
			Projectile.localNPCHitCooldown = TotalTicks;
		}

		public override void AI()
		{
			Player owner = Main.player[Projectile.owner];
			Projectile.velocity = Vector2.Zero;

			if (!Blasting)
			{
				if (!owner.active || owner.dead)
				{
					Projectile.Kill();
					return;
				}

				// The cultist has become the star: it sits where he is, and for a while he
				// steers it himself.
				Projectile.Center = owner.Center;
				owner.GetModPlayer<LunaticFormPlayer>().HoldSupernovaPose(Roaming);
			}

			if (Age == 0)
			{
				SoundEngine.PlaySound(SoundID.Item117, Projectile.Center);
			}

			if (Age == GatherTicks)
			{
				// Free to fly: the star now burns whatever it touches.
				Projectile.friendly = true;
				Projectile.localNPCHitCooldown = RoamHitCooldown;
				SoundEngine.PlaySound(SoundID.Item74, Projectile.Center);
			}

			if (Age == ImplodeStart)
			{
				Projectile.friendly = false;
				SoundEngine.PlaySound(SoundID.Item15, Projectile.Center);
			}

			if (Age == BlastStart)
			{
				Detonate();
			}

			if (Gathering)
			{
				Gather();
			}
			else if (Roaming)
			{
				Roam();
			}
			else if (Imploding)
			{
				Implode();
			}
			else
			{
				Blast();
			}

			Projectile.localAI[0]++;
		}

		private void Gather()
		{
			float progress = GatherProgress;

			DragEnemiesIn(GatherReach, PullStrength * progress);
			InwardStreams(GatherReach, (int)MathHelper.Lerp(4f, 14f, progress), MathHelper.Lerp(6f, 14f, progress));

			SpellDistortionSystem.Add(Projectile.Center, StarSize * 2.6f, MathHelper.Lerp(0.3f, 0.75f, progress), DistortionKind.Pinch, 0.2f, HotColor, 0.2f);
			SpellDistortionSystem.Add(Projectile.Center, GatherReach, MathHelper.Lerp(0.2f, 2.2f, progress), DistortionKind.Swirl, 0f, CoolColor, 0.1f * progress);

			// The world dims as the star steals its light.
			SpellDistortionSystem.SetBrightness(-0.35f * progress);
			Shake(progress * 3f);

			Lighting.AddLight(Projectile.Center, new Vector3(1f, 0.85f, 0.6f) * (0.6f + progress * 1.4f));
		}

		private void Roam()
		{
			RecordTrail();

			float remaining = 1f - (Age - GatherTicks) / (float)RoamTicks;
			Vector2 motion = Projectile.position - Projectile.oldPosition;

			DragEnemiesIn(GatherReach * 0.6f, PullStrength * 0.5f);

			SpellDistortionSystem.Add(Projectile.Center, StarSize * 2.4f, 0.6f, DistortionKind.Pinch, 0.2f, HotColor, 0.2f);
			SpellDistortionSystem.Add(Projectile.Center, StarSize * 2f, 6f, DistortionKind.Heat, 0f, HotColor, 0.1f);

			// A shimmering wake stretches behind the star while it moves.
			if (motion.LengthSquared() > 4f)
			{
				SpellDistortionSystem.Add(Projectile.Center, StarSize * 0.45f, 5f, DistortionKind.Beam, 0f, HotColor, 0.15f, (-motion).ToRotation(), motion.Length() * 8f);
			}

			SpellDistortionSystem.SetBrightness(-0.3f);

			for (int i = 0; i < 4; i++)
			{
				Vector2 spawn = Projectile.Center + Main.rand.NextVector2Circular(StarSize * 0.45f, StarSize * 0.45f);
				int type = Main.rand.NextBool() ? DustID.SolarFlare : DustID.WhiteTorch;
				Dust dust = Dust.NewDustPerfect(spawn, type, -motion * 0.2f + Main.rand.NextVector2Circular(2f, 2f), 0, Color.White, Main.rand.NextFloat(1.3f, 2.1f));
				dust.noGravity = true;
			}

			// A ticking warning in the last second before the collapse.
			if (remaining < 0.2f && Age % 10 == 0)
			{
				SoundEngine.PlaySound(SoundID.MaxMana, Projectile.Center);
			}

			Lighting.AddLight(Projectile.Center, new Vector3(1.6f, 1.3f, 0.9f));
		}

		private void RecordTrail()
		{
			if (trail == null)
			{
				trail = new Vector2[TrailLength];

				for (int i = 0; i < TrailLength; i++)
				{
					trail[i] = Projectile.Center;
				}
			}

			for (int i = TrailLength - 1; i > 0; i--)
			{
				trail[i] = trail[i - 1];
			}

			trail[0] = Projectile.Center;
		}

		private void Implode()
		{
			float progress = ImplodeProgress;

			DragEnemiesIn(GatherReach, PullStrength * 2f);
			InwardStreams(GatherReach * (1f - progress * 0.6f), 16, 20f);

			SpellDistortionSystem.Add(Projectile.Center, MathHelper.Lerp(PeakStarDiameter * 2.6f, 900f, progress), 0.9f, DistortionKind.Pinch, 0.05f, CoolColor, 0.3f);
			SpellDistortionSystem.Add(Projectile.Center, GatherReach, MathHelper.Lerp(2.2f, 4.5f, progress), DistortionKind.Swirl, 0f, CoolColor, 0.15f);

			// A held breath of darkness right before the flash.
			SpellDistortionSystem.SetBrightness(MathHelper.Lerp(-0.35f, -0.75f, progress));
			Shake(3f + progress * 3f);

			Lighting.AddLight(Projectile.Center, new Vector3(0.6f, 0.7f, 1f) * 2f);
		}

		private void Detonate()
		{
			Projectile.friendly = true;

			// Enemies scorched while roaming would still be on cooldown; the wave hits each once.
			Array.Clear(Projectile.localNPCImmunity);
			Projectile.localNPCHitCooldown = TotalTicks;

			SoundEngine.PlaySound(SoundID.Item14, Projectile.Center);
			SoundEngine.PlaySound(SoundID.Item62, Projectile.Center);
			SoundEngine.PlaySound(SoundID.Roar, Projectile.Center);

			for (int i = 0; i < 160; i++)
			{
				Vector2 velocity = Main.rand.NextVector2CircularEdge(1f, 1f) * Main.rand.NextFloat(8f, 30f);
				int type = Main.rand.Next(3) switch
				{
					0 => DustID.SolarFlare,
					1 => DustID.IceTorch,
					_ => DustID.WhiteTorch,
				};

				Dust dust = Dust.NewDustPerfect(Projectile.Center, type, velocity, 0, Color.White, Main.rand.NextFloat(1.6f, 2.8f));
				dust.noGravity = true;
			}

			if (!Main.dedServ)
			{
				Main.instance.CameraModifiers.Add(new PunchCameraModifier(Projectile.Center, Main.rand.NextVector2Unit(), 26f, 7f, 45, 2400f, FullName));
			}
		}

		private void Blast()
		{
			float progress = BlastProgress;
			int blastAge = Age - BlastStart;

			// White-out that drains away, with a brief negative-film snap at the start.
			SpellDistortionSystem.SetBrightness(MathHelper.Lerp(0.9f, 0f, MathHelper.Clamp(progress * 2.2f, 0f, 1f)));

			if (blastAge < InvertTicks)
			{
				SpellDistortionSystem.SetInvert(1f - blastAge / (float)InvertTicks);
			}

			SpellDistortionSystem.Add(Projectile.Center, BlastReach, 110f, DistortionKind.Shockwave, progress, HotColor, 0.45f);
			SpellDistortionSystem.Add(Projectile.Center, BlastReach * 0.5f, 9f * (1f - progress), DistortionKind.Heat, 0f, HotColor, 0.2f * (1f - progress));

			EraseHostileShots();
			RingDust();

			Lighting.AddLight(Projectile.Center, new Vector3(1.6f, 1.4f, 1.1f) * (1f - progress));
		}

		// Enemies that resist knockback stay put, like the gravity wells.
		private void DragEnemiesIn(float reach, float strength)
		{
			foreach (NPC npc in Main.ActiveNPCs)
			{
				if (npc.friendly || npc.boss || npc.knockBackResist <= 0f || npc.dontTakeDamage)
				{
					continue;
				}

				float distance = Vector2.Distance(npc.Center, Projectile.Center);

				if (distance > reach || distance < 12f)
				{
					continue;
				}

				Vector2 inward = (Projectile.Center - npc.Center) / distance;
				npc.velocity += inward * strength * (1f - distance / reach) * npc.knockBackResist;
			}
		}

		private void InwardStreams(float reach, int count, float speed)
		{
			for (int i = 0; i < count; i++)
			{
				Vector2 spawn = Projectile.Center + Main.rand.NextVector2CircularEdge(reach, reach) * Main.rand.NextFloat(0.35f, 1f);
				Vector2 velocity = (Projectile.Center - spawn).SafeNormalize(Vector2.Zero).RotatedBy(0.5f) * speed;
				int type = Main.rand.NextBool(3) ? DustID.IceTorch : DustID.WhiteTorch;

				Dust dust = Dust.NewDustPerfect(spawn, type, velocity, 0, Color.White, Main.rand.NextFloat(1.1f, 1.9f));
				dust.noGravity = true;
				dust.fadeIn = 1.2f;
			}
		}

		// The wave wipes out enemy fire as it passes.
		private void EraseHostileShots()
		{
			float radius = WaveRadius;

			foreach (Projectile shot in Main.ActiveProjectiles)
			{
				if (!shot.hostile || shot.friendly || Vector2.Distance(shot.Center, Projectile.Center) > radius)
				{
					continue;
				}

				Dust.NewDustPerfect(shot.Center, DustID.WhiteTorch, Main.rand.NextVector2Circular(3f, 3f), 0, Color.White, 1.5f).noGravity = true;
				shot.Kill();
			}
		}

		private void RingDust()
		{
			float radius = WaveRadius;
			int count = (int)MathHelper.Lerp(40f, 10f, BlastProgress);

			for (int i = 0; i < count; i++)
			{
				Vector2 direction = Main.rand.NextVector2Unit();
				int type = Main.rand.NextBool() ? DustID.SolarFlare : DustID.IceTorch;

				Dust dust = Dust.NewDustPerfect(Projectile.Center + direction * radius, type, direction * 6f, 0, Color.White, 1.8f * (1f - BlastProgress) + 0.6f);
				dust.noGravity = true;
			}
		}

		private void Shake(float strength)
		{
			if (Main.dedServ || strength <= 0f || Age % 6 != 0)
			{
				return;
			}

			Main.instance.CameraModifiers.Add(new PunchCameraModifier(Projectile.Center, Main.rand.NextVector2Unit(), strength, 12f, 8, 1600f));
		}

		public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox)
		{
			if (Roaming)
			{
				return targetHitbox.Intersects(Utils.CenteredRectangle(Projectile.Center, new Vector2(RoamHitDiameter)));
			}

			if (!Blasting)
			{
				return false;
			}

			// Anything the wave front has already swept over is hit.
			Vector2 closest = Vector2.Clamp(Projectile.Center, targetHitbox.TopLeft(), targetHitbox.BottomRight());
			return Vector2.Distance(closest, Projectile.Center) <= WaveRadius;
		}

		public override void ModifyHitNPC(NPC target, ref NPC.HitModifiers modifiers)
		{
			modifiers.HitDirectionOverride = target.Center.X < Projectile.Center.X ? -1 : 1;

			// Ramming is meant to harass; the detonation is the real payoff.
			if (Roaming)
			{
				modifiers.SourceDamage *= RoamDamageRatio;
				modifiers.Knockback *= 0.4f;
			}
		}

		public override bool PreDraw(ref Color lightColor)
		{
			burst ??= ModContent.Request<Texture2D>("LunaticMovset/Content/Assets/Utils/Projectile_Burst_Core", AssetRequestMode.ImmediateLoad);
			spark ??= ModContent.Request<Texture2D>("LunaticMovset/Content/Assets/Utils/Particle_White_Shine_4_Point_Star", AssetRequestMode.ImmediateLoad);
			explosion ??= ModContent.Request<Texture2D>("LunaticMovset/Content/Assets/Utils/Projectile_White_Explosion", AssetRequestMode.ImmediateLoad);

			Vector2 center = Projectile.Center - Main.screenPosition;

			if (Blasting)
			{
				DrawBlast(center);
			}
			else
			{
				DrawStar(center);
			}

			return false;
		}

		private void DrawStar(Vector2 center)
		{
			Texture2D star = Terraria.GameContent.TextureAssets.Projectile[Type].Value;
			float size = StarSize;
			float time = Age * 0.05f;
			float flicker = 0.9f + 0.1f * (float)Math.Sin(Age * 0.45f);
			Color outer = Imploding ? CoolColor : HotColor;

			if (Roaming && trail != null)
			{
				// Fading copies along the recent path, drawn behind the star.
				for (int i = TrailLength - 1; i > 0; i--)
				{
					float fade = 1f - i / (float)TrailLength;
					Vector2 position = trail[i] - Main.screenPosition;

					DrawHalo(position, HotColor * (0.35f * fade), size * 1.6f * fade);
					Main.EntitySpriteDraw(star, position, null, Color.White * (0.5f * fade), time, star.Size() / 2f, size * fade / star.Width, SpriteEffects.None, 0);
				}
			}

			DrawHalo(center, CoolColor * 0.3f, size * 3.4f * flicker);
			DrawHalo(center, outer * 0.75f, size * 2f * flicker);

			Main.EntitySpriteDraw(star, center, null, Color.White, time, star.Size() / 2f, size / star.Width, SpriteEffects.None, 0);
			Main.EntitySpriteDraw(star, center, null, CoreColor * 0.6f, -time * 1.6f, star.Size() / 2f, size * 0.7f / star.Width, SpriteEffects.None, 0);

			// Four-point glints that spin faster as the star tightens.
			Texture2D glint = spark.Value;
			float spin = time * (Imploding ? 6f : 1.5f);
			float glintScale = size / glint.Width * (Imploding ? 2.6f : 1.5f);

			Main.EntitySpriteDraw(glint, center, null, Color.White, spin, glint.Size() / 2f, glintScale, SpriteEffects.None, 0);
			Main.EntitySpriteDraw(glint, center, null, CoolColor, -spin + MathHelper.PiOver4, glint.Size() / 2f, glintScale * 0.75f, SpriteEffects.None, 0);
		}

		private void DrawBlast(Vector2 center)
		{
			float progress = BlastProgress;
			float fade = 1f - progress;

			// The explosion sprite plays out at the core while a glow ring rides the wave.
			int frameHeight = explosion.Height() / ExplosionFrames;
			int frame = (int)MathHelper.Clamp(progress * 1.6f * ExplosionFrames, 0f, ExplosionFrames - 1);
			Rectangle source = new Rectangle(0, frame * frameHeight, explosion.Width(), frameHeight);
			float coreScale = MathHelper.Lerp(600f, 900f, progress) / explosion.Width();

			Main.EntitySpriteDraw(explosion.Value, center, source, HotColor * fade, 0f, source.Size() / 2f, coreScale, SpriteEffects.None, 0);

			DrawHalo(center, CoreColor * (fade * fade), MathHelper.Lerp(500f, 200f, progress));
			DrawHalo(center, HotColor * (0.5f * fade), WaveRadius * 2f);
		}

		private void DrawHalo(Vector2 center, Color color, float diameter)
		{
			Main.EntitySpriteDraw(burst.Value, center, HaloFrame, color, 0f, HaloOrigin, diameter / HaloContentDiameter, SpriteEffects.None, 0);
		}
	}
}
