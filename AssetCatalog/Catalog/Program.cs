// Asset catalog for LunaticMovset.
//
//   scan  <assetsRoot> <id-names.tsv> <outDir>
//       Reads every png in the subfolders of assetsRoot, works out what each one is
//       (vanilla projectile/NPC/item names come from id-names.tsv, made by IdNames),
//       measures size, animation frames and main colour, and writes:
//         outDir/catalog.tsv       one row per file, with the proposed new name
//         outDir/sheet_<Folder>.png  a labelled contact sheet per folder, so the whole
//                                    set can be reviewed from a handful of images
//
//   apply <assetsRoot> <catalog.tsv> [descriptions.tsv] [--dry]
//       Renames the files to the names in catalog.tsv, logs every move to
//       assetsRoot/renames.tsv and writes assetsRoot/CATALOG.md, with the descriptions
//       (folder/NewName.png <TAB> text) when given.
//
//   vanilla <imagesRoot> <id-names.tsv> [Kind,Kind...]
//       Indexes a dump of the vanilla Images folder without renaming anything (the game
//       loads them by their own names): writes imagesRoot/CATALOG.md and catalog.tsv, and
//       paged contact sheets under imagesRoot/sheets for the listed kinds or folders.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

internal static partial class Program
{
	private const int CellWidth = 170;
	private const int CellHeight = 176;
	private const int ThumbBox = 140;
	private const int Columns = 6;

	private static int Main(string[] args)
	{
		if (args.Length >= 4 && args[0] == "scan")
		{
			Scan(args[1], args[2], args[3]);
			return 0;
		}

		if (args.Length >= 3 && args[0] == "vanilla")
		{
			Vanilla(args[1], args[2], args.Length >= 4 ? args[3] : "");
			return 0;
		}

		if (args.Length >= 3 && args[0] == "apply")
		{
			string descriptions = args.Length >= 4 && !args[3].StartsWith("--") ? args[3] : null;
			Apply(args[1], args[2], descriptions, args.Contains("--dry"));
			return 0;
		}

		Console.WriteLine("usage: scan <assetsRoot> <id-names.tsv> <outDir> | apply <assetsRoot> <catalog.tsv> [descriptions.tsv] [--dry] | vanilla <imagesRoot> <id-names.tsv> [Kind,Kind...]");
		return 1;
	}

	private sealed class Entry
	{
		public string Folder;
		public string OldName;
		public string Kind;
		public int Id = -1;
		public string Vanilla = "";
		public string NewName;
		public int Width;
		public int Height;
		public int Frames;
		public string Color;
		public string ColorName;
	}

	// ------------------------------------------------------------------ scan

