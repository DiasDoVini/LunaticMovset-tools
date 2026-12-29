// Prints the vanilla internal name behind every id the vanilla image files are numbered
// by (projectiles, NPCs, items, tiles, walls, gores, armour and accessory slots...), read from
// the constants in tModLoader.dll, as tab separated "Kind<TAB>Id<TAB>Name" lines.
// The asset catalog uses it to turn files like Projectile_34.png into readable names.
using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

string dll = args.Length > 0 ? args[0] : null;
if (dll == null)
{
	string dir = Environment.GetEnvironmentVariable("TMODLOADER_DIR");
	if (string.IsNullOrEmpty(dir))
	{
		Console.Error.WriteLine("Usage: IdNames <path to tModLoader.dll>  (or set TMODLOADER_DIR to the tModLoader folder)");
		return 1;
	}
	dll = System.IO.Path.Combine(dir, "tModLoader.dll");
}
ModuleDefinition module = ModuleDefinition.ReadModule(dll);

var kinds = new (string Kind, string Type)[]
{
	("Projectile", "Terraria.ID.ProjectileID"),
	("NPC", "Terraria.ID.NPCID"),
	("Item", "Terraria.ID.ItemID"),
	("Dust", "Terraria.ID.DustID"),
	("Buff", "Terraria.ID.BuffID"),
	("Tile", "Terraria.ID.TileID"),
	("Wall", "Terraria.ID.WallID"),
	("Glow", "Terraria.ID.GlowMaskID"),
	("Extra", "Terraria.ID.ExtrasID"),
	("Gore", "Terraria.ID.GoreID"),
	("Armor_Head", "Terraria.ID.ArmorIDs/Head"),
	("Armor_Body", "Terraria.ID.ArmorIDs/Body"),
	("Armor_Legs", "Terraria.ID.ArmorIDs/Legs"),
	("Acc_HandsOn", "Terraria.ID.ArmorIDs/HandOn"),
	("Acc_HandsOff", "Terraria.ID.ArmorIDs/HandOff"),
	("Acc_Back", "Terraria.ID.ArmorIDs/Back"),
	("Acc_Front", "Terraria.ID.ArmorIDs/Front"),
	("Acc_Shoes", "Terraria.ID.ArmorIDs/Shoe"),
	("Acc_Waist", "Terraria.ID.ArmorIDs/Waist"),
	("Wings", "Terraria.ID.ArmorIDs/Wing"),
	("Acc_Shield", "Terraria.ID.ArmorIDs/Shield"),
	("Acc_Neck", "Terraria.ID.ArmorIDs/Neck"),
	("Acc_Face", "Terraria.ID.ArmorIDs/Face"),
	("Acc_Balloon", "Terraria.ID.ArmorIDs/Balloon"),
	("Acc_Beard", "Terraria.ID.ArmorIDs/Beard"),
};

foreach (var (kind, typeName) in kinds)
{
	TypeDefinition type = module.GetType(typeName);

	if (type == null)
	{
		Console.Error.WriteLine($"missing {typeName}");
		continue;
	}

	var seen = new HashSet<long>();

	// Constants only, first name wins when several share a value.
	foreach (FieldDefinition field in type.Fields.Where(f => f.HasConstant && f.Name != "Count"))
	{
		long id = Convert.ToInt64(field.Constant);

		if (seen.Add(id))
		{
			Console.WriteLine($"{kind}\t{id}\t{field.Name}");
		}
	}
}
