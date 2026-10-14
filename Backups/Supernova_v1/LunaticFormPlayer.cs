using System;
using LunaticMovset.Common;
using LunaticMovset.Content.Buffs;
using LunaticMovset.Content.Items;
using LunaticMovset.Content.Projectiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace LunaticMovset.Content.Players
{
	public class LunaticFormPlayer : ModPlayer
	{
		public const int SphereCooldownMax = 28;
		public const int TeleportCooldownMax = 16;
		public const int DeathrayCooldownMax = 70;
		public const int DeathrayDamage = 35;
		public const int RitualCooldownMax = 90;
		public const int RitualDamage = 121;
		public const int CrystalDamage = 29;
		public const int CrystalsPerVolley = 2;
		public const int CrystalVolleyInterval = 5;
		public const float CrystalSpread = 260f;
		public const int ShieldCooldownMax = 420;
		public const int OrbCooldownMax = 60;
		public const int OrbDamage = 44;
		public const float OrbSpeed = 13f;
		public const int OrbMaxChargeTicks = 90;
		public const int RenewalCooldownMax = 300;
		public const int RenewalDuration = 600;
		public const int FrenzyCooldownMax = 300;
		public const int FrenzyDuration = 480;
		public const int CollapseCooldownMax = 195;
		public const int CloneCooldownMax = 600;
		public const int CloneCount = 3;
		public const int DragonCooldownMax = 660;
		public const int DragonDamage = 94;
		public const int SupernovaCooldownMax = 3600;
		public const int SupernovaDamage = 650;
		public const float SupernovaRoamSpeed = 26f;
		public const float SupernovaRoamAcceleration = 0.3f;

		private static readonly string[] PlanetNames = { "Nebula", "Solar", "Vortex", "Stardust", "Black Hole" };
		private static readonly Color[] PlanetColors = { new Color(220, 120, 255), new Color(255, 160, 60), new Color(90, 230, 180), new Color(130, 180, 255), new Color(160, 110, 220) };
		private static readonly int[] PlanetDamage = { 176, 154, 37, 0, 200 };
		public const int BodyFrameCount = 16;

		private const int GroundedFrame = 0;
		private const int TakeoffFirstFrame = 1;
		private const int TakeoffLastFrame = 3;
		private const int FloatFirstFrame = 4;
		private const int FloatLastFrame = 6;
		private const int SphereCastFirstFrame = 7;
		private const int SphereCastLastFrame = 9;
		private const int BeamFirstFrame = 10;
		private const int BeamLastFrame = 12;
		private const int SummonFirstFrame = 13;
		private const int SummonLastFrame = 15;

		private const int SphereBaseDamage = 28;
		private const int SphereReleaseTicks = 18;
		private const float SphereSpawnHeight = 26f;
		private const float SphereHalfSize = 48f;
		private const int SummonAnimationTicks = 24;
		private const int OrbPoseTicks = 18;
		private const int RainPoseTicks = 6;
		private const int TeleportGlowTicks = 40;
		private const int TakeoffTicks = 18;

		private const float MovementThreshold = 0.3f;
		private const float FloatSpeed = 6.5f;
		private const float FloatAcceleration = 0.18f;
		private const float SprintMultiplier = 1.8f;
		private const float DashSpeed = 30f;
		private const float DashEase = 0.11f;
		private const int DashTicks = 22;
		private const int DashCooldownMax = 26;
		private const float TeleportDistance = 320f;
		private const float DriftCutoff = 0.35f;
		private const int DoubleTapWindow = 15;
		private const int BaseLifeMax = 100;
		private const int PeakLifeMax = 500;
		private const int BaseManaMax = 20;
		private const int PeakManaMax = 200;
		private const float PeakSpellPower = 2.5f;
		private const float PeakDurationScale = 1.75f;
		private const int TrailPoints = 5;
		private const int TrailSpacing = 4;

		public bool Transformed;
		public bool ChargingSphere { get; private set; }
		public bool RainingCrystals { get; private set; }
		public bool ChargingOrb { get; private set; }
		public bool HoldingCollapse { get; private set; }
		public bool HoverLocked { get; private set; }

		// Set each tick by the mask's accessory update, cleared in ResetEffects.
		public bool MaskEquipped;

		// Counts down after a teleport while the blue seal lingers behind the cultist.
		public int TeleportGlow { get; private set; }

		public const int TeleportGlowMax = TeleportGlowTicks;
		public int BodyFrame { get; private set; }

		// Recent positions used to smear afterimages behind the cultist while he moves.
		public Vector2[] Trail { get; } = new Vector2[TrailPoints * TrailSpacing];

		// Every spell scales with how far the character's life and mana pools have been
		// built up, so the form grows with the run instead of being flat from the start.
		// 0 for a fresh character, 1 once both life and mana are maxed out.
		public float PoolProgress
		{
			get
			{
				float lifeProgress = MathHelper.Clamp((Player.statLifeMax2 - BaseLifeMax) / (float)(PeakLifeMax - BaseLifeMax), 0f, 1f);
				float manaProgress = MathHelper.Clamp((Player.statManaMax2 - BaseManaMax) / (float)(PeakManaMax - BaseManaMax), 0f, 1f);

				return (lifeProgress + manaProgress) / 2f;
			}
		}

		public float SpellPower
		{
			get
			{
				float progress = PoolProgress;
				float power = MathHelper.Lerp(1f, PeakSpellPower, progress);

				return Player.HasBuff<LunarFrenzy>() ? power * LunarFrenzy.PowerMultiplier(progress) : power;
			}
		}

		// Ward buffs last longer as the pools grow.
		public int ScaledDuration(int baseTicks)
		{
			return (int)(baseTicks * MathHelper.Lerp(1f, PeakDurationScale, PoolProgress));
		}

		public int ScaledDamage(int baseDamage)
		{
			return (int)(baseDamage * SpellPower);
		}

		// Control swaps a spell to its corrupted counterpart; shift selects the second set.
		public static bool CorruptedStanceHeld => Main.keyState.IsKeyDown(Keys.LeftControl) || Main.keyState.IsKeyDown(Keys.RightControl);

		public static bool SecondStanceHeld => Main.keyState.IsKeyDown(Keys.LeftShift) || Main.keyState.IsKeyDown(Keys.RightShift);

		// Left Alt only: on ABNT2 layouts the right Alt is AltGr, which Windows reports as
		// Ctrl+Alt and would also trip the corrupted stance.
		public static bool WardStanceHeld => Main.keyState.IsKeyDown(Keys.LeftAlt);

		private int sphereCooldown;
		private int teleportCooldown;
		private int bodyFrameTimer;
		private int sphereCastTimer;
		private int deathrayCooldown;
		private int ritualCooldown;
		private int crystalVolleyTimer;
		private int shieldCooldown;
		private int orbCooldown;
		private int orbCharge;
		private int renewalCooldown;
		private int frenzyCooldown;
		private int collapseCooldown;
		private int cloneCooldown;
		private int dragonCooldown;
		private int supernovaCooldown;
		private int supernovaLock;
		private bool supernovaRoaming;
		private bool wasUltimateKey;
		private int selectedPlanet;
		private bool wasCycleKey;
		private int beamPoseTimer;
		private int summonAnimationTimer;
		private int takeoffTimer;
		private int doubleTapTimer;
		private bool wasGrounded;
		private bool wasControlLeft;
		private bool wasControlRight;
		private int dashTimer;
		private int dashCooldown;
		private Vector2 dashDirection;
		private Vector2 lastTapDirection;
		private bool wasControlUp;
		private bool wasControlDown;
		private bool wasFormKey;
		private bool wasControlUseItem;
		private bool wasControlUseTile;
		private bool wasMouseMiddle;
		private bool hasReceivedStarterItems;

		public override void SaveData(TagCompound tag)
		{
			if (hasReceivedStarterItems)
			{
				tag["hasReceivedStarterItems"] = true;
			}
		}

		public override void LoadData(TagCompound tag)
		{
			hasReceivedStarterItems = tag.ContainsKey("hasReceivedStarterItems");
		}

		public override void OnEnterWorld()
		{
			if (hasReceivedStarterItems)
			{
				return;
			}

			hasReceivedStarterItems = true;
			Player.QuickSpawnItem(Player.GetSource_Misc("LunaticMovsetStarter"), ModContent.ItemType<CultistMask>());
		}

		public override void ResetEffects()
		{
			MaskEquipped = false;
		}

		public void ToggleForm()
		{
			Transformed = !Transformed;

			// The change of form knocks a wide ring through the air.
			SpellDistortionSystem.AddPulse(Player.Center, 420f, 36f, 30, new Color(255, 215, 90), 0.3f);

			if (!Transformed)
			{
				ChargingSphere = false;
				RainingCrystals = false;
				ChargingOrb = false;
				Player.ClearBuff(ModContent.BuffType<LunaticForm>());
			}
		}

		public override void PostUpdateMiscEffects()
		{
			if (TeleportGlow > 0)
			{
				TeleportGlow--;

				// Blue sparks cling to the cultist for a moment after arriving.
				if (Main.rand.NextBool(2))
				{
					Dust dust = Dust.NewDustDirect(Player.position, Player.width, Player.height, DustID.IceTorch, 0f, 0f, 0, default, 1.3f);
					dust.noGravity = true;
					dust.velocity *= 0.4f;
				}
			}

			if (!Transformed)
			{
				return;
			}

			Player.AddBuff(ModContent.BuffType<LunaticForm>(), 2);

			UpdateBodyFrame();
			RecordTrail();
		}

		private void RecordTrail()
		{
			for (int i = Trail.Length - 1; i > 0; i--)
			{
				Trail[i] = Trail[i - 1];
			}

			Trail[0] = Player.Center;
		}

		public override void PreUpdateMovement()
		{
			if (Player.whoAmI == Main.myPlayer)
			{
				UpdateFormToggle();
			}

			if (!Transformed)
			{
				return;
			}

			if (supernovaLock > 0)
			{
				supernovaLock--;
			}

			Float();

			if (Player.whoAmI == Main.myPlayer)
			{
				UpdateSupernova();
				UpdateAbilityInput();
			}
		}

		// Carrying the mask anywhere in the inventory is enough; it does not have to be held.
		private void UpdateFormToggle()
		{
			bool keyDown = Main.keyState.IsKeyDown(Keys.F) && !Main.playerInventory && !Main.editSign && !Main.editChest;
			bool pressed = keyDown && !wasFormKey;
			wasFormKey = keyDown;

			// HasItem only scans the inventory, so an equipped mask is tracked separately.
			if (!pressed || !(MaskEquipped || Player.HasItem(ModContent.ItemType<CultistMask>())))
			{
				return;
			}

			ToggleForm();
		}

		// R is vanilla's quick mount and also casts the supernova; the cultist flies on his
		// own, so mounting is simply switched off while transformed.
		public override void SetControls()
		{
			if (Transformed)
			{
				Player.controlMount = false;
			}
		}

		// In boss form the player's own items are replaced by the cultist's moveset,
		// so the mask stays usable purely to leave the form.
		public override bool CanUseItem(Item item)
		{
			return !Transformed || item.type == ModContent.ItemType<CultistMask>();
		}

		private void Float()
		{
			Player.gravity = 0f;
			Player.noFallDmg = true;

			float topSpeed = FloatSpeed * (SecondStanceHeld ? SprintMultiplier : 1f);
			float acceleration = FloatAcceleration;

			if (CastingSupernova)
			{
				dashTimer = 0;

				if (!supernovaRoaming)
				{
					Player.velocity = Vector2.Zero;
					return;
				}

				topSpeed = SupernovaRoamSpeed;
				// Otherwise vanilla clamps the dive to its normal fall speed.
				Player.maxFallSpeed = SupernovaRoamSpeed;
				acceleration = SupernovaRoamAcceleration;
			}

			if (Player.HasBuff<LunarFrenzy>())
			{
				topSpeed *= LunarFrenzy.SpeedMultiplier(PoolProgress);
			}

			// The dash keeps its burst then eases into normal flight instead of stopping dead.
			if (dashTimer > 0)
			{
				dashTimer--;
				Player.velocity = Vector2.Lerp(Player.velocity, dashDirection * topSpeed, DashEase);
				return;
			}

			Vector2 input = Vector2.Zero;

			if (Player.controlLeft)
			{
				input.X -= 1f;
			}

			if (Player.controlRight)
			{
				input.X += 1f;
			}

			if (Player.controlUp || Player.controlJump)
			{
				input.Y -= 1f;
			}

			if (Player.controlDown)
			{
				input.Y += 1f;
			}

			if (input != Vector2.Zero)
			{
				input.Normalize();
				Player.velocity = Vector2.Lerp(Player.velocity, input * topSpeed, acceleration);
				return;
			}

			// Lerping toward zero never quite arrives, and that leftover drift reads as
			// slowly sinking. Locked hover snaps it instead of easing.
			if (HoverLocked)
			{
				Player.velocity = Vector2.Zero;
				return;
			}

			Player.velocity = Vector2.Lerp(Player.velocity, Vector2.Zero, acceleration);

			if (Player.velocity.LengthSquared() < DriftCutoff * DriftCutoff)
			{
				Player.velocity = Vector2.Zero;
			}
		}

		private void UpdateAbilityInput()
		{
			if (doubleTapTimer > 0)
			{
				doubleTapTimer--;
			}

			if (dashCooldown > 0)
			{
				dashCooldown--;
			}

			if (teleportCooldown > 0)
			{
				teleportCooldown--;
			}

			if (sphereCooldown > 0)
			{
				sphereCooldown--;
			}

			if (deathrayCooldown > 0)
			{
				deathrayCooldown--;
			}

			if (ritualCooldown > 0)
			{
				ritualCooldown--;
			}

			if (shieldCooldown > 0)
			{
				shieldCooldown--;
			}

			if (orbCooldown > 0)
			{
				orbCooldown--;
			}

			if (renewalCooldown > 0)
			{
				renewalCooldown--;
			}

			if (frenzyCooldown > 0)
			{
				frenzyCooldown--;
			}

			if (collapseCooldown > 0)
			{
				collapseCooldown--;
			}

			if (cloneCooldown > 0)
			{
				cloneCooldown--;
			}

			if (dragonCooldown > 0)
			{
				dragonCooldown--;
			}

			// Terraria's own release flags are already updated for this frame by the time
			// this hook runs, so fresh presses are tracked here instead.
			Vector2 tap = FreshDirectionTap();
			bool pressedAttack = Player.controlUseItem && !wasControlUseItem;
			bool pressedBeam = Main.mouseMiddle && !wasMouseMiddle && !Main.playerInventory;
			bool pressedRitual = Player.controlUseTile && !wasControlUseTile;
			bool cycleDown = Main.keyState.IsKeyDown(Keys.Q);
			bool pressedCycle = cycleDown && !wasCycleKey;
			wasCycleKey = cycleDown;

			wasControlUseItem = Player.controlUseItem;
			wasControlUseTile = Player.controlUseTile;
			wasMouseMiddle = Main.mouseMiddle;

			// Nothing else can be cast while the supernova gathers.
			if (CastingSupernova)
			{
				HoldingCollapse = false;
				return;
			}

			// Clicking while holding the mask is meant to leave the form, not to attack.
			bool holdingMask = Player.HeldItem.type == ModContent.ItemType<CultistMask>();
			bool corrupted = CorruptedStanceHeld;
			bool second = SecondStanceHeld;
			bool ward = WardStanceHeld;

			HoldingCollapse = Main.mouseMiddle && second && !ward;

			if (HoldingCollapse && Player.ownedProjectileCounts[ModContent.ProjectileType<BlackHole>()] > 0)
			{
				summonAnimationTimer = Math.Max(summonAnimationTimer, RainPoseTicks);
			}

			if (ward)
			{
				// Alt+click favourites items in the inventory, so wards stay off while it is open.
				if (!Main.playerInventory && !ChargingSphere)
				{
					if (pressedAttack && !holdingMask && shieldCooldown == 0)
					{
						CastShield();
					}

					if (pressedBeam && renewalCooldown == 0)
					{
						CastRenewal();
					}

					if (pressedRitual && frenzyCooldown == 0)
					{
						CastFrenzy();
					}
				}
			}
			else
			{
				RouteOffensiveClicks(pressedAttack, pressedBeam, pressedRitual, holdingMask, corrupted, second);
			}

			if (pressedCycle)
			{
				CyclePlanet();
			}

			UpdateCrystalRain(second, ward, holdingMask);
			UpdateOrbCharge(ward);

			if (ChargingSphere && (!Player.controlUseItem || holdingMask))
			{
				ChargingSphere = false;
				ReleaseSphere();
			}

			if (tap == Vector2.Zero)
			{
				return;
			}

			if (tap == lastTapDirection && doubleTapTimer > 0)
			{
				doubleTapTimer = 0;
				lastTapDirection = Vector2.Zero;
				OnDoubleTap(tap, second);
				return;
			}

			lastTapDirection = tap;
			doubleTapTimer = DoubleTapWindow;
		}

		private void RouteOffensiveClicks(bool pressedAttack, bool pressedBeam, bool pressedRitual, bool holdingMask, bool corrupted, bool second)
		{
			if (pressedAttack && !holdingMask && !ChargingSphere && !RainingCrystals)
			{
				if (second)
				{
					StartCrystalRain();
				}
				else if (sphereCooldown == 0)
				{
					ChargingSphere = true;

					if (corrupted)
					{
						BeginSphere<VoidSphere>();
					}
					else
					{
						BeginSphere<PhantasmalSphere>();
					}
				}
			}

			if (pressedBeam && !ChargingSphere)
			{
				if (second)
				{
					if (collapseCooldown == 0)
					{
						CastPlanet();
					}
				}
				else if (corrupted)
				{
					if (cloneCooldown == 0)
					{
						SummonClones();
					}
				}
				else if (deathrayCooldown == 0)
				{
					FireDeathray();
				}
			}

			if (pressedRitual && !ChargingSphere)
			{
				if (second)
				{
					if (ritualCooldown == 0)
					{
						CastRitual();
					}
				}
				else if (corrupted)
				{
					if (dragonCooldown == 0)
					{
						SummonDragon();
					}
				}
				else if (orbCooldown == 0 && !ChargingOrb)
				{
					ChargingOrb = true;
					orbCharge = 0;
				}
			}
		}

		private Vector2 FreshDirectionTap()
		{
			Vector2 tap = Vector2.Zero;

			if (Player.controlRight && !wasControlRight)
			{
				tap = Vector2.UnitX;
			}
			else if (Player.controlLeft && !wasControlLeft)
			{
				tap = -Vector2.UnitX;
			}
			else if (Player.controlUp && !wasControlUp)
			{
				tap = -Vector2.UnitY;
			}
			else if (Player.controlDown && !wasControlDown)
			{
				tap = Vector2.UnitY;
			}

			wasControlRight = Player.controlRight;
			wasControlLeft = Player.controlLeft;
			wasControlUp = Player.controlUp;
			wasControlDown = Player.controlDown;

			return tap;
		}

		// Sprinting turns every double tap into a dash; otherwise the horizontal ones
		// teleport and a double tap up pins the hover.
		private void OnDoubleTap(Vector2 direction, bool sprinting)
		{
			if (sprinting)
			{
				if (dashCooldown == 0)
				{
					Dash(direction);
				}

				return;
			}

			if (direction.Y < 0f)
			{
				ToggleHover();
				return;
			}

			if (direction.X != 0f && teleportCooldown == 0)
			{
				TeleportTowardCursor();
				teleportCooldown = TeleportCooldownMax;
				summonAnimationTimer = SummonAnimationTicks;
			}
		}

		private void Dash(Vector2 direction)
		{
			dashCooldown = DashCooldownMax;
			dashTimer = DashTicks;
			dashDirection = direction;

			Player.velocity = direction * DashSpeed;
			SoundEngine.PlaySound(SoundID.Item104, Player.Center);
			SpellDistortionSystem.AddPulse(Player.Center, 190f, 22f, 18, new Color(200, 170, 255), 0.2f);

			for (int i = 0; i < 18; i++)
			{
				Dust dust = Dust.NewDustDirect(Player.position, Player.width, Player.height, DustID.ShadowbeamStaff);
				dust.noGravity = true;
				dust.velocity = -direction * Main.rand.NextFloat(2f, 6f);
			}
		}

		private void TeleportTowardCursor()
		{
			Vector2 direction = (Main.MouseWorld - Player.Center).SafeNormalize(Vector2.UnitX);
			// Teleport takes a top-left position, not a center.
			Vector2 destination = Player.position + direction * TeleportDistance;

			TeleportBurst(direction);

			// The vanilla styles leave a purple shimmer on the player; the cultist uses his own
			// blue effect, so pick the plain style and clear the shimmer it would start.
			Player.Teleport(destination, TeleportationStyleID.DebugTeleport);
			Player.teleportTime = 0f;
			Player.velocity = direction * 2f;

			TeleportBurst(direction);
			TeleportGlow = TeleportGlowTicks;
		}

		private void TeleportBurst(Vector2 direction)
		{
			// Space folds at both ends of the jump.
			SpellDistortionSystem.AddPulse(Player.Center, 260f, 30f, 22, new Color(90, 170, 255), 0.3f);

			for (int i = 0; i < 26; i++)
			{
				int type = Main.rand.NextBool(3) ? DustID.IceTorch : DustID.BlueTorch;
				Vector2 velocity = Main.rand.NextVector2Circular(5f, 5f) + direction * Main.rand.NextFloat(1f, 4f);

				Dust dust = Dust.NewDustPerfect(Player.Center + Main.rand.NextVector2Circular(14f, 22f), type, velocity, 0, Color.White, Main.rand.NextFloat(1.2f, 1.9f));
				dust.noGravity = true;
			}
		}

		private void UpdateBodyFrame()
		{
			// Checked against the tiles rather than velocity: the float code zeroes velocity
			// when idle, which would otherwise read as standing on the ground mid-air.
			bool grounded = !HoverLocked && Collision.SolidCollision(Player.position + new Vector2(0f, Player.height), Player.width, 4);
			bool moving = Math.Abs(Player.velocity.X) > MovementThreshold;

			// Only a deliberate ascent plays the takeoff; drifting off a ledge does not.
			if (wasGrounded && !grounded && Player.velocity.Y < 0f)
			{
				takeoffTimer = TakeoffTicks;
			}

			wasGrounded = grounded;

			if (beamPoseTimer > 0)
			{
				beamPoseTimer--;
				AnimateRange(BeamFirstFrame, BeamLastFrame, 7);
				return;
			}

			if (ChargingSphere || sphereCastTimer > 0)
			{
				if (sphereCastTimer > 0)
				{
					sphereCastTimer--;
				}

				AnimateRange(SphereCastFirstFrame, SphereCastLastFrame, 9);
				return;
			}

			if (summonAnimationTimer > 0)
			{
				summonAnimationTimer--;
				AnimateRange(SummonFirstFrame, SummonLastFrame, 8);
				return;
			}

			if (grounded && !moving)
			{
				takeoffTimer = 0;
				SetFrame(GroundedFrame);
				return;
			}

			if (takeoffTimer > 0)
			{
				takeoffTimer--;
				AnimateRange(TakeoffFirstFrame, TakeoffLastFrame, 6);
				return;
			}

			AnimateRange(FloatFirstFrame, FloatLastFrame, 12);
		}

		private void SetFrame(int frame)
		{
			BodyFrame = frame;
			bodyFrameTimer = 0;
		}

		private void AnimateRange(int firstFrame, int lastFrame, int ticksPerFrame)
		{
			if (BodyFrame < firstFrame || BodyFrame > lastFrame)
			{
				SetFrame(firstFrame);
				return;
			}

			bodyFrameTimer++;

			if (bodyFrameTimer >= ticksPerFrame)
			{
				bodyFrameTimer = 0;
				BodyFrame = BodyFrame == lastFrame ? firstFrame : BodyFrame + 1;
			}
		}

		public override void HideDrawLayers(PlayerDrawSet drawInfo)
		{
			if (!Transformed)
			{
				return;
			}

			PlayerDrawLayers.ArmOverItem.Hide();
			PlayerDrawLayers.HandOnAcc.Hide();
			PlayerDrawLayers.BladedGlove.Hide();
			PlayerDrawLayers.ProjectileOverArm.Hide();
			PlayerDrawLayers.Skin.Hide();
			PlayerDrawLayers.Leggings.Hide();
			PlayerDrawLayers.Shoes.Hide();
			PlayerDrawLayers.Robe.Hide();
			PlayerDrawLayers.SkinLongCoat.Hide();
			PlayerDrawLayers.ArmorLongCoat.Hide();
			PlayerDrawLayers.Torso.Hide();
			PlayerDrawLayers.Head.Hide();
			PlayerDrawLayers.HeadBack.Hide();
			PlayerDrawLayers.HairBack.Hide();
			PlayerDrawLayers.FaceAcc.Hide();
			PlayerDrawLayers.NeckAcc.Hide();
			PlayerDrawLayers.WaistAcc.Hide();
			PlayerDrawLayers.BackAcc.Hide();
			PlayerDrawLayers.OffhandAcc.Hide();
			PlayerDrawLayers.FrontAccBack.Hide();
			PlayerDrawLayers.FrontAccFront.Hide();
			PlayerDrawLayers.Wings.Hide();
			PlayerDrawLayers.Tails.Hide();
			PlayerDrawLayers.Shield.Hide();
			PlayerDrawLayers.SolarShield.Hide();
			PlayerDrawLayers.Backpacks.Hide();
			PlayerDrawLayers.BalloonAcc.Hide();
			PlayerDrawLayers.JimsCloak.Hide();
			PlayerDrawLayers.ForbiddenSetRing.Hide();
			PlayerDrawLayers.LeinforsHairShampoo.Hide();
			PlayerDrawLayers.Carpet.Hide();
			PlayerDrawLayers.PortableStool.Hide();
			PlayerDrawLayers.EyebrellaCloud.Hide();
			PlayerDrawLayers.BeetleBuff.Hide();
			PlayerDrawLayers.CaptureTheGem.Hide();
			PlayerDrawLayers.IceBarrier.Hide();
		}

		// Called by the beam each tick it is alive so the cultist keeps the firing pose.
		public void HoldBeamPose()
		{
			beamPoseTimer = 4;
		}

		// Called every tick by the supernova until it detonates: the cultist has become the
		// star, so he is hidden, untouchable and locked out of other spells. While roaming
		// he steers the star at high speed; otherwise he is rooted in place.
		public void HoldSupernovaPose(bool roaming)
		{
			supernovaLock = 2;
			supernovaRoaming = roaming;
		}

		public bool CastingSupernova => supernovaLock > 0;

		// Test item: keeps the ultimate permanently ready.
		public void ResetSupernovaCooldown()
		{
			supernovaCooldown = 0;
		}

		public override bool FreeDodge(Player.HurtInfo info)
		{
			return CastingSupernova;
		}

		private void UpdateSupernova()
		{
			if (supernovaCooldown > 0)
			{
				supernovaCooldown--;

				if (supernovaCooldown == 0)
				{
					CombatText.NewText(Player.getRect(), new Color(255, 230, 150), "Supernova pronta!");
					SoundEngine.PlaySound(SoundID.MaxMana, Player.Center);
				}
			}

			bool keyDown = Main.keyState.IsKeyDown(Keys.R) && !Main.drawingPlayerChat && !Main.editSign && !Main.editChest;
			bool pressed = keyDown && !wasUltimateKey;
			wasUltimateKey = keyDown;

			if (!pressed || CastingSupernova)
			{
				return;
			}

			if (supernovaCooldown > 0)
			{
				CombatText.NewText(Player.getRect(), Color.Gray, $"{supernovaCooldown / 60 + 1}s");
				return;
			}

			supernovaCooldown = SupernovaCooldownMax;
			var source = Player.GetSource_Misc("LunaticFormSupernova");
			Projectile.NewProjectile(source, Player.Center, Vector2.Zero, ModContent.ProjectileType<Supernova>(), ScaledDamage(SupernovaDamage), 14f, Player.whoAmI);
		}

		private void FireDeathray()
		{
			deathrayCooldown = DeathrayCooldownMax;

			var source = Player.GetSource_Misc("LunaticFormDeathray");
			Vector2 direction = (Main.MouseWorld - Player.Center).SafeNormalize(Vector2.UnitX);

			SoundEngine.PlaySound(SoundID.Zombie104, Player.Center);
			Projectile.NewProjectile(source, Player.Center, direction, ModContent.ProjectileType<PhantasmalDeathray>(), ScaledDamage(DeathrayDamage), 2f, Player.whoAmI);
		}

		private void StartCrystalRain()
		{
			RainingCrystals = true;
			crystalVolleyTimer = 0;
			SoundEngine.PlaySound(SoundID.Item120, Main.MouseWorld);
		}

		// Keeps the storm going while shift and the left button stay held. It follows the
		// cursor, so the rain can be dragged across the field.
		private void UpdateCrystalRain(bool second, bool ward, bool holdingMask)
		{
			if (!RainingCrystals)
			{
				return;
			}

			if (!Player.controlUseItem || !second || ward || holdingMask)
			{
				RainingCrystals = false;
				return;
			}

			summonAnimationTimer = System.Math.Max(summonAnimationTimer, RainPoseTicks);

			if (--crystalVolleyTimer > 0)
			{
				return;
			}

			crystalVolleyTimer = CrystalVolleyInterval;

			var source = Player.GetSource_Misc("LunaticFormCrystals");
			Vector2 target = Main.MouseWorld;

			for (int i = 0; i < CrystalsPerVolley; i++)
			{
				// Spread them out and stagger their height so they land raggedly.
				Vector2 spawn = target + new Vector2(Main.rand.NextFloat(-CrystalSpread, CrystalSpread), -Main.rand.NextFloat(420f, 820f));
				Vector2 velocity = new Vector2(Main.rand.NextFloat(-1.5f, 1.5f), Main.rand.NextFloat(4f, 7f));

				Projectile.NewProjectile(source, spawn, velocity, ModContent.ProjectileType<IceCrystal>(), ScaledDamage(CrystalDamage), 1.5f, Player.whoAmI);
			}
		}

		private void ToggleHover()
		{
			HoverLocked = !HoverLocked;

			CombatText.NewText(Player.getRect(), HoverLocked ? Color.LightSkyBlue : Color.Gray, HoverLocked ? "Voo fixo" : "Voo livre");
			SoundEngine.PlaySound(SoundID.MenuTick, Player.Center);
		}

		private void CyclePlanet()
		{
			selectedPlanet = (selectedPlanet + 1) % PlanetNames.Length;
			CombatText.NewText(Player.getRect(), PlanetColors[selectedPlanet], PlanetNames[selectedPlanet]);
			SoundEngine.PlaySound(SoundID.MenuTick, Player.Center);
		}

		private void CastPlanet()
		{
			collapseCooldown = CollapseCooldownMax;
			summonAnimationTimer = SummonAnimationTicks;

			var source = Player.GetSource_Misc("LunaticFormPlanet");
			int type = selectedPlanet switch
			{
				1 => ModContent.ProjectileType<SolarFlare>(),
				2 => ModContent.ProjectileType<VortexStorm>(),
				3 => ModContent.ProjectileType<StardustField>(),
				4 => ModContent.ProjectileType<BlackHole>(),
				_ => ModContent.ProjectileType<NebulaCollapse>()
			};

			// The black hole opens around the cultist himself; the other worlds go to the cursor.
			Vector2 position = type == ModContent.ProjectileType<BlackHole>() ? Player.Center : Main.MouseWorld;

			SoundEngine.PlaySound(SoundID.Item122, position);
			Projectile.NewProjectile(source, position, Vector2.Zero, type, ScaledDamage(PlanetDamage[selectedPlanet]), 0f, Player.whoAmI);
		}

		private void SummonClones()
		{
			cloneCooldown = CloneCooldownMax;
			summonAnimationTimer = SummonAnimationTicks;

			var source = Player.GetSource_Misc("LunaticFormClones");

			SoundEngine.PlaySound(SoundID.Item8, Player.Center);

			for (int i = 0; i < CloneCount; i++)
			{
				Projectile.NewProjectile(source, Player.Center, Vector2.Zero, ModContent.ProjectileType<CultistClone>(), 0, 0f, Player.whoAmI, i);
			}
		}

		private void SummonDragon()
		{
			dragonCooldown = DragonCooldownMax;
			summonAnimationTimer = SummonAnimationTicks;

			var source = Player.GetSource_Misc("LunaticFormDragon");
			Vector2 direction = (Main.MouseWorld - Player.Center).SafeNormalize(Vector2.UnitX);

			SoundEngine.PlaySound(SoundID.Roar, Player.Center);
			Projectile.NewProjectile(source, Player.Center + direction * 60f, direction * 12f, ModContent.ProjectileType<CultistDragon>(), ScaledDamage(DragonDamage), 5f, Player.whoAmI);
		}

		// While the right button stays held, energy gathers at the hands; letting go throws
		// the orb, and the longer it gathered the bigger the pillar.
		private void UpdateOrbCharge(bool ward)
		{
			if (!ChargingOrb)
			{
				return;
			}

			// Modifiers pressed mid-charge (a Shift sprint, say) don't cancel it.
			if (!Player.controlUseTile || ward)
			{
				ThrowVerdantOrb();
				return;
			}

			beamPoseTimer = System.Math.Max(beamPoseTimer, OrbPoseTicks);

			if (orbCharge < OrbMaxChargeTicks)
			{
				orbCharge++;

				if (orbCharge == OrbMaxChargeTicks)
				{
					SoundEngine.PlaySound(SoundID.MaxMana, Player.Center);
				}
			}

			GatherOrbEnergy(orbCharge / (float)OrbMaxChargeTicks);
		}

		private void GatherOrbEnergy(float charge)
		{
			Vector2 hands = Player.Center + (Main.MouseWorld - Player.Center).SafeNormalize(Vector2.UnitX) * 22f;
			float radius = MathHelper.Lerp(40f, 90f, charge);
			int count = charge >= 1f ? 4 : 2;

			for (int i = 0; i < count; i++)
			{
				Vector2 spawn = hands + Main.rand.NextVector2CircularEdge(radius, radius);
				int type = Main.rand.NextBool(3) ? DustID.TerraBlade : DustID.GreenTorch;

				Dust dust = Dust.NewDustPerfect(spawn, type, (hands - spawn) * 0.12f, 0, Color.White, MathHelper.Lerp(1f, 1.8f, charge));
				dust.noGravity = true;
			}

			Lighting.AddLight(hands, 0.1f + 0.3f * charge, 0.4f + 0.6f * charge, 0.3f + 0.3f * charge);
		}

		private void ThrowVerdantOrb()
		{
			float charge = orbCharge / (float)OrbMaxChargeTicks;

			ChargingOrb = false;
			orbCharge = 0;
			orbCooldown = OrbCooldownMax;
			beamPoseTimer = OrbPoseTicks;

			var source = Player.GetSource_Misc("LunaticFormOrb");
			Vector2 direction = (Main.MouseWorld - Player.Center).SafeNormalize(Vector2.UnitX);

			SoundEngine.PlaySound(SoundID.Item20, Player.Center);
			Projectile.NewProjectile(source, Player.Center + direction * 30f, direction * OrbSpeed, ModContent.ProjectileType<VerdantOrb>(), ScaledDamage(OrbDamage), 2f, Player.whoAmI, charge);
		}

		private void CastRenewal()
		{
			renewalCooldown = RenewalCooldownMax;
			summonAnimationTimer = SummonAnimationTicks;

			Player.AddBuff(ModContent.BuffType<LunarRenewal>(), ScaledDuration(RenewalDuration));
			CombatText.NewText(Player.getRect(), new Color(120, 255, 160), "Renovacao lunar");
			SoundEngine.PlaySound(SoundID.Item4, Player.Center);
			BuffBurst(DustID.GreenTorch, 0f);
		}

		private void CastFrenzy()
		{
			frenzyCooldown = FrenzyCooldownMax;
			summonAnimationTimer = SummonAnimationTicks;

			Player.AddBuff(ModContent.BuffType<LunarFrenzy>(), ScaledDuration(FrenzyDuration));
			CombatText.NewText(Player.getRect(), new Color(255, 150, 70), "Furia lunar");
			SoundEngine.PlaySound(SoundID.Item119, Player.Center);
			BuffBurst(DustID.SolarFlare, 1f);
		}

		private void BuffBurst(int dustType, float palette)
		{
			for (int i = 0; i < 25; i++)
			{
				Vector2 outward = Main.rand.NextVector2CircularEdge(1f, 1f);
				Dust dust = Dust.NewDustPerfect(Player.Center, dustType, outward * Main.rand.NextFloat(3f, 11f), 0, Color.White, Main.rand.NextFloat(1.3f, 2f));
				dust.noGravity = true;
			}

			var source = Player.GetSource_Misc("LunaticFormWard");
			Projectile.NewProjectile(source, Player.Center, Vector2.Zero, ModContent.ProjectileType<WardPulse>(), 0, 0f, Player.whoAmI, palette);
		}

		private void CastShield()
		{
			shieldCooldown = ShieldCooldownMax;
			summonAnimationTimer = SummonAnimationTicks;

			var source = Player.GetSource_Misc("LunaticFormShield");

			SoundEngine.PlaySound(SoundID.Item29, Player.Center);
			Projectile.NewProjectile(source, Player.Center, Vector2.Zero, ModContent.ProjectileType<RitualShield>(), 0, 0f, Player.whoAmI);
		}

		private void CastRitual()
		{
			ritualCooldown = RitualCooldownMax;
			summonAnimationTimer = SummonAnimationTicks;

			var source = Player.GetSource_Misc("LunaticFormRitual");

			SoundEngine.PlaySound(SoundID.Item117, Player.Center);
			Projectile.NewProjectile(source, Main.MouseWorld, Vector2.Zero, ModContent.ProjectileType<RitualCircle>(), ScaledDamage(RitualDamage), 6f, Player.whoAmI);
		}

		private void BeginSphere<T>() where T : ChargedSphere
		{
			var source = Player.GetSource_Misc("LunaticFormSphere");
			// NewProjectile takes a top-left corner, so shift by half the orb to centre it.
			Vector2 spawnPosition = Player.Center - new Vector2(SphereHalfSize, SphereHalfSize + SphereSpawnHeight);

			SoundEngine.PlaySound(SoundID.Item117, Player.Center);
			Projectile.NewProjectile(source, spawnPosition, Vector2.Zero, ModContent.ProjectileType<T>(), ScaledDamage(SphereBaseDamage), 3f, Player.whoAmI, 1f);
		}

		private void ReleaseSphere()
		{
			sphereCooldown = SphereCooldownMax;
			sphereCastTimer = SphereReleaseTicks;
		}
	}
}