	private static void Scan(string root, string idTable, string outDir)
	{
		Directory.CreateDirectory(outDir);
		Dictionary<(string, int), string> names = LoadIdNames(idTable);
		List<Entry> entries = new();

		foreach (string folder in Directory.GetDirectories(root).OrderBy(d => d))
		{
			string folderName = Path.GetFileName(folder);
			List<Entry> inFolder = new();

			foreach (string file in Directory.GetFiles(folder, "*.png").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
			{
				Entry entry = Describe(folderName, file, names);
				inFolder.Add(entry);
				entries.Add(entry);
			}

			if (inFolder.Count > 0)
			{
				DrawSheet(folder, inFolder, Path.Combine(outDir, $"sheet_{folderName}.png"));
			}
		}

		MakeNamesUnique(entries);

		using StreamWriter writer = new(Path.Combine(outDir, "catalog.tsv"), false, new UTF8Encoding(false));
		writer.WriteLine("Folder\tOldName\tNewName\tKind\tId\tVanilla\tWidth\tHeight\tFrames\tColor\tColorName");

		foreach (Entry e in entries)
		{
			writer.WriteLine($"{e.Folder}\t{e.OldName}\t{e.NewName}\t{e.Kind}\t{e.Id}\t{e.Vanilla}\t{e.Width}\t{e.Height}\t{e.Frames}\t{e.Color}\t{e.ColorName}");
		}

		Console.WriteLine($"{entries.Count} files catalogued into {outDir}");
	}

	private static Dictionary<(string, int), string> LoadIdNames(string path)
	{
		Dictionary<(string, int), string> names = new();

		foreach (string line in File.ReadLines(path))
		{
			string[] parts = line.Split('\t');

			if (parts.Length == 3 && int.TryParse(parts[1], out int id))
			{
				names.TryAdd((parts[0], id), parts[2]);
			}
		}

		return names;
	}

	private static readonly Regex VanillaFile = new(@"^(Projectile|NPC|Item)_(\d+)$", RegexOptions.IgnoreCase);

	private static Entry Describe(string folder, string file, Dictionary<(string, int), string> names)
	{
		string stem = Path.GetFileNameWithoutExtension(file);
		Entry entry = new() { Folder = folder, OldName = Path.GetFileName(file) };
		Match match = VanillaFile.Match(stem);

		if (match.Success)
		{
			string kind = match.Groups[1].Value;
			kind = kind.Equals("npc", StringComparison.OrdinalIgnoreCase) ? "NPC" : char.ToUpper(kind[0]) + kind.Substring(1).ToLower();
			entry.Kind = kind;
			entry.Id = int.Parse(match.Groups[2].Value);
			entry.Vanilla = names.TryGetValue((kind, entry.Id), out string name) ? name : "Unknown";
			string prefix = kind == "Projectile" ? "Proj" : kind;
			entry.NewName = $"{prefix}_{entry.Vanilla}_{entry.Id}.png";
		}
		else
		{
			entry.Kind = "Misc";
			entry.NewName = stem.StartsWith("Misc_") ? entry.OldName : $"Misc_{Sanitize(stem)}.png";
		}

		using Bitmap bitmap = new(file);
		entry.Width = bitmap.Width;
		entry.Height = bitmap.Height;
		byte[] pixels = ReadPixels(bitmap);
		entry.Frames = CountFrames(pixels, bitmap.Width, bitmap.Height);
		(entry.Color, entry.ColorName) = MainColour(pixels);
		return entry;
	}

	private static string Sanitize(string text)
	{
		string cleaned = Regex.Replace(text, @"[^A-Za-z0-9]+", "_").Trim('_');
		return cleaned.Length == 0 ? "Unnamed" : cleaned;
	}

	// Two files could end up with the same new name only if their old names clashed
	// after cleaning; number any repeats within a folder.
	private static void MakeNamesUnique(List<Entry> entries)
	{
		foreach (var group in entries.GroupBy(e => (e.Folder, e.NewName.ToLowerInvariant())).Where(g => g.Count() > 1))
		{
			int n = 0;

			foreach (Entry e in group)
			{
				e.NewName = Path.GetFileNameWithoutExtension(e.NewName) + $"_{n++}.png";
			}
		}
	}

	private static byte[] ReadPixels(Bitmap bitmap)
	{
		Rectangle rect = new(0, 0, bitmap.Width, bitmap.Height);
		BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		byte[] pixels = new byte[bitmap.Width * bitmap.Height * 4];

		for (int y = 0; y < bitmap.Height; y++)
		{
			Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * bitmap.Width * 4, bitmap.Width * 4);
		}

		bitmap.UnlockBits(data);
		return pixels;
	}

