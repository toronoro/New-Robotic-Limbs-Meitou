using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Characters;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Modding;
using NewRoboticLimbsMeitou;
using static NewRoboticLimbsMeitou.Integration;

internal static class Offline
{
    private const string Reference = "17-gamedata.quack";
    private const string Animation = "animation files";
    private static int _checks;

    public static void Main(string[] args)
    {
        // dotnet exec --depsfile points AppContext.BaseDirectory at the client. Only load the adapter beside this test assembly.
        string directory = Path.GetDirectoryName(typeof(Offline).Assembly.Location) ?? throw new InvalidDataException("test assembly location");
        AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(directory, "NewRoboticLimbsMeitou.dll"));
        Run(args.Single());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run(string manifestPath)
    {
        var manifest = CodeModManifest.Read(manifestPath);
        Assert(CodeModChecks.ApiProblem(manifest) == null && manifest.ApiVersion == ModApi.DependenciesVersion, "API");
        Assert(CodeModChecks.GameVersionProblem(manifest, new CodeModVersion(0, 37, 0)) == null, "0.37.0 accepted");
        Assert(CodeModChecks.GameVersionProblem(manifest, new CodeModVersion(0, 39, 0)) == null, "0.39.0 accepted");
        Assert(CodeModChecks.GameVersionProblem(manifest, new CodeModVersion(0, 42, 0)) == null, "0.42.0 accepted");
        Assert(CodeModChecks.GameVersionProblem(manifest, new CodeModVersion(0, 42, 1)) != null, "newer release");
        // Meitou checks gameVersion against version.Release, not the full SemVer. This is not a prerelease support claim.
        var preview = new CodeModVersion(0, 42, 0) { Prerelease = "rc.1" };
        Assert(manifest.GameVersion is { } range && !range.Contains(preview), "raw range excludes prereleases");
        Assert(CodeModChecks.GameVersionProblem(manifest, preview) == null, "loader uses base release");
        Assert(CodeModChecks.GameVersionProblem(manifest, new CodeModVersion(0, 43, 0) { Prerelease = "rc.1" }) != null, "future preview");
        Assert(CodeModChecks.GameVersionProblem(manifest, new CodeModVersion(0, 36, 0)) != null, "other release");
        Assert(manifest.Entry == typeof(Entry).FullName && manifest.Assemblies.Single() == typeof(Entry).Assembly.GetName().Name + ".dll", "entry");
        Assert(new Entry() is IModDataPhase && new Entry() is IMod, "mod contracts");
        WriteAndCheckModule();
        TestPopulationAndLinks();
        TestBoundaries();
        Console.WriteLine($"{_checks} checks passed. Synthetic only, API {ModApi.Version}, no world launched.");
    }

    private static void WriteAndCheckModule()
    {
        var module = new FcsFile
        {
            Version = 2, NextId = 2, Author = "toronoro",
            Description = "New Robotic Limbs Port for Meitou 0.37.0-0.42.0. Requires New Robotic Limbs (Ganzorc; archive by Strawander) loaded first."
        };
        module.Dependencies.Add(Source);
        using (var output = new FileStream(Integration.File, FileMode.CreateNew, FileAccess.Write)) FcsWriter.Write(module, output);
        var read = FcsReader.ReadFile(Integration.File);
        Assert(read.FileType == FcsFileType.V17 && read.Version == 2 && read.Records.Count == 0, "empty module");
        Assert(read.Dependencies.SequenceEqual([Source]) && read.References.Count == 0, "only the archive is required");
    }

    private static void Assert(bool ok, string name)
    {
        if (!ok) throw new InvalidDataException(name);
        _checks++;
    }

    private static void Refuses(Action action, string name)
    {
        try { action(); }
        catch (InvalidOperationException) { Assert(true, name); return; }
        throw new InvalidDataException(name);
    }

    private static FcsRecord Row(string id, FcsRecordType type) => new() { StringId = id, Name = "test", RecordType = type };
    private static FcsReference Ref(string id, int a = 0, int b = 0) => new(id, a, b, 0);

