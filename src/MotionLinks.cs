using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Characters;
using Meitou.Data.Fcs;

namespace NewRoboticLimbsMeitou;

internal static class MotionLinks
{
    private const string ListKey = "animation files";
    private const string BaseRace = "17-gamedata.quack";
    internal const string LocalPack = "42-ScarletDust.mod";

    internal readonly record struct Target(string Id, string Origin, string Male, string Female);

    // Only the reviewed body pairs. Names and humanoid flags alone do not imply a compatible skeleton.
    internal static readonly Target[] Races =
    [
        new("1535099-Thrasher_Warbot.mod", "Thrasher_Warbot.mod", "mods/Thrasher_Warbot/character/meshes/robot/Shooter.mesh", "data/character/meshes/robot/robot.mesh"),
        new("1535100-Kaizo.mod", "Kaizo Expanded.mod", "data/character/meshes/human_male.mesh", "data/character/meshes/human_female.mesh"),
        new("1535109-Hiver_Expansion.mod", "Hiver_Expansion.mod", "data/character/meshes/stick_person/Stick_person3.mesh", "data/character/meshes/stick_person/Stick_person3.mesh"),
        new("1535109-Kaizo.mod", "Kaizo Expanded.mod", "data/character/meshes/human_male.mesh", "data/character/meshes/human_female.mesh"),
        new("1535116-Hiver_Expansion.mod", "Hiver_Expansion.mod", "data/character/meshes/stick_person/Stick_person3.mesh", "data/character/meshes/stick_person/Stick_person3.mesh"),
        new("1535117-Hiver_Expansion.mod", "Hiver_Expansion.mod", "data/character/meshes/stick_person/Stick_person3.mesh", "data/character/meshes/stick_person/Stick_person3.mesh"),
        new("1535117-Kaizo.mod", "Kaizo Expanded.mod", "data/character/meshes/human_male.mesh", "data/character/meshes/human_female.mesh"),
        new("1535127-Kaizo.mod", "Kaizo Expanded.mod", "data/character/meshes/human_male.mesh", "data/character/meshes/human_female.mesh"),
        new("179-ScarletDust.mod", Integration.Source, "data/character/meshes/human/human_male.mesh", "data/character/meshes/human/human_female.mesh"),
        new("30-ScarletDust.mod", Integration.Source, "data/character/meshes/human/human_male.mesh", "data/character/meshes/human/human_female.mesh"),
        new("4998838-CLINT.mod", "CLINT.mod", "mods/CLINT/character/meshes/robot/Type389.mesh", "data/character/meshes/robot/robot.mesh"),
        new("4999260-Thrasher_Warbot.mod", "Thrasher_Warbot.mod", "mods/Thrasher_Warbot/character/meshes/robot/Shooter.mesh", "data/character/meshes/robot/robot.mesh"),
        new("5007294-Oni.mod", "Oni.mod", "mods/Oni/character/meshes/robot/Oni_Body_and_Head.mesh", "data/character/meshes/robot/robot.mesh"),
        new("5007299-Oni.mod", "Oni.mod", "mods/Oni/character/meshes/robot/Oni_Body.mesh", "data/character/meshes/robot/robot.mesh"),
        new("5007302-Oni.mod", "Oni.mod", "mods/Oni/character/meshes/robot/Oni_Body_and_Head.mesh", "data/character/meshes/robot/robot.mesh"),
        new("57773-Newwworld.mod", "Newwworld.mod", "data/character/meshes/stick_person/Stick_person2.mesh", "data/character/meshes/stick_person/Stick_person2.mesh"),
    ];

    internal static readonly Target[] Packs =
    [
        new("10-Great Anims Mod.mod", "Great Anims Mod.mod", "MALE_Great_animation_mod.skeleton", "FEMALE_Great_animation_mod.skeleton"),
        new("1535143-More Combat Animation.mod", "More Combat Animation.mod", "COMBAT_animation_male.skeleton", "COMBAT_animation_female.skeleton"),
        new("10-GROUNDED Attack Animations.mod", "GROUNDED2 Combat Animations.mod", "GROUNDED_Attack_Male.skeleton", "GROUNDED_Attack_Female.skeleton"),
        new("1-Meitou Animation Compatibility.mod", "Meitou Animation Compatibility.mod", "MAC_male.skeleton", "MAC_female.skeleton"),
        new("42-ScarletDust.mod", Integration.Source, "malenia_animation_file_male.skeleton", "malenia_animation_file_female.skeleton"),
    ];

    internal static void Collect(GameDatabase db, List<FcsRecord> changes)
    {
        var control = db.Find(BaseRace);
        if (control?.Type != FcsRecordType.Race || control.DefinedBy != "gamedata.base")
            throw new InvalidOperationException("Missing baseline humanoid.");

        var offered = Packs.Where(p => Ready(db, control, p)).ToArray();
        if (!offered.Any(p => p.Id == LocalPack))
            throw new InvalidOperationException("Missing original animation set on the control race.");

        foreach (var target in Races)
        {
            bool local = target.Origin == Integration.Source;
            var race = local ? Integration.Original(db, target.Id, FcsRecordType.Race) : db.Find(target.Id);
            if (race?.Type != FcsRecordType.Race || race.DefinedBy != target.Origin ||
                !SamePath(race.GetPath("male mesh"), target.Male) || !SamePath(race.GetPath("female mesh"), target.Female))
                continue;

            var missing = offered.Where(p => (local || p.Id == LocalPack) && Missing(db, race, p)).Select(p => p.Id).ToArray();
            if (missing.Length > 0) changes.Add(Integration.LinkEdit(race, ListKey, missing));
        }
    }

    private static bool SamePath(string value, string expected)
    {
        var normalized = value.Replace('\\', '/');
        if (normalized.StartsWith("./", StringComparison.Ordinal)) normalized = normalized[2..];
        return normalized.Equals(expected, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Ready(GameDatabase db, GameRecord control, Target pack)
    {
        var record = db.Find(pack.Id);
        return record?.Type == FcsRecordType.AnimationFile && record.DefinedBy == pack.Origin &&
            control.GetReferences(ListKey).Any(link => link.TargetStringId == pack.Id && link.Values == default) &&
            SamePath(AnimationFiles.BareName(record.GetPath("male animation")), pack.Male) &&
            SamePath(AnimationFiles.BareName(record.GetPath("female animation")), pack.Female);
    }

    private static bool Missing(GameDatabase db, GameRecord race, Target pack)
    {
        if (race.GetReferences(ListKey).Any(link => link.TargetStringId == pack.Id)) return false;

        // The engine de-duplicates by bare skeleton name. Never shadow a same-named alternative.
        bool Occupied(bool female, string name) => AnimationFiles.Of(db, race, null, female)
            .Any(path => SamePath(AnimationFiles.BareName(path), name));
        return !Occupied(false, pack.Male) && !Occupied(true, pack.Female);
    }
}