	// Vertical sprite strips: the drawn bands between fully transparent rows. When there
	// are several bands, evenly spaced, each one is a frame. Otherwise a strip whose
	// height is a whole multiple of its width is often square frames; anything else is
	// treated as one frame.
	private static int CountFrames(byte[] pixels, int width, int height)
	{
		bool[] empty = new bool[height];

		for (int y = 0; y < height; y++)
		{
			empty[y] = true;

			for (int x = 0; x < width; x++)
			{
				if (pixels[(y * width + x) * 4 + 3] > 8)
				{
					empty[y] = false;
					break;
				}
			}
		}

		List<int> starts = new();

		for (int y = 0; y < height; y++)
		{
			if (!empty[y] && (y == 0 || empty[y - 1]))
			{
				starts.Add(y);
			}
		}

		if (starts.Count >= 2)
		{
			double spacing = (double)height / starts.Count;
			bool even = true;

			for (int i = 1; i < starts.Count; i++)
			{
				double gap = starts[i] - starts[i - 1];

				if (Math.Abs(gap - spacing) > spacing * 0.25)
				{
					even = false;
					break;
				}
			}

			if (even)
			{
				return starts.Count;
			}
		}

		// Only for real sprites: thin bullets and 8 pixel sky gradients are single images.
		bool squareFrames = width >= 16 && height % width == 0 && height / width is >= 2 and <= 16;
		return squareFrames ? height / width : 1;
	}

	// The average of the visible pixels, weighted toward the brighter, more saturated
	// ones so a thin glow is not drowned out by a dark outline.
	private static (string, string) MainColour(byte[] pixels)
	{
		double r = 0, g = 0, b = 0, total = 0;

		for (int i = 0; i < pixels.Length; i += 4)
		{
			double alpha = pixels[i + 3] / 255.0;

			if (alpha < 0.05)
			{
				continue;
			}

			double pb = pixels[i], pg = pixels[i + 1], pr = pixels[i + 2];
			double max = Math.Max(pr, Math.Max(pg, pb));
			double min = Math.Min(pr, Math.Min(pg, pb));
			double weight = alpha * (0.2 + max / 255.0) * (0.3 + (max - min) / 255.0);
			r += pr * weight;
			g += pg * weight;
			b += pb * weight;
			total += weight;
		}

		if (total <= 0)
		{
			return ("000000", "empty");
		}

		Color colour = Color.FromArgb((int)(r / total), (int)(g / total), (int)(b / total));
		return (colour.R.ToString("X2") + colour.G.ToString("X2") + colour.B.ToString("X2"), NameColour(colour));
	}

	private static string NameColour(Color c)
	{
		float hue = c.GetHue();
		float saturation = c.GetSaturation();
		float brightness = c.GetBrightness();

		if (brightness < 0.15f)
		{
			return "black";
		}

		if (saturation < 0.18f)
		{
			return brightness > 0.7f ? "white" : "gray";
		}

		return hue switch
		{
			< 15f or >= 345f => "red",
			< 40f => "orange",
			< 65f => "yellow",
			< 160f => "green",
			< 195f => "cyan",
			< 250f => "blue",
			< 290f => "purple",
			_ => "pink",
		};
	}

	private static void DrawSheet(string folder, List<Entry> entries, string output)
	{
		int rows = (entries.Count + Columns - 1) / Columns;
		using Bitmap sheet = new(CellWidth * Columns, CellHeight * rows);
		using Graphics g = Graphics.FromImage(sheet);
		using Font font = new("Consolas", 7.5f);
		using Brush text = new SolidBrush(Color.White);
		using Brush dim = new SolidBrush(Color.FromArgb(170, 190, 255));
		g.Clear(Color.FromArgb(30, 30, 38));
		g.PixelOffsetMode = PixelOffsetMode.Half;

		for (int i = 0; i < entries.Count; i++)
		{
			Entry e = entries[i];
			int cellX = i % Columns * CellWidth;
			int cellY = i / Columns * CellHeight;

			using Bitmap image = new(Path.Combine(folder, e.OldName));

			// One frame is enough to recognise an animation.
			int frameHeight = Math.Max(1, image.Height / Math.Max(1, e.Frames));
			Rectangle source = new(0, 0, image.Width, frameHeight);
			float scale = Math.Min((float)ThumbBox / source.Width, (float)(ThumbBox - 14) / source.Height);
			g.InterpolationMode = scale >= 1f ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
			scale = Math.Min(scale, 4f);
			int w = Math.Max(1, (int)(source.Width * scale));
			int h = Math.Max(1, (int)(source.Height * scale));
			Rectangle target = new(cellX + (CellWidth - w) / 2, cellY + 4 + (ThumbBox - 14 - h) / 2, w, h);

			g.FillRectangle(Brushes.Black, cellX + 2, cellY + 2, CellWidth - 4, ThumbBox - 10);
			g.DrawImage(image, target, source, GraphicsUnit.Pixel);

			string label = Path.GetFileNameWithoutExtension(e.NewName);
			g.DrawString(label, font, text, new RectangleF(cellX + 3, cellY + ThumbBox - 6, CellWidth - 6, 26));
			g.DrawString($"{e.Width}x{e.Height} f{e.Frames} {e.ColorName}", font, dim, cellX + 3, cellY + ThumbBox + 18);
		}

		sheet.Save(output, ImageFormat.Png);
	}