    private static GameDatabase Synthetic(bool optional = true, string station = "")
    {
        var db = new GameDatabase();
        db.Files.AddRange(["gamedata.base", "rebirth.mod", Source, Integration.File]);
        var town = Row(Town, FcsRecordType.Town);
        town.Ints["type"] = 4;
        town.References["residents"] = [Ref(Template, 1, 2)];
        db.Change(town, Source);
        var squad = Row(Template, FcsRecordType.SquadTemplate);
        squad.Strings["layout interior"] = "Scarlet Dust";
        squad.References["squad"] = [Ref(Resident, 1)];
        db.Change(squad, Source);
        var person = Row(Resident, FcsRecordType.Character);
        person.Bools["unique"] = true;
        person.References["blueprints"] = [Ref(Research, 1)];
        db.Change(person, Source);
        var tech = Row(Research, FcsRecordType.Research);
        var smith = Row(Smith, FcsRecordType.BuildingFunctionality);
        var use = Row(GenericUse, FcsRecordType.Animation);
        use.Strings["anim name"] = "use";
        db.Change(use, "rebirth.mod");
        smith.References["animation"] = [Ref(GenericUse)];
        smith.References["robotics crafts"] = [Ref("other")];
        db.Change(smith, "rebirth.mod");
        string[] unlockOrder = ["15", "10", "18", "16", "21", "19", "185", "186"];
        var ids = unlockOrder.Select(n => n + "-ScarletDust.mod").ToArray();
        foreach (var id in ids) db.Change(Row(id, FcsRecordType.LimbReplacement), Source);
        tech.References["enable robotics"] = ids.Select(id => Ref(id)).ToList();
        db.Change(tech, Source);
        var delta = LinkEdit(db.Find(Smith)!, "robotics crafts", new[] { "15", "10", "18", "16", "185", "186", "21", "19" }
            .Select(n => n + "-ScarletDust.mod"));
        delta.References["animation"] = [FcsReference.Removed(GenericUse)];
        db.Change(delta, Source);
        if (station != "") db.Change(LinkEdit(db.Find(Smith)!, "animation", [station]), "third");

        var control = Row(Reference, FcsRecordType.Race);
        control.References[Animation] = [];
        foreach (var pack in MotionLinks.Packs.Where(p => optional || p.Origin == Source))
        {
            var set = Row(pack.Id, FcsRecordType.AnimationFile);
            set.Filenames["male animation"] = "synthetic/" + pack.Male;
            set.Filenames["female animation"] = "synthetic/" + pack.Female;
            db.Change(set, pack.Origin);
            control.References[Animation].Add(Ref(pack.Id));
        }
        db.Change(control, "gamedata.base");
        foreach (var body in MotionLinks.Races.Where(b => optional || b.Origin == Source))
        {
            var race = Row(body.Id, FcsRecordType.Race);
            race.Filenames["male mesh"] = "./" + body.Male;
            race.Filenames["female mesh"] = body.Female;
            race.References[Animation] = control.References[Animation]
                .Where(x => (x.TargetStringId == MotionLinks.LocalPack) == (body.Origin == Source)).ToList();
            db.Change(race, body.Origin);
        }
        return db;
    }

    private static int HousingCount(GameDatabase db, string layout, bool owned = false)
    {
        var town = TownData.From(db.Find(Town)!);
        var faction = town.Faction == null ? null : FactionData.From(db.Find(town.Faction)!);
        var house = new TownBuilding("test", "demo", "house", default, 0, false, false, [])
        {
            CanHouse = true, InteriorLayouts = new HashSet<string> { layout }, OwnerFactionId = owned ? "player" : null
        };
        return ResidentHomes.Assign(db, town, faction, [house], "player").Count(h => h.Template.Id == Template);
    }

