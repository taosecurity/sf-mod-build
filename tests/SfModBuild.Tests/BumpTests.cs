using System.Text;
using Xunit;

namespace SfModBuild.Tests;

/// <summary>0.11.0: sf-mod-build bump changes a made-up mod's version in sfmod.json and in each place its bump section
/// names, lists every other line that names the old version, and writes nothing when a place doesn't hold it.</summary>
public class BumpTests
{
    static int RunApp(out string output, params string[] args)
    {
        var sw = new StringWriter();
        var code = App.Run(args, new FakeHostEnv(), sw);
        output = sw.ToString();
        return code;
    }

    static int Bump(out string output, string root, string to, params string[] options) =>
        RunApp(out output, new[] { "bump", to, root }.Concat(options).ToArray());

    static string P(params string[] parts) => Path.Combine(parts);
    static string Read(string root, string rel) => File.ReadAllText(Path.Combine(root, rel));

    static Dictionary<string, byte[]> Snapshot(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(root, f), File.ReadAllBytes);

    static void AssertUnchanged(string root, Dictionary<string, byte[]> before)
    {
        var after = Snapshot(root);
        Assert.Equal(before.Keys.OrderBy(k => k), after.Keys.OrderBy(k => k));
        foreach (var (k, v) in before) Assert.Equal(v, after[k]);
    }

    const string Places =
        "\"README.md\": [\"Version: {version}\"], " +
        "\"Scripts/Source/MYM/MyQuestScript.psc\": [\"ModVersion = \\\"{version}\\\"\", \"VersionNumber = {number} \", \"patch ({version} = {number})\"], " +
        "\"testplan/logrules.json\": [\"\\\"version\\\": \\\"{version}\\\"\", \"starting {version}\", \"MYM_Version {number}\"]";

    static string Project(string bump, string version = "0.8.7") =>
        "{\n  // the mod's version is \"version\"\n  \"plugin\": \"MyMod.esm\",\n  \"version\": \"" + version + "\",\n  \"builder\": { \"command\": [\"python\"], \"args\": [\"{dist}\"] }"
        + (bump.Length > 0 ? ",\n  \"bump\": { " + bump + " }" : "") + "\n}\n";

    /// <summary>A made-up mod whose version stands in a README, a script, log rules, comments and a changelog.</summary>
    static string MakeMod(TempDir t, string? project = null)
    {
        t.File("sfmod.json", project ?? Project("\"number\": [1000, 100, 1], \"places\": { " + Places + " }"));
        t.File("README.md", "# My Mod\r\n\r\nVersion: 0.8.7\r\nWorks since 0.8.70 and 10.8.7.\r\n");
        t.File("Scripts/Source/MYM/MyQuestScript.psc",
            "ScriptName MYM:MyQuestScript Extends Quest\nString Property ModVersion = \"0.8.7\" Auto Const\n; major*1000 + minor*100 + patch (0.8.7 = 807)\nInt Property VersionNumber = 807 Auto Const\n; 0.8.7: the door opens\n");
        t.File("testplan/logrules.json", "{\n \"version\": \"0.8.7\",\n \"re\": \"MYM: starting 0\\\\.8\\\\.7\\\\b\",\n \"re2\": \"MYM_Version 807\\\\b\"\n}\n");
        t.File("CHANGELOG.md", "## 0.8.7\n- A fix to 0.8.7.\n## 0.8.6\n");
        t.File("dist/README.md", "Version: 0.8.7\n");
        t.File("Addon/sfmod.json", "{ \"version\": \"0.8.7\" }");
        return t.Path;
    }

