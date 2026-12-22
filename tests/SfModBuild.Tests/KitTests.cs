using System.IO.Compression;
using System.Text;
using Xunit;

namespace SfModBuild.Tests;

/// <summary>0.12.0: sf-mod-build kit puts a made-up mod's tested zip, store texts, page fields and pictures in a new
/// folder with a manifest, stops on a zip that isn't the tested one, shows an update's text changes, and files the kit
/// away after the upload.</summary>
public class KitTests
{
    static int RunApp(out string output, params string[] args)
    {
        var sw = new StringWriter();
        var code = App.Run(args, new FakeHostEnv(), sw);
        output = sw.ToString();
        return code;
    }

    static string P(params string[] parts) => Path.Combine(parts);

    const string Sites =
        "\"nexus\": { \"texts\": [\"store/nexus-description.bbcode.txt\", \"store/short.txt\"], \"fields\": [\"store/page.md\"], \"pictures\": \"store/pictures\" }, " +
        "\"creations\": { \"texts\": [\"store/creations.txt\"] }";

    static string Project(string sites = Sites, string more = "") =>
        "{ \"plugin\": \"MyMod.esm\", \"version\": \"1.1.0\", \"scripts\": { \"namespaces\": [\"MYM\"] }, " + more +
        "\"builder\": { \"command\": [\"python\"], \"args\": [\"{dist}\"] }, \"kit\": { " + sites + " } }";