    private static void TestPopulationAndLinks()
    {
        var db = Synthetic();
        Assert(HousingCount(db, "Scarlet Dust") == 0, "baseline");
        var changes = Plan(db);
        Assert(db.Find(Owner) == null && db.Find(Town)!.ReferenceCount("faction") == 0, "no direct mutation");
        var edits = changes.Where(x => x.RecordType == FcsRecordType.Race).ToList();
        Assert(changes.Count == 19 && edits.Count == 16 && edits.Sum(x => x.References[Animation].Count) == 22, "link scope");
        foreach (var edit in edits)
        {
            bool originalRace = db.Find(edit.StringId)!.DefinedBy == Source;
            var expected = originalRace ? MotionLinks.Packs.Take(4).Select(p => p.Id) : [MotionLinks.LocalPack];
            Assert(edit.References.Count == 1 && edit.References[Animation].Select(l => l.TargetStringId).SequenceEqual(expected) &&
                   edit.References[Animation].All(l => l.Value0 == 0 && l.Value1 == 0 && l.Value2 == 0), "exact links: " + edit.StringId);
        }
        Assert(db.Find(Smith)!.ReferenceCount("animation") == 0, "archive removes use");
        Assert(changes.Single(c => c.StringId == Smith).References.Keys.SequenceEqual(["animation"]), "animation only");
        var before = db.Find(Smith)!.GetReferences("robotics crafts");
        foreach (var change in changes) db.Change(change, Integration.File);
        var faction = FactionData.From(db.Find(Owner)!);
        Assert(faction.DefaultRelation == 0 && faction.Relations.Count == 0 && faction.Residents.Count == 0 && faction.Squads.Count == 0, "owner");
        Assert(HousingCount(db, "Scarlet Dust") == 1, "one home");
        Assert(HousingCount(db, "other") == 0 && HousingCount(db, "Scarlet Dust", true) == 0, "unsuitable or owned house");
        Assert(db.Find(Smith)!.ReferenceCount("robotics crafts") == 9 && db.Find(Smith)!.GetReferences("animation").Single().TargetStringId == GenericUse, "smith");
        Assert(db.Find(Smith)!.GetReferences("robotics crafts").SequenceEqual(before), "unchanged recipe values");
        string[] order = ["15", "10", "18", "16", "185", "186", "21", "19"];
        Assert(db.Find(Smith)!.GetReferences("robotics crafts").Select(r => r.TargetStringId)
            .SequenceEqual(order.Select(n => n + "-ScarletDust.mod").Prepend("other")), "preserve the original crafts order");
        Assert(db.Find(Research)!.GetReferences("enable robotics")[4].TargetStringId == "21-ScarletDust.mod", "research untouched");
        foreach (var target in MotionLinks.Races)
        {
            var race = db.Find(target.Id)!;
            Assert(AnimationFiles.Of(db, race, null, false).Count == 5 && AnimationFiles.Of(db, race, null, true).Count == 5, target.Id);
        }
        Assert(db.Issues.Count == 0 && Plan(db).Count == 0, "clean merge, idempotent");
        Console.WriteLine("Home assignments: 0 -> 1; mismatch/player: 0. 16 race records, 22 links, 5 sets/sex. Smith: 1 + 8.");
    }