	// ------------------------------------------------------------------ apply

	private static void Apply(string root, string catalogPath, string descriptionsPath, bool dry)
	{
		string[] lines = File.ReadAllLines(catalogPath);
		string[] header = lines[0].Split('\t');
		int Col(string name) => Array.IndexOf(header, name);

		Dictionary<string, string> descriptions = new(StringComparer.OrdinalIgnoreCase);

		if (descriptionsPath != null)
		{
			foreach (string line in File.ReadLines(descriptionsPath))
			{
				string[] parts = line.Split('\t', 2);

				if (parts.Length == 2 && !line.StartsWith("#"))
				{
					descriptions[parts[0].Trim()] = parts[1].Trim();
				}
			}
		}

		List<string[]> rows = lines.Skip(1).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList();
		StringBuilder log = new();
		int moved = 0;

		foreach (string[] row in rows)
		{
			string folder = Path.Combine(root, row[Col("Folder")]);
			string from = Path.Combine(folder, row[Col("OldName")]);
			string to = Path.Combine(folder, row[Col("NewName")]);

			if (string.Equals(from, to, StringComparison.Ordinal) || !File.Exists(from))
			{
				continue;
			}

			if (File.Exists(to) && !string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
			{
				Console.WriteLine($"skip, target exists: {to}");
				continue;
			}

			log.AppendLine($"{row[Col("Folder")]}/{row[Col("OldName")]}\t{row[Col("Folder")]}/{row[Col("NewName")]}");
			moved++;

			if (!dry)
			{
				File.Move(from, to);
			}
		}

		if (!dry)
		{
			File.AppendAllText(Path.Combine(root, "renames.tsv"), log.ToString(), new UTF8Encoding(false));
			File.WriteAllText(Path.Combine(root, "CATALOG.md"), BuildMarkdown(rows, Col, descriptions), new UTF8Encoding(false));
		}

		Console.Write(log);
		Console.WriteLine($"{moved} files {(dry ? "would be" : "were")} renamed");
	}

	private static string BuildMarkdown(List<string[]> rows, Func<string, int> col, Dictionary<string, string> descriptions)
	{
		StringBuilder md = new();
		md.AppendLine("# Asset catalog");
		md.AppendLine();
		md.AppendLine("Made by LunaticMovset-tools/AssetCatalog. Names follow `<Kind>_<VanillaName>_<Id>.png`");
		md.AppendLine("for vanilla textures (Proj, NPC, Item) and `Misc_<Name>.png` for everything else.");
		md.AppendLine("Frames are counted from the sprite strip and can be off for irregular sheets.");
		md.AppendLine();

		foreach (var group in rows.GroupBy(r => r[col("Folder")]))
		{
			md.AppendLine($"## {group.Key}");
			md.AppendLine();
			md.AppendLine("| File | Size | Frames | Colour | Description |");
			md.AppendLine("|---|---|---|---|---|");

			foreach (string[] r in group)
			{
				string key = $"{r[col("Folder")]}/{r[col("NewName")]}";
				descriptions.TryGetValue(key, out string description);
				md.AppendLine($"| `{r[col("NewName")]}` | {r[col("Width")]}x{r[col("Height")]} | {r[col("Frames")]} | {r[col("ColorName")]} | {description ?? ""} |");
			}

			md.AppendLine();
		}

		return md.ToString();
	}
}
