using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Modding;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Offline")]

namespace NewRoboticLimbsMeitou;

/// <summary>Late data integration for the original New Robotic Limbs. No persistence or runtime hooks.</summary>
public sealed class Entry : IMod, IModDataPhase
{
    public void Initialize(ModContext context) { }

    // Wait for other mods to finish their first data pass. No early edits to leave behind on refusal.
    public void EditData(ModDataContext context) { }

    public void EditLateData(ModDataContext context)
    {
        var changes = Integration.Plan(context.Data);
        foreach (var change in changes) context.Apply(change);
        int links = changes.Where(c => c.RecordType == FcsRecordType.Race).Sum(c => c.References["animation files"].Count);
        bool town = changes.Any(c => c.StringId == Integration.Town);
        bool smith = changes.Any(c => c.StringId == Integration.Smith);
        context.Log($"Queued: owner={town}, bench animation={smith}, race links={links}. Required data: {Integration.Source}.");
    }
}

internal static class Integration
{
    // Reuse the previous local, links-only module slot. Never load a second copy of either module.
    internal const string File = "ScarletDustAnimationLinks.mod";
    internal const string Source = "ScarletDustArchive.mod";
    internal const string Town = "116-ScarletDust.mod";
    internal const string Template = "117-ScarletDust.mod";
    internal const string Resident = "113-ScarletDust.mod";
    internal const string Research = "156-ScarletDust.mod";
    internal const string Owner = "1-" + File;
    internal const string Smith = "96529-crafting.mod";
    internal const string GenericUse = "43871-rebirth.mod";

    // The workbench orders the painted variants differently from the research unlock table.
    private static readonly string[] CraftOrder = ["15", "10", "18", "16", "185", "186", "21", "19"];

    internal static List<FcsRecord> Plan(GameDatabase db)
    {
        int source = db.Files.IndexOf(Source);
        if (source < 0 || db.Files.IndexOf(File) <= source ||
            db.Files.Count(f => f.Equals(Source, StringComparison.OrdinalIgnoreCase)) != 1 ||
            db.Files.Count(f => f.Equals(File, StringComparison.OrdinalIgnoreCase)) != 1 ||
            db.Files.Any(f => f.Equals("ScarletDust.mod", StringComparison.OrdinalIgnoreCase) ||
                              f.Equals("NewRoboticLimbsMeitou.mod", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"Enable {Source} once before {File}; do not mix editions.");

        var changes = new List<FcsRecord>();
        Crafting(db, changes);
        Housing(db, changes);
        MotionLinks.Collect(db, changes);
        return changes;
    }

    internal static GameRecord Original(GameDatabase db, string id, FcsRecordType type)
    {
        var record = db.Find(id);
        if (record == null || record.Type != type || record.DefinedBy != Source)
            throw new InvalidOperationException($"Missing or foreign {type}: {id}; expected {Source}.");
        return record;
    }

    private static bool SingleLink(GameRecord from, string key, string target, int count, int second = 0) =>
        from.GetReferences(key) is [var link] && link.TargetStringId == target && link.Values == new ReferenceValues(count, second, 0);

    private static void Housing(GameDatabase db, List<FcsRecord> changes)
    {
        var town = Original(db, Town, FcsRecordType.Town);
        var squad = Original(db, Template, FcsRecordType.SquadTemplate);
        var resident = Original(db, Resident, FcsRecordType.Character);

        // Never override a different population decision. No ownership of a vanilla faction or player relations.
        if (town.ReferenceCount("faction") != 0 || squad.ReferenceCount("faction") != 0 ||
            town.ReferenceCount("override town") != 0 || town.ReferenceCount("default resident") != 0 ||
            town.ReferenceCount("bar squads") != 0 || town.GetInt("type") != 4 ||
            !SingleLink(town, "residents", Template, 1, 2) ||
            !SingleLink(squad, "squad", Resident, 1) || squad.GetString("layout interior") != "Scarlet Dust" ||
            !resident.GetBool("unique") || !SingleLink(resident, "blueprints", Research, 1))
            return;

        if (db.Find(Owner) != null) throw new InvalidOperationException("Settlement faction ID already taken.");
        var faction = new FcsRecord { StringId = Owner, RecordType = FcsRecordType.Faction, Name = "Scarlet Dust" };
        faction.Ints["default relation"] = 0;
        changes.Add(faction);
        changes.Add(LinkEdit(town, "faction", [Owner]));
    }

    // The archive supplies the recipes and removes the stock work animation. Do not rewrite the recipe table.
    private static void Crafting(GameDatabase db, List<FcsRecord> changes)
    {
        var tech = Original(db, Research, FcsRecordType.Research);
        var bench = db.Find(Smith);
        if (bench?.Type != FcsRecordType.BuildingFunctionality || bench.DefinedBy != "rebirth.mod")
            throw new InvalidOperationException("Missing or replaced robotics bench.");

        var enabled = tech.GetReferences("enable robotics");
        var crafts = bench.GetReferences("robotics crafts");
        foreach (var number in CraftOrder)
        {
            string id = number + "-ScarletDust.mod";
            Original(db, id, FcsRecordType.LimbReplacement);
            if (!enabled.Any(link => link.TargetStringId == id) || !crafts.Any(link => link.TargetStringId == id))
                throw new InvalidOperationException($"Incomplete New Robotic Limbs recipe: {id}");
        }

        // An empty list alone is not permission to undo another mod’s edit, including a deliberate removal.
        if (bench.ReferenceCount("animation") != 0 || !bench.ModifiedBy.SequenceEqual([Source])) return;
        var use = db.Find(GenericUse);
        if (use?.Type != FcsRecordType.Animation || use.DefinedBy != "rebirth.mod" ||
            use.ModifiedBy.Count != 0 || use.GetString("anim name") != "use") return;

        changes.Add(LinkEdit(bench, "animation", [GenericUse]));
    }

    internal static FcsRecord LinkEdit(GameRecord record, string key, IEnumerable<string> additions)
    {
        var patch = new FcsRecord { StringId = record.StringId, RecordType = record.Type, Name = record.Name, Flags = 1 };
        patch.References[key] = additions.Select(id => new FcsReference(id, 0, 0, 0)).ToList();
        return patch;
    }
}