    private static void TestBoundaries()
    {
        var minimal = Synthetic(false);
        Assert(Plan(minimal).Count == 3 && !Plan(minimal).Any(c => c.RecordType == FcsRecordType.Race), "original only");
        foreach (string station in new[] { "replacement", GenericUse })
        {
            var edited = Synthetic(false, station);
            Assert(!Plan(edited).Any(c => c.StringId == Smith), "preserve existing animation");
            Assert(edited.Find(Smith)!.GetReferences("animation").Single().TargetStringId == station, "station choice");
        }
        var later = Synthetic(false, "different");
        var remove = LinkEdit(later.Find(Smith)!, "animation", []);
        remove.References["animation"] = [FcsReference.Removed("different")];
        later.Change(remove, "fourth");
        Assert(later.Find(Smith)!.ReferenceCount("animation") == 0 && !Plan(later).Any(c => c.StringId == Smith), "other removal");
        var modified = Synthetic(false);
        var clip = Row(GenericUse, FcsRecordType.Animation);
        clip.Flags = 1;
        clip.Strings["anim name"] = "foreign";
        modified.Change(clip, "third");
        Assert(!Plan(modified).Any(c => c.StringId == Smith), "changed clip");
        var incomplete = Synthetic(false);
        var patch = LinkEdit(incomplete.Find(Smith)!, "robotics crafts", []);
        patch.References["robotics crafts"] = [FcsReference.Removed("186-ScarletDust.mod")];
        incomplete.Change(patch, "third");
        Refuses(() => Plan(incomplete), "do not reintroduce a removed recipe");

        var otherOwner = Synthetic(false);
        otherOwner.Change(LinkEdit(otherOwner.Find(Town)!, "faction", ["someone-else"]), "third");
        Assert(Plan(otherOwner).All(c => c.StringId == Smith), "keep a third-party faction");
        var conflict = Synthetic();
        conflict.Change(Row(Owner, FcsRecordType.Faction), "third");
        Refuses(() => Plan(conflict), "faction collision");
        var absent = Synthetic(false);
        absent.Files.Remove(Source);
        Refuses(() => Plan(absent), "missing archive");
        absent.Files.Add(Source);
        Refuses(() => Plan(absent), "wrong load order");
        var wrong = Synthetic(false);
        var wrongTech = Row(Research, FcsRecordType.Research);
        wrongTech.Flags = 1;
        wrongTech.Bools[FcsRecord.RemovedKey] = true;
        wrong.Change(wrongTech, "third");
        Refuses(() => Plan(wrong), "missing original technology");
        wrong.Change(Row(Research, FcsRecordType.Research), "foreign");
        Refuses(() => Original(wrong, Research, FcsRecordType.Research), "check record origin");
        foreach (string old in new[] { Source, Source.ToUpperInvariant(), Integration.File, "ScarletDust.mod", "NewRoboticLimbsMeitou.mod" })
        {
            var mixed = Synthetic(false);
            mixed.Files.Add(old);
            Refuses(() => Plan(mixed), old);
        }
        var foreign = Synthetic();
        var unwanted = MotionLinks.Races[0].Id;
        var changed = Row(unwanted, FcsRecordType.Race);
        changed.Flags = 1;
        changed.Filenames["female mesh"] = "another-body.mesh";
        foreign.Change(changed, "third");
        Assert(!Plan(foreign).Any(c => c.StringId == unwanted), "unknown body");
        var collision = Synthetic();
        var duplicate = Row("other-pack", FcsRecordType.AnimationFile);
        duplicate.Filenames["female animation"] = "alt/" + MotionLinks.Packs.Last().Female.ToUpperInvariant();
        collision.Change(duplicate, "third");
        collision.Change(LinkEdit(collision.Find(unwanted)!, Animation, ["other-pack"]), "third");
        Assert(!Plan(collision).Any(c => c.StringId == unwanted), "do not shadow the same filename");
        var replaced = Synthetic();
        var first = MotionLinks.Packs[0];
        var badPack = Row(first.Id, FcsRecordType.AnimationFile);
        badPack.Filenames["male animation"] = "a-different-animation.skeleton";
        badPack.Flags = 1;
        replaced.Change(badPack, "third");
        Assert(!Plan(replaced).Where(c => c.RecordType == FcsRecordType.Race)
            .SelectMany(c => c.References[Animation]).Any(r => r.TargetStringId == first.Id), "unknown pack");
        var changedTown = Synthetic(false);
        changedTown.Change(LinkEdit(changedTown.Find(Town)!, "residents", ["different"]), "third");
        Assert(Plan(changedTown).All(c => c.StringId == Smith), "population changes stay intact");
        var missing = Synthetic(false);
        var lost = Row(Research, FcsRecordType.Research);
        lost.Flags = 1;
        lost.References["enable robotics"] = [FcsReference.Removed("186-ScarletDust.mod")];
        missing.Change(lost, "third");
        Refuses(() => Plan(missing), "missing recipe");
    }
}