    static string MakeZip(TempDir t, string name, params (string Name, string Text)[] files)
    {
        var path = P(t.Path, name);
        using var z = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (n, text) in files)
        {
            using var s = z.CreateEntry(n).Open();
            s.Write(Encoding.UTF8.GetBytes(text));
        }
        return path;
    }

    /// <summary>A made-up mod with a tested zip, store texts, page fields and pictures. Returns the zip's SHA-256.</summary>
    static string MakeMod(TempDir t, string? project = null)
    {
        t.File("sfmod.json", project ?? Project());
        t.File("Scripts/Source/MYM/MyQuestScript.psc", "ScriptName MYM:MyQuestScript Extends Quest\n");
        t.File("store/nexus-description.bbcode.txt", "[b]My Mod[/b]\r\nIt opens doors {version}.\r\n");
        t.File("store/short.txt", "Opens doors.");
        t.File("store/page.md", "Version {version}, file {zip}, {name}, {plugin}, {other}\r\n");
        t.File("store/creations.txt", "MY MOD\r\n");
        t.File("store/pictures/main.png", "a drawn door");
        t.File("store/pictures/second.PNG", "a drawn key");
        t.File("store/pictures/notes.txt", "mine");
        return Zip.Sha256(MakeZip(t, "MyMod-1.1.0.zip", ("MyMod.esm", "plugin"), ("MyMod - Main.ba2", Fake.Ba2("main")), ("README-MyMod.md", "read me")));
    }

    static int Kit(out string output, TempDir t, string site, string tested, params string[] more) =>
        RunApp(out output, new[] { "kit", t.Path, "--site", site, "--tested", tested, "--out", P(t.Path, "kit") }.Concat(more).ToArray());

    static List<string> Files(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToList();

    static void AssertManifest(string kit)
    {
        var lines = File.ReadAllLines(P(kit, "MANIFEST.txt")).Where(l => !l.StartsWith('#')).ToList();
        Assert.Equal(Files(kit).Where(f => f != "MANIFEST.txt"), lines.Select(l => l[66..]).Order(StringComparer.Ordinal));
        foreach (var l in lines) Assert.Equal(Zip.Sha256(P(kit, l[66..])), l[..64]);
    }

    [Fact]
    public void NexusKitHoldsTheTestedZipTextsFieldsAndPictures()
    {
        using var t = new TempDir();
        var sha = MakeMod(t);
        Assert.Equal(0, Kit(out var o, t, "nexus", sha.ToUpperInvariant()));
        var kit = P(t.Path, "kit");
        Assert.Equal(new[] { "MANIFEST.txt", "MyMod-1.1.0.zip", "images/main.png", "images/second.PNG", "nexus-description.bbcode.txt", "page.md", "short.txt" }, Files(kit));
        Assert.Equal(sha, Zip.Sha256(P(kit, "MyMod-1.1.0.zip")));
        // a text stays byte for byte; a field file gets its values, and an unknown {word} stays
        Assert.Equal(File.ReadAllBytes(P(t.Path, "store", "nexus-description.bbcode.txt")), File.ReadAllBytes(P(kit, "nexus-description.bbcode.txt")));
        Assert.Equal("Version 1.1.0, file MyMod-1.1.0.zip, MyMod, MyMod, {other}\r\n", File.ReadAllText(P(kit, "page.md")));
        AssertManifest(kit);
        Assert.Contains("# uploaded: not yet\n", File.ReadAllText(P(kit, "MANIFEST.txt")));
        Assert.Contains("notes.txt (not a picture)", o);
        Assert.Contains("RESULT: OK", o);
        Assert.Contains("upload it yourself", o);
    }

    [Fact]
    public void AZipThatIsNotTheTestedOneStopsTheKit()
    {
        using var t = new TempDir();
        MakeMod(t);
        Assert.Equal(1, Kit(out var o, t, "nexus", new string('a', 64)));
        Assert.Contains("isn't the tested zip", o);
        Assert.Contains("RESULT: NO KIT", o);
        Assert.False(Directory.Exists(P(t.Path, "kit")));
    }

    [Theory]
    [InlineData("{0}  MyMod-1.1.0.zip\n", 0)]
    [InlineData("other\r\n{0} *release\\MyMod-1.1.0.zip\r\n", 0)]
    [InlineData("{0}\n", 0)]
    [InlineData("{0}  MyMod-1.0.0.zip\n", 2)]   // another zip's checksum
    [InlineData("nothing here\n", 2)]
    public void TheHashIsReadFromAFile(string text, int code)
    {
        using var t = new TempDir();
        var sha = MakeMod(t);
        var file = t.File("tested.sha256", string.Format(text, sha));
        Assert.Equal(code, Kit(out var o, t, "nexus", file));
        if (code != 0) Assert.Contains("no SHA-256 for MyMod-1.1.0.zip", o);
        Assert.Equal(code == 0, Directory.Exists(P(t.Path, "kit")));
    }

    [Fact]
    public void EveryMissingPieceIsNamedAndNothingIsMade()
    {
        using var t = new TempDir();
        var sha = MakeMod(t);
        File.Delete(P(t.Path, "store", "short.txt"));
        t.File("store/page.md", " \r\n");
        Directory.Delete(P(t.Path, "store", "pictures"), true);
        Assert.Equal(1, Kit(out var o, t, "nexus", sha));
        Assert.Contains("short.txt (kit.texts)", o);
        Assert.Contains("page.md (kit.fields) is empty", o);
        Assert.Contains("(kit.pictures)", o);
        Assert.Contains("3 PROBLEM(S)", o);
        Assert.False(Directory.Exists(P(t.Path, "kit")));
        Assert.False(Directory.Exists(P(t.Path, "kit" + Zip.PartialSuffix)));
    }

    [Fact]
    public void AFolderWithFilesIsNeverWrittenOver()
    {
        using var t = new TempDir();
        var sha = MakeMod(t);
        t.File("kit/mine.txt", "mine");
        Assert.Equal(2, Kit(out var o, t, "nexus", sha));
        Assert.Contains("already holds files", o);
        Assert.Equal(new[] { "mine.txt" }, Files(P(t.Path, "kit")));
    }

    [Fact]
    public void AZipOfAnotherVersionOrModStopsTheKit()
    {
        using var t = new TempDir();
        MakeMod(t);
        var other = MakeZip(t, "Other-1.0.0.zip", ("Other.esm", "x"));
        Assert.Equal(1, Kit(out var o, t, "nexus", Zip.Sha256(other), "--zip", other));
        Assert.Contains("isn't a zip this project makes at version 1.1.0", o);
        Assert.Contains("holds Other.esm, and this project's is MyMod.esm", o);
    }

    [Fact]
    public void AZipRepackNamedAnewIsToldWhichNameToTake()
    {
        using var t = new TempDir();
        MakeMod(t);
        var fixedZip = P(t.Path, "MyMod-1.1.0-r2.zip");
        Assert.Equal(0, RunApp(out _, "repack", P(t.Path, "MyMod-1.1.0.zip"), "--set", "README-MyMod.md=" + t.File("README.md", "read me, please"), "--out", fixedZip));
        var sha = Zip.Sha256(fixedZip);
        Assert.Equal(1, Kit(out var o, t, "nexus", sha, "--zip", fixedZip));
        Assert.Contains("If repack wrote it under a new name, rename it to the zip it came from", o);
        // and that fix works
        var renamed = P(t.Path, "fixed", "MyMod-1.1.0.zip");
        Directory.CreateDirectory(P(t.Path, "fixed"));
        File.Move(fixedZip, renamed);
        Assert.Equal(0, Kit(out o, t, "nexus", sha, "--zip", renamed));
        Assert.Equal(sha, Zip.Sha256(P(t.Path, "kit", "MyMod-1.1.0.zip")));
    }

    [Theory]
    [InlineData("{name}.zip", true)]
    [InlineData("{name}-{version}.zip", false)]
    public void AZipNameWithoutAVersionGetsAWarning(string name, bool warns)
    {
        // the zip was made at 1.1.0 and the project has moved on; only a name with the version in it can show that
        using var t = new TempDir();
        MakeMod(t, Project(more: $"\"zip\": {{ \"name\": \"{name}\" }}, "));
        var zip = MakeZip(t, "MyMod.zip", ("MyMod.esm", "plugin"));
        var tested = warns ? zip : P(t.Path, "MyMod-1.1.0.zip");
        Assert.Equal(0, Kit(out var o, t, "nexus", Zip.Sha256(tested), "--zip", tested));
        Assert.Equal(warns, o.Contains("WARNING  MyMod.zip doesn't have 1.1.0, the version in sfmod.json, in its name, so kit can't tell whether it was built at that version"));
    }

    [Fact]
    public void TwoFilesWithOneNameStopTheKit()
    {
        using var t = new TempDir();
        var sha = MakeMod(t, Project("\"nexus\": { \"texts\": [\"store/short.txt\", \"Manifest.txt\"], \"fields\": [\"other/Short.txt\"] }"));
        t.File("other/Short.txt");
        t.File("Manifest.txt");
        Assert.Equal(1, Kit(out var o, t, "nexus", sha));
        Assert.Contains("2 PROBLEM(S)", o);
        Assert.Contains("would be named short.txt", o);
    }

    [Fact]
    public void CreationsKitTakesThePluginAndArchivesOutOfTheZip()
    {
        using var t = new TempDir();
        var sha = MakeMod(t);
        Assert.Equal(0, Kit(out var o, t, "creations", sha));
        var kit = P(t.Path, "kit");
        Assert.Equal(new[] { "MANIFEST.txt", "MyMod - Main.ba2", "MyMod.esm", "creations.txt" }, Files(kit));
        Assert.Equal(Fake.Ba2("main"), File.ReadAllText(P(kit, "MyMod - Main.ba2")));
        Assert.Contains("left out README-MyMod.md", o);
        AssertManifest(kit);
    }

    [Fact]
    public void AnArchiveNamedToLandOutsideTheKitStopsIt()
    {
        using var t = new TempDir();
        MakeMod(t);
        File.Delete(P(t.Path, "MyMod-1.1.0.zip"));
        var zip = MakeZip(t, "MyMod-1.1.0.zip", ("MyMod.esm", "plugin"), ("..\\..\\escaped.ba2", "outside"));
        // mark each entry as made on Unix (byte 5 of its central directory record), where a backslash is part of the name
        var data = File.ReadAllBytes(zip);
        for (var i = 0; i + 5 < data.Length; i++)
            if (data.AsSpan(i, 4).SequenceEqual("PK\u0001\u0002"u8)) data[i + 5] = 3;
        File.WriteAllBytes(zip, data);
        var kit = P(t.Path, "a", "b", "kit");
        Assert.Equal(1, RunApp(out var o, "kit", t.Path, "--site", "creations", "--tested", Zip.Sha256(zip), "--out", kit));
        Assert.Contains("unsafe name", o);
        Assert.Contains("RESULT: NO KIT", o);
        Assert.Empty(Directory.GetFiles(t.Path, "*escaped.ba2", SearchOption.AllDirectories));
        Assert.False(Directory.Exists(kit));
    }

    [Fact]
    public void ConsoleArchivesComeFromTheTestedBuildOnly()
    {
        using var t = new TempDir();
        var sha = MakeMod(t, Project(more: "\"xbox\": true, "));
        Assert.Equal(1, Kit(out var o, t, "creations", sha));
        Assert.Contains("has no MyMod.esm", o);

        t.File("creations-out/MyMod.esm", "plugin");
        t.File("creations-out/MyMod - Main.ba2", Fake.Ba2("main of a later build"));
        t.File("creations-out/MyMod - Main_xbox.ba2", Fake.Ba2("xbox"));
        Assert.Equal(1, Kit(out o, t, "creations", sha));
        Assert.Contains("isn't the MyMod - Main.ba2 in the tested zip", o);
        Assert.Contains("has no MyMod - Main_ps.ba2", o);

        t.File("creations-out/MyMod - Main.ba2", Fake.Ba2("main"));
        t.File("creations-out/MyMod - Main_ps.ba2", Fake.Ba2("ps"));
        Assert.Equal(0, Kit(out _, t, "creations", sha));
        Assert.Equal(new[] { "MANIFEST.txt", "MyMod - Main.ba2", "MyMod - Main_ps.ba2", "MyMod - Main_xbox.ba2", "MyMod.esm", "creations.txt" }, Files(P(t.Path, "kit")));
    }

    // a pack stopped while Archive2 wrote the console archives leaves the PC zip whole and one of them cut short
    [Theory]
    [InlineData("MyMod - Main_xbox.ba2")]
    [InlineData("MyMod - Main_ps.ba2")]
    public void AConsoleArchiveThatIsNotWholeStopsTheKit(string cut)
    {
        using var t = new TempDir();
        var sha = MakeMod(t, Project(more: "\"xbox\": true, "));
        t.File("creations-out/MyMod.esm", "plugin");
        t.File("creations-out/MyMod - Main.ba2", Fake.Ba2("main"));
        foreach (var name in new[] { "MyMod - Main_xbox.ba2", "MyMod - Main_ps.ba2" })
            t.File("creations-out/" + name, name == cut ? Fake.Ba2("console")[..^3] : Fake.Ba2("console"));
        Assert.Equal(1, Kit(out var o, t, "creations", sha));
        Assert.Contains($"PROBLEM  {P(t.Path, "creations-out", cut)} isn't a whole archive", o);
        Assert.Contains("run sf-mod-build pack again", o);
        Assert.Contains("1 PROBLEM(S)", o);
        Assert.False(Directory.Exists(P(t.Path, "kit")));
    }

    [Theory]
    [InlineData("nexus")]
    [InlineData("creations")]
    public void AZipWithAnArchiveThatIsNotWholeStopsTheKit(string site)
    {
        // a zip an older version made after a pack that failed
        using var t = new TempDir();
        MakeMod(t);
        File.Delete(P(t.Path, "MyMod-1.1.0.zip"));
        var zip = MakeZip(t, "MyMod-1.1.0.zip", ("MyMod.esm", "plugin"), ("MyMod - Main.ba2", Fake.Ba2("main")[..^1]));
        Assert.Equal(1, Kit(out var o, t, site, Zip.Sha256(zip)));
        Assert.Contains("PROBLEM  \"MyMod - Main.ba2\" in MyMod-1.1.0.zip isn't a whole archive", o);
        Assert.False(Directory.Exists(P(t.Path, "kit")));
    }

    [Theory]
    [InlineData("nexus")]
    [InlineData("creations")]
    public void AZipWithAnArchiveMadeWithoutNamesGoesInTheKit(string site)
    {
        using var t = new TempDir();
        MakeMod(t);
        File.Delete(P(t.Path, "MyMod-1.1.0.zip"));
        var zip = MakeZip(t, "MyMod-1.1.0.zip", ("MyMod.esm", "plugin"), ("MyMod - Main.ba2", Fake.Ba2WithoutNames("made-up data")));
        Assert.Equal(0, Kit(out var o, t, site, Zip.Sha256(zip)));
        Assert.DoesNotContain("PROBLEM", o);
    }

    [Fact]
    public void AModWithoutArchivesNeedsNoCreationsOut()
    {
        // pack makes no creations-out for it, "xbox" or not
        using var t = new TempDir();
        MakeMod(t, Project(more: "\"xbox\": true, "));
        File.Delete(P(t.Path, "MyMod-1.1.0.zip"));
        var sha = Zip.Sha256(MakeZip(t, "MyMod-1.1.0.zip", ("MyMod.esm", "plugin")));
        Assert.Equal(0, Kit(out _, t, "creations", sha));
        Assert.Equal(new[] { "MANIFEST.txt", "MyMod.esm", "creations.txt" }, Files(P(t.Path, "kit")));
    }

    [Fact]
    public void AFolderInThePicturesFolderIsNamed()
    {
        // art writes a folder for each site, so the folder above them is an easy slip
        using var t = new TempDir();
        var sha = MakeMod(t);
        t.File("store/pictures/nexus/banner.png", "a drawn banner");
        Assert.Equal(0, Kit(out var o, t, "nexus", sha));
        Assert.Contains($"left out {P(t.Path, "store", "pictures", "nexus")} (a folder", o);
    }

    [Fact]
    public void OneZipForAllMayHoldAPluginTheProjectDoesNotName()
    {
        // zip ships it with "split": false, but another mod's zip is still refused
        using var t = new TempDir();
        MakeMod(t, Project(more: "\"zip\": { \"split\": false }, "));
        File.Delete(P(t.Path, "MyMod-1.1.0.zip"));
        var other = Zip.Sha256(MakeZip(t, "MyMod-1.1.0.zip", ("MyMod-Optional.esm", "optional")));
        Assert.Equal(1, Kit(out var o, t, "nexus", other));
        Assert.Contains("this project's is MyMod.esm", o);
        File.Delete(P(t.Path, "MyMod-1.1.0.zip"));
        var sha = Zip.Sha256(MakeZip(t, "MyMod-1.1.0.zip", ("MyMod.esm", "plugin"), ("MyMod-Optional.esm", "optional")));
        Assert.Equal(0, Kit(out _, t, "nexus", sha));
    }

    [Fact]
    public void APartsKitUsesThePartsOwnTexts()
    {
        using var t = new TempDir();
        MakeMod(t, Project("\"nexus\": { \"texts\": [\"{plugin}/short.txt\"], \"fields\": [\"store/page.md\"] }", "\"parts\": [ { \"plugin\": \"MyMod-Extra.esm\" } ], "));
        t.File("MyMod-Extra/short.txt", "The extra doors.");
        var zip = MakeZip(t, "MyMod-Extra-1.1.0.zip", ("MyMod-Extra.esm", "extra"));
        Assert.Equal(0, Kit(out var o, t, "nexus", Zip.Sha256(zip), "--zip", zip));
        Assert.Contains("the nexus kit of MyMod-Extra-1.1.0.zip is in", o);
        Assert.Equal("The extra doors.", File.ReadAllText(P(t.Path, "kit", "short.txt")));
        Assert.Contains("file MyMod-Extra-1.1.0.zip, MyMod, MyMod-Extra,", File.ReadAllText(P(t.Path, "kit", "page.md")));
    }

    [Fact]
    public void AnUpdateKitShowsOldAndNewText()
    {
        using var t = new TempDir();
        var sha = MakeMod(t);
        t.File("last/nexus-description.bbcode.txt", "[b]My Mod[/b]\nIt opens a door.\nGone.\n");
        t.File("last/short.txt", "Opens doors.\n");
        t.File("last/images/main.png", "another door");
        t.File("last/images/old.png");
        Assert.Equal(0, Kit(out var o, t, "nexus", sha, "--update", P(t.Path, "last")));
        var update = File.ReadAllText(P(t.Path, "kit", "update.txt"));
        Assert.Contains("nexus-description.bbcode.txt: 1 change\nline 2\n  Old: It opens a door.\n  Old: Gone.\n  New: It opens doors {version}.\n", update);
        Assert.Contains("short.txt: no change\n", update);
        Assert.Contains("images/main.png: changed\nimages/second.PNG: new\nimages/old.png: not in this kit\n", update);
        Assert.Contains("update     New: It opens doors {version}.", o);
        AssertManifest(P(t.Path, "kit"));
    }

    [Fact]
    public void AnUpdateKitWithoutPicturesNamesTheOldOnes()
    {
        using var t = new TempDir();
        var sha = MakeMod(t, Project("\"nexus\": { \"texts\": [\"store/short.txt\"] }"));
        t.File("last/short.txt", "Opens doors.");
        t.File("last/images/main.png");
        Assert.Equal(0, Kit(out _, t, "nexus", sha, "--update", P(t.Path, "last")));
        Assert.Contains("images/main.png: not in this kit\n", File.ReadAllText(P(t.Path, "kit", "update.txt")));
    }

    [Fact]
    public void AnUpdateFolderWithNoneOfTheTextsStopsTheKit()
    {
        using var t = new TempDir();
        var sha = MakeMod(t);
        t.File("last/other.txt");
        Assert.Equal(1, Kit(out var o, t, "nexus", sha, "--update", P(t.Path, "last")));
        Assert.Contains("has none of the texts", o);
        Assert.False(Directory.Exists(P(t.Path, "kit")));
    }

    [Fact]
    public void DiffFindsEachPlace()
    {
        var d = SfModBuild.Kit.Diff(new[] { "a", "b", "c", "d" }, new[] { "a", "B", "c", "d", "e" });
        Assert.Equal(2, d.Count);
        Assert.Equal((2, "b", "B"), (d[0].Line, d[0].Old.Single(), d[0].New.Single()));
        Assert.Equal((5, 0, "e"), (d[1].Line, d[1].Old.Count, d[1].New.Single()));
        Assert.Empty(SfModBuild.Kit.Diff(new[] { "a" }, new[] { "a" }));
    }

    static int Archive(out string output, TempDir t, string to = "filed/2026-12-22") =>
        RunApp(out output, "kit", "--archive", P(t.Path, "kit"), "--to", P(t.Path, to), "--uploaded", "2026-12-22 https://example.com/mods/1");

    [Fact]
    public void ArchiveMovesTheKitAndRecordsTheUpload()
    {
        using var t = new TempDir();
        var sha = MakeMod(t);
        Assert.Equal(0, Kit(out _, t, "nexus", sha));
        var before = Files(P(t.Path, "kit"));
        t.File("kit/images/Thumbs.db");   // Explorer's own file doesn't stop it and isn't filed
        Assert.Equal(0, Archive(out var o, t));
        var filed = P(t.Path, "filed", "2026-12-22");
        Assert.False(Directory.Exists(P(t.Path, "kit")));
        Assert.Equal(before, Files(filed));
        AssertManifest(filed);
        Assert.Contains("# uploaded: 2026-12-22 https://example.com/mods/1\n", File.ReadAllText(P(filed, "MANIFEST.txt")));
        Assert.Contains("RESULT: OK, the kit is filed", o);

        // the filed kit is what the next update is compared with, and it isn't filed twice
        Assert.Equal(0, Kit(out o, t, "nexus", sha, "--update", filed));
        Assert.Contains("pictures: no change", o);
        Assert.Equal(2, RunApp(out o, "kit", "--archive", filed, "--to", P(t.Path, "again"), "--uploaded", "x"));
        Assert.Contains("was filed before", o);
    }

    [Fact]
    public void ArchiveStopsWhenTheKitChanged()
    {
        using var t = new TempDir();
        var sha = MakeMod(t);
        Assert.Equal(0, Kit(out _, t, "nexus", sha));
        t.File("kit/short.txt", "Opens every door.");
        t.File("kit/extra.txt");
        File.Delete(P(t.Path, "kit", "page.md"));
        var before = Files(P(t.Path, "kit"));
        Assert.Equal(1, Archive(out var o, t));
        Assert.Contains("short.txt changed after the kit was made", o);
        Assert.Contains("extra.txt isn't in MANIFEST.txt", o);
        Assert.Contains("page.md is in MANIFEST.txt but not in the kit", o);
        Assert.Contains("RESULT: NOT FILED", o);
        Assert.Equal(before, Files(P(t.Path, "kit")));
        Assert.False(Directory.Exists(P(t.Path, "filed")));
    }

    [Fact]
    public void ArchiveNeverWritesOverAFolder()
    {
        using var t = new TempDir();
        var sha = MakeMod(t);
        Assert.Equal(0, Kit(out _, t, "nexus", sha));
        t.File("filed/2026-12-22/mine.txt", "mine");
        Assert.Equal(2, Archive(out var o, t));
        Assert.Contains("already holds files", o);
        Assert.Equal(2, Archive(out o, t, "kit/images/filed"));
        Assert.Contains("in the kit's own folder", o);
        Assert.True(File.Exists(P(t.Path, "kit", "MANIFEST.txt")));
    }

    [Theory]
    [InlineData("--site is missing", "kit")]
    [InlineData("isn't a site", "kit", "--site", "steam")]
    [InlineData("SHA-256 is missing", "kit", "--site", "nexus")]
    [InlineData("--to goes with --archive", "kit", "--site", "nexus", "--to", "x")]
    [InlineData("--archive needs", "kit", "--archive", "x")]
    [InlineData("--archive takes only", "kit", "--archive", "x", "--site", "nexus")]
    public void WrongOptionsAreRefused(string says, params string[] args)
    {
        Assert.Equal(2, RunApp(out var o, args));
        Assert.Contains(says == "--site is missing" ? "the site is missing" : says, o);
    }

    [Theory]
    [InlineData("\"steam\": {}", "kit.steam")]
    [InlineData("\"nexus\": []", "kit.nexus")]
    [InlineData("\"nexus\": { \"texts\": \"a.txt\" }", "kit.nexus.texts")]
    [InlineData("\"nexus\": { \"fields\": [\"store/\"] }", "names a folder")]
    [InlineData("\"nexus\": { \"texts\": [\"store/short-{version}.txt\"] }", "{version} in a text's file name")]
    [InlineData("\"nexus\": { \"pictures\": \"{verison}\" }", "did you mean {version}")]
    public void AWrongKitSectionIsNamed(string sites, string says)
    {
        using var t = new TempDir();
        MakeMod(t, Project(sites));
        Assert.Equal(2, Kit(out var o, t, "nexus", new string('a', 64)));
        Assert.Contains(says, o);
    }

    [Fact]
    public void AProjectWithoutTheSiteIsToldWhatToAdd()
    {
        using var t = new TempDir();
        var sha = MakeMod(t, Project("\"creations\": {}"));
        Assert.Equal(2, Kit(out var o, t, "nexus", sha));
        Assert.Contains("no \"kit\" section for nexus", o);
    }
}
