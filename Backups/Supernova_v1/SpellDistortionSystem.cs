using System;
using System.Collections.Generic;
using LunaticMovset.Content.Players;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Graphics.Effects;
using Terraria.Graphics.Shaders;
using Terraria.ModLoader;

namespace LunaticMovset.Common
{
	// Must match the kind ids in SpellDistortion.fx.
	public enum DistortionKind
	{
		Shockwave = 0,
		Pinch = 1,
		Bulge = 2,
		Swirl = 3,
		Ripple = 4,
		Heat = 5,
		Beam = 6,
	}

	// Collects the space-warping requests spells make each tick and hands them to one
	// shared screen filter. Filters are global, so a filter per spell could only ever
	// show one instance of that spell at a time.
	public class SpellDistortionSystem : ModSystem
	{
		public const string FilterName = "LunaticMovset:SpellDistortion";
		public const int MaxSources = 8;

		private const float CullMargin = 200f;

		private struct Source
		{
			public Vector4 Position;
			public Vector4 Shape;
			public Vector4 Tint;
			public float Weight;
		}

		private struct Pulse
		{
			public Vector2 Center;
			public float Radius;
			public float Strength;
			public int Age;
			public int Duration;
			public Color Tint;
			public float Glow;
		}

		private static readonly List<Source> pending = new();
		private static readonly List<Pulse> pulses = new();

		private static bool available;

		// Whole-screen grading requested for this tick; the strongest request wins.
		private static float pendingBrightness;
		private static float pendingInvert;

		// Above zero washes the screen toward white, below zero darkens it.
		public static void SetBrightness(float amount)
		{
			if (Math.Abs(amount) > Math.Abs(pendingBrightness))
			{
				pendingBrightness = amount;
			}
		}

		// 0 leaves colours alone, 1 fully inverts them.
		public static void SetInvert(float amount)
		{
			pendingInvert = Math.Max(pendingInvert, amount);
		}

		// Adds a source for this tick only; spells call this from their AI every tick.
		public static void Add(Vector2 center, float radius, float strength, DistortionKind kind, float progress = 0f, Color? tint = null, float glow = 0f, float angle = 0f, float length = 0f)
		{
			if (!available || radius <= 0f || strength == 0f)
			{
				return;
			}

			if (!OnScreen(center, radius + length))
			{
				return;
			}

			Color color = tint ?? Color.White;

			pending.Add(new Source
			{
				Position = new Vector4(center, radius, strength),
				Shape = new Vector4((float)kind, progress, angle, length),
				Tint = new Vector4(color.R / 255f, color.G / 255f, color.B / 255f, glow),
				Weight = (radius + length) * Math.Abs(strength),
			});
		}

		// A one-off shockwave that runs by itself for the given number of ticks.
		public static void AddPulse(Vector2 center, float radius, float strength, int duration, Color tint, float glow = 0.2f)
		{
			if (!available)
			{
				return;
			}

			pulses.Add(new Pulse
			{
				Center = center,
				Radius = radius,
				Strength = strength,
				Duration = duration,
				Tint = tint,
				Glow = glow,
			});
		}

		public override void Load()
		{
			if (Main.dedServ)
			{
				return;
			}

			try
			{
				Asset<Effect> effect = ModContent.Request<Effect>("LunaticMovset/Assets/Effects/SpellDistortion", AssetRequestMode.ImmediateLoad);
				Filters.Scene[FilterName] = new Filter(new DistortionShaderData(effect, "DistortPass"), EffectPriority.High);
				available = true;
			}
			catch (Exception exception)
			{
				// The spells still work without the warp, so a driver that rejects the
				// shader should not take the whole mod down with it.
				Mod.Logger.Warn("Spell distortion shader unavailable: " + exception.Message);
				available = false;
			}
		}

		public override void Unload()
		{
			available = false;
			pending.Clear();
			pulses.Clear();
			DistortionShaderData.Clear();
		}

