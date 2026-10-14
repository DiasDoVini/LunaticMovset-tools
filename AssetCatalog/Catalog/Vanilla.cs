// The "vanilla" mode: an index of a dump of Terraria's own Images folder. Nothing is
// renamed, since the game loads these by their own names ("Terraria/Images/Extra_98"),
// so the index pairs every file with the name behind its number instead.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

internal static partial class Program
{
	private const int SheetPage = 48;

	// File prefix -> kind in id-names.tsv. Longer prefixes first, so Armor_Head is not
	// taken for Armor.
	private static readonly Regex NumberedFile = new(
		@"^(Armor_Head|Armor_Legs|Armor|Acc_[A-Za-z]+|Wings|Item|NPC|Projectile|Buff|Tiles|Wall|Glow|Extra|Gore)_(\d+)$");

	// Order of the sections in CATALOG.md: the kinds most useful for spells first.
	private static readonly string[] KindOrder =
	{
		"Projectile", "Extra", "Glow", "Item", "NPC", "Buff", "Gore", "Tile", "Wall",
		"Armor_Head", "Armor_Body", "Armor_Legs", "Wings", "Acc",
	};

	private sealed class VanillaEntry
	{
		public string Path;
		public string Kind;
		public int Id = -1;
		public string Name = "";
		public int Width;
		public int Height;
		public int Frames;
		public string ColorName;
	}

	private static void Vanilla(string root, string idTable, string sheetKinds)
	{
		Dictionary<(string, int), string> names = LoadIdNames(idTable);
		string[] files = Directory.GetFiles(root, "*.png", SearchOption.AllDirectories)
			.Where(f => !f.Contains(Path.DirectorySeparatorChar + "sheets" + Path.DirectorySeparatorChar))
			.ToArray();
		ConcurrentBag<VanillaEntry> bag = new();

		Parallel.ForEach(files, file => bag.Add(DescribeVanilla(root, file, names)));

		List<VanillaEntry> entries = bag
			.OrderBy(e => KindRank(e.Kind))
			.ThenBy(e => e.Kind, StringComparer.Ordinal)
			.ThenBy(e => e.Id)
			.ThenBy(e => e.Path, StringComparer.OrdinalIgnoreCase)
			.ToList();

		using (StreamWriter tsv = new(Path.Combine(root, "catalog.tsv"), false, new UTF8Encoding(false)))
		{
			tsv.WriteLine("Asset\tKind\tId\tName\tWidth\tHeight\tFrames\tColorName");

			foreach (VanillaEntry e in entries)
			{
				tsv.WriteLine($"{AssetPath(e)}\t{e.Kind}\t{e.Id}\t{e.Name}\t{e.Width}\t{e.Height}\t{e.Frames}\t{e.ColorName}");
			}
		}

		File.WriteAllText(Path.Combine(root, "CATALOG.md"), VanillaMarkdown(entries), new UTF8Encoding(false));

		string[] wanted = sheetKinds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

		if (wanted.Length > 0)
		{
			string sheetDir = Path.Combine(root, "sheets");
			Directory.CreateDirectory(sheetDir);

			foreach (string kind in wanted)
			{
				List<Entry> chosen = entries
					.Where(e => e.Kind == kind || e.Path.StartsWith(kind + "/", StringComparison.OrdinalIgnoreCase))
					.Select(e => new Entry
					{
						OldName = e.Path,
						NewName = $"{Path.GetFileNameWithoutExtension(e.Path)} {e.Name}",
						Width = e.Width,
						Height = e.Height,
						Frames = e.Frames,
						ColorName = e.ColorName,
					})
					.ToList();

				for (int page = 0; page * SheetPage < chosen.Count; page++)
				{
					string output = Path.Combine(sheetDir, $"{kind.Replace('/', '_')}_{page + 1:00}.png");
					DrawSheet(root, chosen.Skip(page * SheetPage).Take(SheetPage).ToList(), output);
				}
			}
		}

		int named = entries.Count(e => e.Name.Length > 0);
		Console.WriteLine($"{entries.Count} files indexed, {named} with a name");
	}

	private static int KindRank(string kind)
	{
		int rank = Array.IndexOf(KindOrder, kind.StartsWith("Acc_") ? "Acc" : kind);
		return rank < 0 ? KindOrder.Length : rank;
	}

	private static VanillaEntry DescribeVanilla(string root, string file, Dictionary<(string, int), string> names)
	{
		string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
		VanillaEntry entry = new() { Path = relative, Kind = "Other" };
		Match match = NumberedFile.Match(Path.GetFileNameWithoutExtension(file));

		if (match.Success)
		{
			entry.Kind = match.Groups[1].Value switch
			{
				"Tiles" => "Tile",
				"Armor" => "Armor_Body",
				string kind => kind,
			};
			entry.Id = int.Parse(match.Groups[2].Value);
			entry.Name = names.TryGetValue((entry.Kind, entry.Id), out string name) ? name : "";
		}
		else if (relative.Contains('/'))
		{
			entry.Kind = relative.Substring(0, relative.IndexOf('/'));
		}

		using Bitmap bitmap = new(file);
		entry.Width = bitmap.Width;
		entry.Height = bitmap.Height;
		byte[] pixels = ReadPixels(bitmap);
		entry.Frames = CountFrames(pixels, bitmap.Width, bitmap.Height);
		entry.ColorName = MainColour(pixels).Item2;
		return entry;
	}

	// The path the mod loads it by.
	private static string AssetPath(VanillaEntry e)
	{
		return "Terraria/Images/" + e.Path.Substring(0, e.Path.Length - 4);
	}

	private static string VanillaMarkdown(List<VanillaEntry> entries)
	{
		StringBuilder md = new();
		md.AppendLine("# Vanilla image catalog (Terraria 1.4.4.9)");
		md.AppendLine();
		md.AppendLine("Made by `AssetCatalog vanilla`. Files keep their own names; load them from the mod with");
		md.AppendLine("the Asset column, e.g. `new SpriteArt(\"Terraria/Images/Extra_98\")`. Names come from the ID");
		md.AppendLine("constants (ItemID, ProjectileID, ExtrasID, GoreID, ArmorIDs...); a blank name means the");
		md.AppendLine("game has no constant for that number. Frames are guessed from the strip.");
		md.AppendLine("Contact sheets of the effect textures are in `sheets/`.");
		md.AppendLine();

		foreach (var group in entries.GroupBy(e => e.Kind))
		{
			md.AppendLine($"## {group.Key} ({group.Count()})");
			md.AppendLine();
			md.AppendLine("| Asset | Name | Size | Frames | Colour |");
			md.AppendLine("|---|---|---|---|---|");

			foreach (VanillaEntry e in group)
			{
				md.AppendLine($"| `{AssetPath(e).Substring("Terraria/Images/".Length)}` | {e.Name} | {e.Width}x{e.Height} | {e.Frames} | {e.ColorName} |");
			}

			md.AppendLine();
		}

		return md.ToString();
	}
}