    [Fact]
    public void DryRunListsEveryPlaceAndWritesNothing()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        var before = Snapshot(root);
        Assert.Equal(0, Bump(out var o, root, "0.8.8"));
        AssertUnchanged(root, before);
        var psc = P("Scripts", "Source", "MYM", "MyQuestScript.psc");
        Assert.Contains("  version: 0.8.7 to 0.8.8", o);
        Assert.Contains("  number: 807 to 808", o);
        Assert.Contains("changed  sfmod.json:4: \"version\": \"0.8.8\",", o);
        Assert.Contains("changed  README.md:3: Version: 0.8.8", o);
        Assert.Contains($"changed  {psc}:3: ; major*1000 + minor*100 + patch (0.8.8 = 808)", o);
        Assert.Contains($"left     {psc}:5: ; 0.8.7: the door opens", o);
        Assert.Contains("history  CHANGELOG.md: 2 lines name 0.8.7; not listed", o);
        Assert.DoesNotContain("dist", o.Split('\n').Where(l => l.StartsWith("left")).Aggregate("", (a, b) => a + b));
        Assert.DoesNotContain("Addon", o);
        Assert.Contains("RESULT: OK, dry run: would change 8 lines in 4 files; 1 line left. Run again with --write", o);
        Assert.Equal(8, o.Split('\n').Count(l => l.StartsWith("changed  ")));
    }

    [Fact]
    public void WriteChangesOnlyTheNamedPlaces()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        var before = Snapshot(root);
        Assert.Equal(0, Bump(out var o, root, "0.8.8", "--write"));
        Assert.Contains("RESULT: OK, 0.8.7 is now 0.8.8: changed 8 lines in 4 files; 1 line left.", o);
        Assert.Equal(Encoding.UTF8.GetString(before["sfmod.json"]).Replace("0.8.7", "0.8.8"), Read(root, "sfmod.json"));
        Assert.Equal("# My Mod\r\n\r\nVersion: 0.8.8\r\nWorks since 0.8.70 and 10.8.7.\r\n", Read(root, "README.md"));
        Assert.Equal(
            "ScriptName MYM:MyQuestScript Extends Quest\nString Property ModVersion = \"0.8.8\" Auto Const\n; major*1000 + minor*100 + patch (0.8.8 = 808)\nInt Property VersionNumber = 808 Auto Const\n; 0.8.7: the door opens\n",
            Read(root, "Scripts/Source/MYM/MyQuestScript.psc"));
        Assert.Equal("{\n \"version\": \"0.8.8\",\n \"re\": \"MYM: starting 0\\\\.8\\\\.8\\\\b\",\n \"re2\": \"MYM_Version 808\\\\b\"\n}\n", Read(root, "testplan/logrules.json"));
        foreach (var same in new[] { "CHANGELOG.md", P("dist", "README.md"), P("Addon", "sfmod.json") })
            Assert.Equal(before[same], File.ReadAllBytes(Path.Combine(root, same)));
        Assert.Equal(before.Count, Snapshot(root).Count);   // no temporary file stays
    }

    [Fact]
    public void AByteOrderMarkStays()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        foreach (var f in new[] { "sfmod.json", "README.md" })
            File.WriteAllText(Path.Combine(root, f), Read(root, f), new UTF8Encoding(true));
        Assert.Equal(0, Bump(out _, root, "0.8.8", "--write"));
        foreach (var f in new[] { "sfmod.json", "README.md" })
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(Path.Combine(root, f))[..3]);
        Assert.Contains("\"version\": \"0.8.8\"", Read(root, "sfmod.json"));
    }

    [Theory]
    [InlineData("Version: 0.8.6", "doesn't have 0.8.7: line 1 has Version: 0.8.6. Correct that line by hand first")]
    [InlineData("Version: 0.8.70", "doesn't have 0.8.7: line 1 has Version: 0.8.70.")]
    [InlineData("No number here", "isn't in the file.")]
    [InlineData("Version: 0.8.7\nVersion: 0.8.7", "is there 2 times (lines 1 and 2)")]
    public void APlaceWithoutExactlyOneOldVersionStopsIt(string readme, string says)
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        t.File("README.md", readme + "\n");
        var before = Snapshot(root);
        Assert.Equal(1, Bump(out var o, root, "0.8.8", "--write"));
        AssertUnchanged(root, before);
        Assert.Contains("PROBLEM  README.md: \"Version: {version}\" " + says.Replace("lines 1 and 2", "lines 1, 2"), o);
        Assert.Contains("RESULT: NOT BUMPED (1 problem; nothing written)", o);
    }

    [Fact]
    public void AVersionNumberThatFellBehindStopsIt()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        t.File("testplan/logrules.json", Read(root, "testplan/logrules.json").Replace("807", "805"));
        var before = Snapshot(root);
        Assert.Equal(1, Bump(out var o, root, "0.8.8", "--write"));
        AssertUnchanged(root, before);
        Assert.Contains("\"MYM_Version {number}\" doesn't have 0.8.7 (number 807): line 4 has MYM_Version 805.", o);
    }

    [Fact]
    public void ANumberThatWouldMeanTwoVersionsStopsIt()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        var before = Snapshot(root);
        Assert.Equal(1, Bump(out var o, root, "0.10.0", "--write"));
        AssertUnchanged(root, before);
        Assert.Contains("PROBLEM  sfmod.json: bump.number [1000, 100, 1] can't hold 0.10.0: 10 times 100 reaches 1000", o);
        Assert.Contains("MyQuestScript.psc:2: String Property ModVersion = \"0.10.0\"", o);
        Assert.DoesNotContain("VersionNumber = 0 ", o);   // no wrong number in the list
        Assert.Equal(0, Bump(out o, root, "0.9.0"));
        Assert.Contains("  number: 807 to 900", o);
    }

    [Theory]
    [InlineData("1.0.0")]
    [InlineData("0.11.0")]   // the new version doesn't fit either: one PROBLEM, not two
    public void ANumberThatCantHoldTheVersionNowIsTheProblemNamed(string to)
    {
        using var t = new TempDir();
        t.File("sfmod.json", Project("\"number\": [1000, 100, 1], \"places\": { \"a.psc\": [\"VersionNumber = {number}\"] }", "0.10.0"));
        t.File("a.psc", "Int Property VersionNumber = 1000 Auto Const\n");
        var before = Snapshot(t.Path);
        Assert.Equal(1, Bump(out var o, t.Path, to, "--write"));
        AssertUnchanged(t.Path, before);
        Assert.Contains("PROBLEM  sfmod.json: bump.number [1000, 100, 1] can't hold 0.10.0: 10 times 100 reaches 1000", o);
        Assert.DoesNotContain("  number: ", o);
        Assert.DoesNotContain("(number ", o);   // never "write 0 there"
        Assert.Contains("RESULT: NOT BUMPED (1 problem; nothing written)", o);
    }

    [Fact]
    public void APlacesOwnTextMayGoOnWithTheVersion()
    {
        using var t = new TempDir();
        var root = MakeMod(t, Project("\"places\": { \"Builder/Program.cs\": [\"AssemblyVersion(\\\"{version}.0\\\")\"] }"));
        t.File("Builder/Program.cs", "[assembly: AssemblyVersion(\"0.8.7.0\")]\n[assembly: AssemblyFileVersion(\"0.8.7.0\")]\n// 0.8.7.1 and 0.8.7.01 are other versions\n");
        Assert.Equal(0, Bump(out var o, root, "0.8.8", "--write"));
        Assert.Equal("[assembly: AssemblyVersion(\"0.8.8.0\")]\n[assembly: AssemblyFileVersion(\"0.8.7.0\")]\n// 0.8.7.1 and 0.8.7.01 are other versions\n", Read(root, "Builder/Program.cs"));
        // the old version written with a last .0 is listed too
        Assert.Equal(P("Builder", "Program.cs") + ":2: [assembly: AssemblyFileVersion(\"0.8.7.0\")]",
            Assert.Single(o.Split('\n'), l => l.StartsWith("left     Builder"))["left     ".Length..].TrimEnd());
    }

    [Fact]
    public void ADigitOfThePlacesOwnMayStandBesideTheNumber()
    {
        using var t = new TempDir();
        t.File("sfmod.json", Project("\"number\": [1000, 100, 1], \"places\": { \"a.psc\": [\"BuildId = 0{number}\", \"{number} is the build\"] }"));
        t.File("a.psc", "Int Property BuildId = 0807 Auto Const\n; 807 is the build, 1807 is the build of another mod\n");
        Assert.Equal(0, Bump(out _, t.Path, "0.8.8", "--write"));
        Assert.Equal("Int Property BuildId = 0808 Auto Const\n; 808 is the build, 1807 is the build of another mod\n", Read(t.Path, "a.psc"));
    }

    [Fact]
    public void AFiledKitIsNotSearched()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        t.File("uploads/2026-12-01/MANIFEST.txt", "# MyMod-0.8.7.zip, upload kit for nexus, made by sf-mod-build 0.12.0\n");
        t.File("uploads/2026-12-01/page.md", "Version 0.8.7\n");
        t.File("other/MANIFEST.txt", "a list of my own for 0.8.7\n");
        Assert.Equal(0, Bump(out var o, root, "0.8.8"));
        Assert.DoesNotContain("uploads", o);
        Assert.Contains("left     " + P("other", "MANIFEST.txt") + ":1", o);
    }

    [Fact]
    public void AManifestThatCannotBeReadIsAWarning()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        t.File("other/MANIFEST.txt", "a list of my own\n");
        using var held = new FileStream(P(t.Path, "other", "MANIFEST.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal(0, Bump(out var o, root, "0.8.8"));
        Assert.Contains(P("other", "MANIFEST.txt") + " couldn't be read; not searched", o);
    }

    [Fact]
    public void APlaceThatEndsAtTheVersionDoesntTakeALongerOne()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        t.File("README.md", "Version: 0.8.7.0\n");
        Assert.Equal(1, Bump(out var o, root, "0.8.8"));
        Assert.Contains("doesn't have 0.8.7: line 1 has Version: 0.8.7.0.", o);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("utf16")]
    public void ANamedFileThatIsMissingOrNotUtf8StopsIt(string? how)
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        if (how == null) File.Delete(Path.Combine(root, "README.md"));
        else File.WriteAllText(Path.Combine(root, "README.md"), "Version: 0.8.7\n", Encoding.Unicode);
        var before = Snapshot(root);
        Assert.Equal(1, Bump(out var o, root, "0.8.8", "--write"));
        AssertUnchanged(root, before);
        Assert.Contains(how == null ? "PROBLEM  README.md (in bump.places) isn't there" : "PROBLEM  README.md isn't UTF-8 text", o);
    }

    [Fact]
    public void AFailedWritePutsTheOtherFilesBack()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        t.File("testplan/logrules.json.sfmb-bump.tmp/keep.txt");   // a folder where the last file's temporary copy goes
        var before = Snapshot(root);
        Assert.Equal(2, Bump(out var o, root, "0.8.8", "--write"));
        AssertUnchanged(root, before);
        Assert.Contains("logrules.json couldn't be written:", o);
        Assert.Contains("No file was changed.", o);
    }

    [Fact]
    public void WithoutABumpSectionItChangesSfmodJsonAndSaysHowToNameTheRest()
    {
        using var t = new TempDir();
        var root = MakeMod(t, Project(""));
        Assert.Equal(0, Bump(out var o, root, "0.8.8", "--write"));
        Assert.Contains("\"version\": \"0.8.8\"", Read(root, "sfmod.json"));
        Assert.Contains("Version: 0.8.7", Read(root, "README.md"));
        Assert.Contains("left     README.md:3: Version: 0.8.7", o);
        Assert.Contains($"left     {P("testplan", "logrules.json")}:3: \"re\": \"MYM: starting 0\\\\.8\\\\.7\\\\b\",", o);
        Assert.Contains("note     to have bump change some of the lines left", o);
        Assert.Contains("changed 1 line in 1 file; 6 lines left", o);
    }

    [Fact]
    public void SfmodJsonCanNameAPlaceInItself()
    {
        using var t = new TempDir();
        t.File("sfmod.json", Project("\"places\": { \"sfmod.json\": [\"\\\"version\\\": \\\"{version}\\\"\", \"since {version}\"] }").Replace("{ // ", "{") + "// since 0.8.7\n");
        Assert.Equal(0, Bump(out var o, t.Path, "0.9", "--write"));
        Assert.Contains("\"version\": \"0.9\"", Read(t.Path, "sfmod.json"));
        Assert.EndsWith("// since 0.9\n", Read(t.Path, "sfmod.json"));
        Assert.Contains("changed 2 lines in 1 file; 0 lines left", o);
    }

    [Fact]
    public void ALowerVersionIsAWarning()
    {
        using var t = new TempDir();
        Assert.Equal(0, Bump(out var o, MakeMod(t), "0.8.6"));
        Assert.Contains("WARNING  0.8.6 is lower than 0.8.7, the version now", o);
        Assert.Equal(0, Bump(out o, t.Path, "0.8.10"));
        Assert.DoesNotContain("WARNING", o);
    }

    [Fact]
    public void WhatItCannotRunOnIsExit2()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        var before = Snapshot(root);
        Assert.Equal(2, RunApp(out var o, "bump"));
        Assert.Contains("say the new version first", o);
        Assert.Equal(2, RunApp(out o, "bump", root, "0.8.8"));
        Assert.Contains("The new version comes first", o);
        Assert.Equal(2, Bump(out o, root, "0.8.7", "--write"));
        Assert.Contains("already has version 0.8.7", o);
        Assert.Equal(2, Bump(out o, P(root, "Scripts"), "0.8.8"));
        Assert.Contains("there is no sfmod.json", o);
        AssertUnchanged(root, before);
    }

    [Theory]
    [InlineData("\"places\": { \"README.md\": [\"Version\"] }", "bump.places[\"README.md\"]: \"Version\" has no {version} or {number}.")]
    [InlineData("\"places\": { \"README.md\": [\"v{number}\"] }", "has {number}, but bump.number isn't given.")]
    [InlineData("\"places\": { \"README.md\": [] }", "it has no text to look for.")]
    [InlineData("\"places\": { \"README.md\": \"Version: {version}\" }", "it is a string, not a list.")]
    [InlineData("\"places\": { \"../README.md\": [\"{version}\"] }", "isn't inside the mod's folder")]
    [InlineData("\"places\": { \"README.md\": [\"{version}\"], \"./README.md\": [\"{version}\"] }", "the file is given twice.")]
    [InlineData("\"places\": [\"README.md\"]", "bump.places: it is a list, not an object.")]
    [InlineData("\"number\": [100, 100, 1]", "bump.number: it isn't a list of one to four whole numbers")]
    [InlineData("\"place\": {}", "did you mean \"places\"?")]
    public void AWrongBumpSectionIsAProblemInValidateToo(string bump, string says)
    {
        using var t = new TempDir();
        t.File("sfmod.json", Project(bump));
        Assert.Equal(2, RunApp(out var o, "validate", t.Path));
        Assert.Contains(says, o);
        Assert.Equal(2, Bump(out o, t.Path, "0.8.8", "--write"));
        Assert.Contains("RESULT: CANNOT BUMP", o);
    }

    /// <summary>1.0 to 1.0.0: a line that was just changed holds the new version, so it isn't a line left.</summary>
    [Theory]
    [InlineData("1.0", "1.0.0")]
    [InlineData("1.0", "1.0.0.0")]
    [InlineData("0.1.0", "0.1.0.0")]
    public void ALineWithTheNewVersionIsNotLeft(string from, string to)
    {
        using var t = new TempDir();
        t.File("sfmod.json", Project("\"places\": { \"README.md\": [\"Version: {version}\"] }", from));
        t.File("README.md", $"Version: {from}\nNew in {from}: a door.\n");
        Assert.Equal(0, Bump(out var o, t.Path, to, "--write"));
        Assert.Contains($"changed  README.md:1: Version: {to}", o);
        Assert.Equal($"left     README.md:2: New in {from}: a door.", Assert.Single(o.Split('\n'), l => l.StartsWith("left")).TrimEnd('\r'));
        Assert.Contains("changed 2 lines in 2 files; 1 line left", o);
    }

    [Fact]
    public void ASavedReportOrLogIsNotSearched()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        var log = Path.Combine(root, "old-log.txt");
        Assert.Equal(0, Bump(out var first, root, "0.8.8", "--log", log));
        t.File("plan.txt", first);
        Assert.Equal(0, Bump(out var o, root, "0.8.8"));
        Assert.Equal(first, o);
        // rename doesn't take it for the mod's text either
        t.File("plan2.txt", first + "MYM:Alpha\n");
        Assert.Equal(0, RunApp(out o, "rename", root, "--namespace", "MYM=MYN"));
        Assert.DoesNotContain("plan2.txt", o);
    }

    /// <summary>A file whose first line only starts like the report ("bump: patch") is the mod's own.</summary>
    [Fact]
    public void AFileThatOnlyStartsLikeAReportIsSearched()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        t.File("release.yml", "bump: patch\nlast: 0.8.7\nscript: MYM:Alpha\n");
        Assert.Equal(0, Bump(out var o, root, "0.8.8"));
        Assert.Contains("left     release.yml:2: last: 0.8.7", o);
        Assert.Equal(0, RunApp(out o, "rename", root, "--namespace", "MYM=MYN", "--write"));
        Assert.Contains("script: MYN:Alpha", Read(root, "release.yml"));
    }

    [Theory]
    [InlineData("VERSION")]
    [InlineData("docs/page.html")]
    [InlineData("docs/page.htm")]
    [InlineData("docs/style.css")]
    [InlineData("docs/page.js")]
    [InlineData("page.bbcode")]
    public void WebPagesAndFilesWithNoExtensionAreSearched(string file)
    {
        using var t = new TempDir();
        t.File("sfmod.json", Project(""));
        t.File(file, "Version 0.8.7\n");
        Assert.Equal(0, Bump(out var o, t.Path, "0.8.8"));
        Assert.Contains($"left     {P(file.Split('/'))}:1: Version 0.8.7", o);
        Assert.Contains("; 1 line left.", o);
    }

    /// <summary>The help and the README name every file type bump searches, so a file it skips is no surprise.</summary>
    [Fact]
    public void TheHelpNamesEveryFileTypeItSearches()
    {
        Assert.Equal(0, RunApp(out var o, "bump", "--help"));
        foreach (var ext in SfModBuild.Bump.SearchedExtensions.Where(e => e.Length > 0))
            Assert.Matches(System.Text.RegularExpressions.Regex.Escape(ext) + @"[ ,\r\n]", o);
        Assert.Contains("files with no extension", o);
    }

    /// <summary>A place that ends right after the version ("version {version}." at the end of a sentence) isn't the
    /// front of a longer version: 1.2 isn't in 1.2.5.</summary>
    [Theory]
    [InlineData("version {version}.", "This is version 1.2.5. Enjoy.", "has version 1.2.5.")]
    [InlineData("version {version}.", "This is version 1.2.5.", "has version 1.2.5.")]
    [InlineData("(\\\"{version}.0\\\"", "(\"1.2.5.0\")", "has (\"1.2.5.0\"")]
    [InlineData("v{version}.0", "v1.2.0.5", "isn't in the file")]
    [InlineData("v{version}.0", "v1.2.01", "isn't in the file")]
    [InlineData("v{version}\\\\.", "v1\\.2\\.5", "isn't in the file")]
    [InlineData("0.{version}", "Works since 10.1.2", "isn't in the file")]
    [InlineData("0.{version}", "Works since 3.0.1.2", "isn't in the file")]
    public void APlaceIsNotTheFrontOfALongerVersion(string place, string text, string says)
    {
        using var t = new TempDir();
        t.File("sfmod.json", Project($"\"places\": {{ \"README.md\": [\"{place}\"] }}", "1.2"));
        t.File("README.md", text + "\n");
        var before = Snapshot(t.Path);
        Assert.Equal(1, Bump(out var o, t.Path, "1.3", "--write"));
        AssertUnchanged(t.Path, before);
        Assert.Contains("PROBLEM  README.md: ", o);
        Assert.Contains(says, o);
    }

    [Theory]
    [InlineData("version {version}.", "This is version 1.2. 5 doors.", "This is version 1.3. 5 doors.")]
    [InlineData("version {version}.", "Not version 1.2.5. This is version 1.2.", "Not version 1.2.5. This is version 1.3.")]
    [InlineData("v{version}.0", "v1.2.0.", "v1.3.0.")]
    [InlineData("{version}, part 2", "1.2, part 2.5", "1.3, part 2.5")]
    [InlineData("0.{version}", "Not 10.1.2 but 0.1.2", "Not 10.1.2 but 0.1.3")]
    [InlineData("part 2: {version}", "part 2: 1.2", "part 2: 1.3")]
    public void APlaceThatEndsInADotOrADigitIsStillFound(string place, string text, string after)
    {
        using var t = new TempDir();
        t.File("sfmod.json", Project($"\"places\": {{ \"README.md\": [\"{place}\"] }}", "1.2"));
        t.File("README.md", text + "\n");
        Assert.True(Bump(out var o, t.Path, "1.3", "--write") == 0, o);
        Assert.Equal(after + "\n", Read(t.Path, "README.md"));
    }

    /// <summary>A shell script stays one that can be run: Windows has no such mark, so the Linux run covers it.</summary>
    [Fact]
    public void AChangedFileKeepsItsUnixPermissions()
    {
        if (OperatingSystem.IsWindows()) return;
        using var t = new TempDir();
        t.File("sfmod.json", Project("\"places\": { \"release.sh\": [\"VERSION={version}\"] }", "1.2"));
        var script = t.File("release.sh", "VERSION=1.2\n");
        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute;
        File.SetUnixFileMode(script, mode);
        Assert.True(Bump(out var o, t.Path, "1.3", "--write") == 0, o);
        Assert.Equal("VERSION=1.3\n", Read(t.Path, "release.sh"));
        Assert.Equal(mode, File.GetUnixFileMode(script));
    }

    /// <summary>A place behind a link is outside the mod's folder: a PROBLEM names the link, and nothing is written.</summary>
    [Fact]
    public void APlaceBehindALinkIsAProblem()
    {
        using var t = new TempDir();
        t.File("game/Alpha.psc", "ModVersion = 1.2\n");
        t.File("mod/sfmod.json", Project("\"places\": { \"Scripts/MYM/Alpha.psc\": [\"= {version}\"] }", "1.2"));
        t.File("mod/Scripts/keep.txt", "");
        AssetsTests.Link(P(t.Path, "mod", "Scripts", "MYM"), P(t.Path, "game"));
        Assert.Equal(1, Bump(out var o, P(t.Path, "mod"), "1.3", "--write"));
        Assert.Contains($"PROBLEM  {P("Scripts", "MYM", "Alpha.psc")} goes through ", o);
        Assert.Contains("which is a link or junction to ", o);
        Assert.Equal("ModVersion = 1.2\n", Read(t.Path, "game/Alpha.psc"));
        Assert.Contains("\"version\": \"1.2\"", Read(t.Path, "mod/sfmod.json"));
    }

    [Fact]
    public void APlaceThatIsALinkIsAProblem()
    {
        using var t = new TempDir();
        t.File("shared.md", "Version: 1.2\n");
        t.File("mod/sfmod.json", Project("\"places\": { \"README.md\": [\"Version: {version}\"] }", "1.2"));
        var link = P(t.Path, "mod", "README.md");
        try { File.CreateSymbolicLink(link, P(t.Path, "shared.md")); }
        catch (IOException) when (OperatingSystem.IsWindows()) { return; }   // Windows makes a file link only for an admin or in Developer Mode; the Linux run covers it
        Assert.Equal(1, Bump(out var o, P(t.Path, "mod"), "1.3", "--write"));
        Assert.Contains("PROBLEM  README.md is a link to ", o);
        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.Equal("Version: 1.2\n", Read(t.Path, "shared.md"));
    }

    /// <summary>The search for the old version skips folders such as .github and unknown file types, but a file bump
    /// edits is looked through wherever it is.</summary>
    [Fact]
    public void AnOldVersionLeftInAnEditedFileIsListedWhateverItsFolderAndType()
    {
        using var t = new TempDir();
        t.File("sfmod.json", Project("\"places\": { \".github/workflows/release.yml\": [\"VERSION: {version}\"], \"tools/setup.cfg\": [\"version = {version}\"], \"README.md\": [\"Version: {version}\"] }"));
        t.File(".github/workflows/release.yml", "VERSION: 0.8.7\nZIP: MyMod-0.8.7.zip\n");
        t.File(".github/workflows/other.yml", "ZIP: MyMod-0.8.7.zip\n");   // not edited, so not searched
        t.File("tools/setup.cfg", "version = 0.8.7\nzip = MyMod-0.8.7.zip\n");
        t.File("README.md", "Version: 0.8.7\nGet MyMod-0.8.7.zip.\n");
        t.File("dist-unfinished.txt", "MyMod notes 0.8.7.txt\n");   // a failed step's mark, never edited by hand
        Assert.Equal(0, Bump(out var o, t.Path, "0.8.8"));
        Assert.Equal(new[] { $"left     {P(".github", "workflows", "release.yml")}:2: ZIP: MyMod-0.8.7.zip", "left     README.md:2: Get MyMod-0.8.7.zip.", $"left     {P("tools", "setup.cfg")}:2: zip = MyMod-0.8.7.zip" },
            o.Split('\n').Select(l => l.TrimEnd()).Where(l => l.StartsWith("left")).Order(StringComparer.Ordinal));
        Assert.Contains("would change 4 lines in 4 files; 3 lines left", o);
    }

    [Fact]
    public void AChangedLongLineIsShownWhereItChanged()
    {
        using var t = new TempDir();
        t.File("sfmod.json", Project("\"places\": { \"README.md\": [\"Version: {version}\", \"since {version}\"] }"));
        var words = string.Concat(Enumerable.Repeat("word ", 60));
        t.File("README.md", $"# My Mod\r\n{words}Version: 0.8.7 {words}\r\nIt works since 0.8.7\r\n");
        Assert.Equal(0, Bump(out var o, t.Path, "0.8.8"));
        var line = Assert.Single(o.Split('\n'), l => l.StartsWith("changed  README.md:2:"));
        Assert.Contains("Version: 0.8.8 word", line);
        Assert.StartsWith("changed  README.md:2: ...", line);
        Assert.Contains("changed  README.md:3: It works since 0.8.8", o);
    }
}