		public override void OnWorldUnload()
		{
			pending.Clear();
			pulses.Clear();
			DistortionShaderData.Clear();

			if (available)
			{
				Filters.Scene[FilterName]?.GetShader().UseIntensity(0f).UseProgress(0f);
			}

			if (available && Filters.Scene[FilterName]?.IsActive() == true)
			{
				Filters.Scene.Deactivate(FilterName);
			}
		}

		public override void PostUpdateEverything()
		{
			if (!available)
			{
				return;
			}

			AdvancePulses();

			if (pending.Count > MaxSources)
			{
				// Keep the strongest warps when too many spells overlap.
				pending.Sort((a, b) => b.Weight.CompareTo(a.Weight));
			}

			DistortionShaderData.Publish(pending);
			pending.Clear();

			Filter filter = Filters.Scene[FilterName];
			bool grading = pendingBrightness != 0f || pendingInvert > 0f;
			filter.GetShader().UseIntensity(pendingBrightness).UseProgress(pendingInvert);
			pendingBrightness = 0f;
			pendingInvert = 0f;

			// The filter stays on for the whole transformation so short effects are not
			// swallowed by the filter's own fade-in.
			bool wanted = DistortionShaderData.Count > 0 || grading || Main.LocalPlayer.GetModPlayer<LunaticFormPlayer>().Transformed;

			if (wanted && !filter.IsActive())
			{
				Filters.Scene.Activate(FilterName, Main.LocalPlayer.Center);
			}
			else if (!wanted && filter.IsActive())
			{
				Filters.Scene.Deactivate(FilterName);
			}
		}

		private static void AdvancePulses()
		{
			for (int i = pulses.Count - 1; i >= 0; i--)
			{
				Pulse pulse = pulses[i];
				pulse.Age++;

				if (pulse.Age >= pulse.Duration)
				{
					pulses.RemoveAt(i);
					continue;
				}

				pulses[i] = pulse;

				float progress = pulse.Age / (float)pulse.Duration;
				Add(pulse.Center, pulse.Radius, pulse.Strength, DistortionKind.Shockwave, progress, pulse.Tint, pulse.Glow);
			}
		}

		private static bool OnScreen(Vector2 center, float reach)
		{
			Rectangle screen = new Rectangle((int)Main.screenPosition.X, (int)Main.screenPosition.Y, Main.screenWidth, Main.screenHeight);
			screen.Inflate((int)(reach + CullMargin), (int)(reach + CullMargin));
			return screen.Contains(center.ToPoint());
		}

		private class DistortionShaderData : ScreenShaderData
		{
			private static readonly Vector4[] positions = new Vector4[MaxSources];
			private static readonly Vector4[] shiftedPositions = new Vector4[MaxSources];
			private static readonly Vector4[] shapes = new Vector4[MaxSources];
			private static readonly Vector4[] tints = new Vector4[MaxSources];

			public static int Count { get; private set; }

			public DistortionShaderData(Asset<Effect> shader, string passName) : base(shader, passName)
			{
			}

			public static void Publish(List<Source> sources)
			{
				Count = Math.Min(sources.Count, MaxSources);

				for (int i = 0; i < Count; i++)
				{
					positions[i] = sources[i].Position;
					shapes[i] = sources[i].Shape;
					tints[i] = sources[i].Tint;
				}
			}

			public static void Clear()
			{
				Count = 0;
			}

			public override void Apply()
			{
				// The base class hands the shader uScreenPosition less offScreenRange (and does
				// the same to uTargetPosition), so the sources must be shifted to match.
				float shift = Main.offScreenRange;

				for (int i = 0; i < Count; i++)
				{
					shiftedPositions[i] = positions[i] - new Vector4(shift, shift, 0f, 0f);
				}

				EffectParameterCollection parameters = Shader.Parameters;
				parameters["uSourceCount"]?.SetValue((float)Count);
				parameters["uSourcePos"]?.SetValue(shiftedPositions);
				parameters["uSourceShape"]?.SetValue(shapes);
				parameters["uSourceTint"]?.SetValue(tints);
				base.Apply();
			}
		}
	}
}
