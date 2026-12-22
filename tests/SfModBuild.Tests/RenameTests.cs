using System.Text;
using Xunit;

namespace SfModBuild.Tests;

/// <summary>0.9.0: sf-mod-build rename renames a made-up mod's EditorID prefix (MyMod_ to BejMM_), its script
/// namespace and its ids.lock.json keys, keeps the names bej-exceptions.txt and --keep list, and writes only with --write.</summary>
public class RenameTests
{
    static int RunApp(out string output, params string[] args)
    {
        var sw = new StringWriter();
        var code = App.Run(args, new FakeHostEnv(), sw);
        output = sw.ToString();
        return code;
    }

    const string BuilderCs =
        "var q = Quests.New(mod, \"MyMod_Quest\");\n" +
        "Obj(\"MyMod_Option_Debug\", opt.FormKey);\n" +
        "var work = Environment.GetEnvironmentVariable(\"MyMod_WORK\");\n" +
        "var other = \"OtherAuthor_Thing\";\n" +
        "copy.EditorID = \"MyMod_\" + r.EditorID;\n" +
        "var script = \"MyMod:MainScript\";\n" +
        "var inherited = \"MyMod_FromGalleria\";\n" +
        "var done = \"BejMM_Older\";\n";

    /// <summary>A made-up mod's project folder: builder, lock file, script, project file, exceptions, notes, a built
    /// plugin, a list with a byte order mark and CRLF line ends, and a bin folder the rename must leave alone.</summary>
    static string MakeMod(TempDir t)
    {
        t.File("Builder/Program.cs", BuilderCs);
        t.File("ids.lock.json", "{\n  \"MyMod_Quest\": \"800\",\n  \"MyMod_Option_Debug\": \"801\",\n  \"MyMod_FromGalleria\": \"802\"\n}\n");
        t.File("Scripts/Source/MyMod/MainScript.psc",
            "ScriptName MyMod:MainScript Extends Quest\nGameplayOption Property MyMod_Option_Debug Auto Const Mandatory\n");
        t.File("sfmod.json", "{ \"plugin\": \"MyMod.esm\", \"scripts\": { \"source\": \"Scripts/Source\", \"files\": [\"MyMod/MainScript\"] } }\n");
        t.File("bej-exceptions.txt", "# inherited from another author\nMyMod_FromGalleria\n");
        t.File("NOTES.md", "0.1.0 added MyMod_Quest.\n");
        File.WriteAllBytes(Path.Combine(t.Path, "MyMod.esm"), Encoding.ASCII.GetBytes("TES4\0\0\0\0EDID MyMod_Quest\0"));
        File.WriteAllBytes(Path.Combine(t.Path, "lists.tsv"), new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("name\tworld\r\nMyMod_Cave\tCaveWorld\r\n")).ToArray());
        t.File("Builder/bin/Debug/Generated.cs", "\"MyMod_Quest\"");
        return t.Path;
    }

    static Dictionary<string, byte[]> Snapshot(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(root, f), File.ReadAllBytes);

    static string Read(string root, string rel) => File.ReadAllText(Path.Combine(root, rel));

    [Fact]
    public void DryRunListsTheChangesAndWritesNothing()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        var before = Snapshot(root);
        var code = RunApp(out var o, "rename", root, "--from", "MyMod_", "--to", "BejMM_", "--namespace", "MyMod=BejMM", "--keep", "MyMod_WORK");
        Assert.Equal(0, code);
        Assert.Contains("dry run", o);
        Assert.Contains("changed  ids.lock.json", o);
        Assert.Contains("folder   " + Path.Combine("Scripts", "Source", "MyMod"), o);
        Assert.Contains("RESULT: OK, dry run: would rename", o);
        var after = Snapshot(root);
        Assert.Equal(before.Keys.OrderBy(k => k), after.Keys.OrderBy(k => k));
        foreach (var (k, v) in before) Assert.Equal(v, after[k]);
    }

    [Fact]
    public void AFiledKitStaysAsItWentUp()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        t.File("uploads/2026-12-01/MANIFEST.txt", "# MyMod-0.1.0.zip, upload kit for nexus, made by sf-mod-build 0.12.0\n");
        t.File("uploads/2026-12-01/texts/page.txt", "The door is MyMod_Quest.\n");
        t.File("uploads/page.txt", "The door is MyMod_Quest.\n");
        Assert.True(RunApp(out var o, "rename", root, "--from", "MyMod_", "--to", "BejMM_", "--write") == 0, o);
        Assert.Equal("The door is MyMod_Quest.\n", Read(root, "uploads/2026-12-01/texts/page.txt"));
        Assert.Equal("The door is BejMM_Quest.\n", Read(root, "uploads/page.txt"));
    }

    [Fact]
    public void WriteRenamesNamesLockKeysAndNamespaceAndKeepsTheExceptions()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        var notes = File.ReadAllBytes(Path.Combine(root, "NOTES.md"));
        var esm = File.ReadAllBytes(Path.Combine(root, "MyMod.esm"));
        var code = RunApp(out var o, "rename", root, "--from", "MyMod_", "--to", "BejMM_", "--namespace", "MyMod=BejMM", "--keep", "MyMod_WORK", "--write");
        Assert.Equal(0, code);
        Assert.Contains("RESULT: OK, renamed", o);

        var cs = Read(root, "Builder/Program.cs");
        Assert.Contains("\"BejMM_Quest\"", cs);
        Assert.Contains("\"BejMM_Option_Debug\"", cs);
        Assert.Contains("\"MyMod_WORK\"", cs);              // --keep
        Assert.Contains("\"MyMod_FromGalleria\"", cs);      // bej-exceptions.txt
        Assert.Contains("\"OtherAuthor_Thing\"", cs);
        Assert.Contains("\"BejMM_\" + r.EditorID", cs);     // a name made in code
        Assert.Contains("in code  " + Path.Combine("Builder", "Program.cs") + ":5: MyMod_ alone, a name made in code; renamed to BejMM_", o);
        Assert.Contains("\"BejMM:MainScript\"", cs);        // namespace
        Assert.Contains("\"BejMM_Older\"", cs);
        Assert.DoesNotContain("BejBejMM", cs);

        var lockText = Read(root, "ids.lock.json");
        Assert.Contains("\"BejMM_Quest\": \"800\"", lockText);
        Assert.Contains("\"BejMM_Option_Debug\": \"801\"", lockText);
        Assert.Contains("\"MyMod_FromGalleria\": \"802\"", lockText);
        Assert.Contains("lock keys: 2 renamed, 1 kept", o);

        Assert.False(Directory.Exists(Path.Combine(root, "Scripts", "Source", "MyMod")));
        var psc = Read(root, "Scripts/Source/BejMM/MainScript.psc");
        Assert.Contains("ScriptName BejMM:MainScript", psc);
        Assert.Contains("Property BejMM_Option_Debug", psc);
        Assert.Contains("\"BejMM/MainScript\"", Read(root, "sfmod.json"));

        Assert.Equal("MyMod_FromGalleria", Read(root, "bej-exceptions.txt").Split('\n')[1]);
        Assert.Equal(notes, File.ReadAllBytes(Path.Combine(root, "NOTES.md")));
        Assert.Contains("docs     NOTES.md: 1 mention", o);
        Assert.Equal(esm, File.ReadAllBytes(Path.Combine(root, "MyMod.esm")));
        Assert.Contains("built    MyMod.esm still holds MyMod_ names", o);
        Assert.Equal("\"MyMod_Quest\"", Read(root, "Builder/bin/Debug/Generated.cs"));
    }

    /// <summary>The starter project names its script namespace folder as a whole string: `"namespaces": ["MYM"]` in
    /// sfmod.json (and a part's), and `Path.Combine(scriptDir, "MYM", ...)` in its builder. sfmod.json's lists follow
    /// the folder; since code review round 8 (0.9.0) the builder's is listed with its line for a hand edit.</summary>
    [Fact]
    public void TheNamespaceAsAWholeStringFollowsInSfmodJsonAndIsListedElsewhere()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\n");
        t.File("sfmod.json",
            "{ \"plugin\": \"MyMod.esm\", \"scripts\": { \"source\": \"Scripts/Source\", \"namespaces\": [\"MyMod\"] },\n" +
            "  \"parts\": [ { \"plugin\": \"MyMod-Extra.esm\", \"scripts\": { \"namespaces\": [ \"MyModX\", \"MyMod\" ] } } ] }\n");
        t.File("Builder/Program.cs", "var mod = \"MyMod.esm\";\nvar file = Path.Combine(scriptDir, \"MyMod\", \"MainScript.psc\");\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--namespace", "MyMod=BejMM", "--write"));
        var project = Read(t.Path, "sfmod.json");
        Assert.Contains("\"namespaces\": [\"BejMM\"]", project);
        Assert.Contains("[ \"MyModX\", \"BejMM\" ]", project);
        Assert.Contains("\"plugin\": \"MyMod.esm\"", project);
        Assert.Equal("var mod = \"MyMod.esm\";\nvar file = Path.Combine(scriptDir, \"MyMod\", \"MainScript.psc\");\n", Read(t.Path, "Builder/Program.cs"));
        Assert.True(File.Exists(Path.Combine(t.Path, "Scripts", "Source", "BejMM", "MainScript.psc")));
        Assert.Contains("changed  sfmod.json: 2 namespace references", o);
        Assert.Contains("in code  " + Path.Combine("Builder", "Program.cs") + ":2: \"MyMod\" as a whole string, not renamed. If it names the script folder (Path.Combine(scripts, \"MyMod\", ...)), change it to \"BejMM\" by hand", o);
        Assert.DoesNotContain("in code  sfmod.json", o);
    }

    /// <summary>Code review round 1 (0.9.0): in sfmod.json only the namespaces lists name the folder; the mod's own
    /// "name" that happens to be the same word stays (it names the zip and the older builds check.movedRefs finds).</summary>
    [Fact]
    public void InTheProjectFileOnlyTheNamespacesListsAreRenamed()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\n");
        t.File("sfmod.json", "{ \"name\": \"MyMod\", \"plugin\": \"MyMod.esm\", \"scripts\": { \"source\": \"Scripts/Source\", \"namespaces\": [\"MyMod\"] } }\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--namespace", "MyMod=BejMM", "--write"));
        Assert.Equal("{ \"name\": \"MyMod\", \"plugin\": \"MyMod.esm\", \"scripts\": { \"source\": \"Scripts/Source\", \"namespaces\": [\"BejMM\"] } }\n", Read(t.Path, "sfmod.json"));
        Assert.Contains("changed  sfmod.json: 1 namespace reference", o);
    }

    /// <summary>Code review round 1 (0.9.0): OLD/ and OLD\ outside a script may be an asset folder (Materials\OLD\x.mat)
    /// that the rename doesn't move, so each one is listed with its line.</summary>
    [Fact]
    public void ANamespacePathOutsideAScriptIsListedWithItsLine()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\n");
        t.File("Builder/Program.cs", "var s = \"MyMod:MainScript\";\nvar mat = \"Materials\\\\MyMod\\\\Hull.mat\";\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--namespace", "MyMod=BejMM"));
        Assert.Contains("in code  " + Path.Combine("Builder", "Program.cs") + ":2: MyMod\\ in a path, not renamed (only the script folders move). If it points into one, change it to BejMM\\ by hand", o);
        Assert.DoesNotContain("Program.cs:1:", o);
        Assert.DoesNotContain("in code  " + Path.Combine("Scripts", "Source", "MyMod", "MainScript.psc"), o);
    }

    /// <summary>Code review round 8 (0.9.0): a path in a script ("Interface\\MyMod\\Menu") may point into an asset
    /// folder named like the namespace, which doesn't move, so it is listed and left like one anywhere else; the
    /// script's own name follows.</summary>
    [Fact]
    public void ANamespacePathInAScriptIsListedAndLeft()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\nString Property Menu = \"Interface\\\\MyMod\\\\Menu\" Auto Const\n");
        t.File("Assets/Interface/MyMod/Menu.swf", "x");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--namespace", "MyMod=BejMM", "--write"));
        Assert.Equal("ScriptName BejMM:MainScript Extends Quest\nString Property Menu = \"Interface\\\\MyMod\\\\Menu\" Auto Const\n", Read(t.Path, "Scripts/Source/BejMM/MainScript.psc"));
        Assert.Contains("in code  " + Path.Combine("Scripts", "Source", "MyMod", "MainScript.psc") + ":2: MyMod\\ in a path, not renamed (only the script folders move). If it points into one, change it to BejMM\\ by hand", o);
    }

    /// <summary>Code review round 1 (0.9.0): a namespace with sub-namespaces (OLD:Quests:Foo in OLD\Quests\Foo.psc)
    /// keeps its scripts one folder down, and its folder must move too; a project folder that only happens to be
    /// named OLD stays.</summary>
    [Fact]
    public void ANamespaceFolderWithOnlySubNamespacesMoves()
    {
        using var t = new TempDir();
        t.File("MyMod/Scripts/Source/MyMod/Quests/Foo.psc", "ScriptName MyMod:Quests:Foo Extends Quest\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--namespace", "MyMod=BejMM", "--write"));
        Assert.Contains("ScriptName BejMM:Quests:Foo", Read(t.Path, "MyMod/Scripts/Source/BejMM/Quests/Foo.psc"));
        Assert.True(Directory.Exists(Path.Combine(t.Path, "MyMod")));
    }

    /// <summary>Code review round 1 (0.9.0): a script named with the prefix (ScriptName MyMod_QuestScript) must keep
    /// its file name equal to its script name, so the .psc file is renamed too.</summary>
    [Fact]
    public void AScriptNamedWithThePrefixHasItsFileRenamed()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod_QuestScript.psc", "ScriptName MyMod_QuestScript Extends Quest\n");
        t.File("Builder/Program.cs", "AttachScript(q, \"MyMod_QuestScript\");\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.False(File.Exists(Path.Combine(t.Path, "Scripts", "Source", "MyMod_QuestScript.psc")));
        Assert.Contains("ScriptName BejMM_QuestScript", Read(t.Path, "Scripts/Source/BejMM_QuestScript.psc"));
        Assert.Contains("file     " + Path.Combine("Scripts", "Source", "MyMod_QuestScript.psc") + " -> " + Path.Combine("Scripts", "Source", "BejMM_QuestScript.psc"), o);
    }

    /// <summary>Code review round 1 (0.9.0): a plugin's file name that starts with the prefix stays (players' load
    /// orders name it), with a WARNING.</summary>
    [Fact]
    public void APluginFileNameIsKeptWithAWarning()
    {
        using var t = new TempDir();
        t.File("sfmod.json", "{ \"plugin\": \"MyMod.esm\", \"parts\": [ { \"plugin\": \"MyMod_Patch.esm\" } ] }\n");
        t.File("Builder/Program.cs", "var q = \"MyMod_Quest\";\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Contains("\"MyMod_Patch.esm\"", Read(t.Path, "sfmod.json"));
        Assert.Contains("WARNING  sfmod.json:1: MyMod_Patch.esm is a plugin's file name, so it wasn't renamed", o);
        Assert.Contains("\"BejMM_Quest\"", Read(t.Path, "Builder/Program.cs"));
    }

    /// <summary>Code review round 2 (0.9.0): the plugin's name stays wherever it stands, not only before .esm: in its
    /// archive's name and in a builder's ModKey, so the plugin, its archive and sfmod.json still agree.</summary>
    [Fact]
    public void APluginNameIsKeptInItsArchiveAndModKeyToo()
    {
        using var t = new TempDir();
        t.File("sfmod.json", "{ \"plugin\": \"MyMod.esm\", \"parts\": [ { \"plugin\": \"MyMod_Patch.esm\" } ],\n  \"zip\": { \"archives\": [\"MyMod_Patch - Extra.ba2\"] } }\n");
        t.File("Builder/Program.cs", "var key = new ModKey(\"MyMod_Patch\", ModType.Master);\nvar q = \"MyMod_Quest\";\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Contains("\"MyMod_Patch - Extra.ba2\"", Read(t.Path, "sfmod.json"));
        Assert.Equal("var key = new ModKey(\"MyMod_Patch\", ModType.Master);\nvar q = \"BejMM_Quest\";\n", Read(t.Path, "Builder/Program.cs"));
        Assert.Contains("WARNING  sfmod.json:2: MyMod_Patch is in the name of the plugin MyMod_Patch.esm, so it wasn't renamed", o);
        Assert.Contains("WARNING  " + Path.Combine("Builder", "Program.cs") + ":1: MyMod_Patch is in the name of the plugin MyMod_Patch.esm", o);
    }

    /// <summary>Code review round 2 (0.9.0): only scripts are moved, so a project file or asset folder named with an old
    /// name stops the rename (its references would point at nothing), and a name in a path is listed with its line.</summary>
    [Fact]
    public void AFileOrFolderNamedWithAnOldNameStopsTheRename()
    {
        using var t = new TempDir();
        t.File("sfmod.json", "{ \"plugin\": \"MyMod.esm\", \"builder\": { \"project\": \"Builder/MyMod_Builder.csproj\" } }\n");
        t.File("Builder/MyMod_Builder.csproj", "<Project />");
        t.File("Data/Meshes/MyMod_Gun/Gun.nif", "made-up mesh");
        t.File("Builder/Program.cs", "var model = @\"MyMod_Gun\\Gun.nif\";\nvar q = \"MyMod_Quest\";\n");
        var before = Snapshot(t.Path);
        Assert.Equal(1, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Contains("PROBLEM  " + Path.Combine("Builder", "MyMod_Builder.csproj") + " has MyMod_Builder in its name, which the rename would change where the files name it, but only scripts are moved", o);
        Assert.Contains("PROBLEM  " + Path.Combine("Data", "Meshes", "MyMod_Gun") + " has MyMod_Gun in its name", o);
        foreach (var (k, v) in before) Assert.Equal(v, File.ReadAllBytes(Path.Combine(t.Path, k)));

        // kept, the rename goes on; a name in a path to a file outside the project is listed with its line
        Assert.Equal(0, RunApp(out o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--keep", "MyMod_Builder", "--keep", "MyMod_Gun"));
        t.File("Builder/Asset.cs", "var tex = \"Textures/MyMod_Hull.dds\";\n");
        Assert.Equal(0, RunApp(out o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--keep", "MyMod_Builder", "--keep", "MyMod_Gun"));
        Assert.Contains("in code  " + Path.Combine("Builder", "Asset.cs") + ":1: MyMod_Hull in a path, renamed to BejMM_Hull", o);
    }

    /// <summary>Code review round 7 (0.9.0): a file whose name has a renamed name before a dot
    /// (MyMod_Lines.dialogue.tsv, MyMod_Core.Builder.csproj) stops the rename too, since the files that name it change
    /// that part.</summary>
    [Fact]
    public void AFileWithAnOldNameBeforeADotStopsTheRename()
    {
        using var t = new TempDir();
        t.File("sfmod.json", "{ \"plugin\": \"MyMod.esm\", \"builder\": { \"project\": \"Builder/MyMod_Core.Builder.csproj\" } }\n");
        t.File("Builder/MyMod_Core.Builder.csproj", "<Project />");
        t.File("MyMod_Lines.dialogue.tsv", "line\ttext\n");
        t.File("Builder/Program.cs", "var lines = File.ReadAllText(\"MyMod_Lines.dialogue.tsv\");\nvar q = \"MyMod_Quest\";\n");
        var before = Snapshot(t.Path);
        Assert.Equal(1, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Contains("PROBLEM  " + Path.Combine("Builder", "MyMod_Core.Builder.csproj") + " has MyMod_Core in its name, which the rename would change where the files name it", o);
        Assert.Contains("PROBLEM  MyMod_Lines.dialogue.tsv has MyMod_Lines in its name", o);
        foreach (var (k, v) in before) Assert.Equal(v, File.ReadAllBytes(Path.Combine(t.Path, k)));
    }

    /// <summary>Code review round 7 (0.9.0): a namespace folder holding only sub-namespaces moves when its scripts were
    /// saved as UTF-8 with a byte order mark.</summary>
    [Fact]
    public void ASubNamespaceScriptWithAByteOrderMarkStillMovesItsFolder()
    {
        using var t = new TempDir();
        var psc = Path.Combine(t.Path, "Scripts", "Source", "MyMod", "Quests", "Foo.psc");
        Directory.CreateDirectory(Path.GetDirectoryName(psc)!);
        File.WriteAllBytes(psc, new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("ScriptName MyMod:Quests:Foo Extends Quest\n")).ToArray());
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--namespace", "MyMod=BejMM", "--write"));
        var moved = File.ReadAllBytes(Path.Combine(t.Path, "Scripts", "Source", "BejMM", "Quests", "Foo.psc"));
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("ScriptName BejMM:Quests:Foo Extends Quest\n")).ToArray(), moved);
        Assert.False(Directory.Exists(Path.Combine(t.Path, "Scripts", "Source", "MyMod")));
    }

    /// <summary>Code review round 2 (0.9.0): EditorIDs and Papyrus ignore case, so a new name that matches an existing
    /// one in another case is a clash too (a mod half moved to the new prefix may have both).</summary>
    [Fact]
    public void ANewNameThatExistsInAnotherCaseStopsTheRename()
    {
        using var t = new TempDir();
        t.File("Builder/Program.cs", "var a = \"BejMM_MAIN\";\nvar b = \"MyMod_Main\";\n");
        Assert.Equal(1, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Contains("PROBLEM  MyMod_Main would become BejMM_Main, a name the project already has", o);
    }

    /// <summary>Code review round 2 (0.9.0), narrowed in round 8: a path that ends in the namespace folder outside
    /// sfmod.json (a .ppj's Folder, a builder's "Scripts/Source/OLD") is listed with its line and left; a plugin
    /// named like the namespace isn't listed.</summary>
    [Fact]
    public void APathThatEndsInTheNamespaceFolderIsListedAndLeft()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\n");
        const string ppj = "<PapyrusProject><Folders><Folder>Scripts\\Source\\MyMod</Folder></Folders></PapyrusProject>\n";
        const string program = "var src = \"Scripts/Source/MyMod\";\nvar esm = \"dist/MyMod.esm\";\nvar ba2 = \"dist/MyMod - Main.ba2\";\n";
        t.File("MyMod.ppj", ppj);
        t.File("Builder/Program.cs", program);
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--namespace", "MyMod=BejMM", "--write"));
        Assert.Equal(ppj, Read(t.Path, "MyMod.ppj"));
        Assert.Equal(program, Read(t.Path, "Builder/Program.cs"));
        Assert.Contains("in code  MyMod.ppj:1: MyMod at the end of a path, not renamed (only the script folders move). If it points into one, change it to BejMM by hand", o);
        Assert.Contains("in code  " + Path.Combine("Builder", "Program.cs") + ":1: MyMod at the end of a path, not renamed", o);
        Assert.Contains("in code  " + Path.Combine("Builder", "Program.cs") + ":3: MyMod at the end of a path, not renamed", o);
        Assert.DoesNotContain("Program.cs:2:", o);
    }

    /// <summary>Code review round 5 (0.9.0), the same since round 8 with or without an asset folder named like the
    /// namespace: a path and a path-call string outside sfmod.json are listed and left; OLD:Script, sfmod.json and the
    /// script folder follow, and the asset folder stays.</summary>
    [Fact]
    public void WithAnAssetFolderNamedLikeTheNamespacePathsOutsideTheScriptsAreLeft()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\n");
        t.File("Assets/Materials/MyMod/Rock.mat", "{}\n");
        t.File("sfmod.json", "{ \"plugin\": \"MyMod.esm\", \"scripts\": { \"source\": \"Scripts/Source\", \"namespaces\": [\"MyMod\"], \"files\": [\"MyMod/MainScript\"] } }\n");
        const string rest = "var mat = @\"Materials\\MyMod\\Rock.mat\";\nvar f = Path.Combine(dir, \"MyMod\", \"Rock.mat\");\nvar end = \"Materials/MyMod\";\n";
        t.File("Builder/Program.cs", "var s = \"MyMod:MainScript\";\n" + rest);
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--namespace", "MyMod=BejMM", "--write"));
        Assert.Equal("var s = \"BejMM:MainScript\";\n" + rest, Read(t.Path, "Builder/Program.cs"));
        Assert.True(File.Exists(Path.Combine(t.Path, "Scripts", "Source", "BejMM", "MainScript.psc")));
        Assert.True(File.Exists(Path.Combine(t.Path, "Assets", "Materials", "MyMod", "Rock.mat")));
        Assert.Contains("\"namespaces\": [\"BejMM\"], \"files\": [\"BejMM/MainScript\"]", Read(t.Path, "sfmod.json"));
        var program = Path.Combine("Builder", "Program.cs");
        Assert.Contains($"in code  {program}:2: MyMod\\ in a path, not renamed (only the script folders move)", o);
        Assert.Contains($"in code  {program}:3: \"MyMod\" as a whole string, not renamed", o);
        Assert.Contains($"in code  {program}:4: MyMod at the end of a path, not renamed", o);
        Assert.DoesNotContain("in code  sfmod.json", o);
    }

    /// <summary>Code review round 6 (0.9.0): Papyrus and Windows ignore case, so a script folder spelled in another
    /// case than --namespace OLD (Scripts\Source\mymod holding MyMod:MainScript) moves with its scripts.</summary>
    [Fact]
    public void AScriptFolderInAnotherCaseMovesToo()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/mymod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--namespace", "MyMod=BejMM", "--write"));
        Assert.Contains("folder   " + Path.Combine("Scripts", "Source", "mymod") + " -> " + Path.Combine("Scripts", "Source", "BejMM"), o);
        Assert.Equal("ScriptName BejMM:MainScript Extends Quest\n", Read(t.Path, "Scripts/Source/BejMM/MainScript.psc"));
    }

    /// <summary>Code review round 6 (0.9.0): with --from the same word as the namespace (--from MyMod --namespace
    /// MyMod=BejMM), the namespace places (MyMod:Script, paths, sfmod.json's list) go to --namespace, and the script
    /// folder it moves isn't a PROBLEM; the plugin MyModMain.esm still keeps its name.</summary>
    [Fact]
    public void APrefixThatIsTheNamespaceWordRenamesBothInOneRun()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\nQuest Property MyModQuest Auto Const\n");
        t.File("sfmod.json", "{ \"plugin\": \"MyModMain.esm\", \"scripts\": { \"source\": \"Scripts/Source\", \"namespaces\": [\"MyMod\"], \"files\": [\"MyMod/MainScript\"] } }\n");
        t.File("Builder/Program.cs", "// MyMod builder\nvar q = Quests.New(mod, \"MyModQuest\");\nvar s = \"MyMod:MainScript\";\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod", "--to", "BejMM", "--namespace", "MyMod=BejMM", "--write"));
        Assert.DoesNotContain("PROBLEM", o);
        Assert.DoesNotContain("is in the name of the plugin", o);
        Assert.Equal("ScriptName BejMM:MainScript Extends Quest\nQuest Property BejMMQuest Auto Const\n", Read(t.Path, "Scripts/Source/BejMM/MainScript.psc"));
        Assert.Equal("{ \"plugin\": \"MyModMain.esm\", \"scripts\": { \"source\": \"Scripts/Source\", \"namespaces\": [\"BejMM\"], \"files\": [\"BejMM/MainScript\"] } }\n", Read(t.Path, "sfmod.json"));
        Assert.Equal("// BejMM builder\nvar q = Quests.New(mod, \"BejMMQuest\");\nvar s = \"BejMM:MainScript\";\n", Read(t.Path, "Builder/Program.cs"));
    }

    /// <summary>Code review round 6 (0.9.0): a namespace that --from also matches (MyMod_Scripts with --from MyMod_) is
    /// --namespace's too, so both rename in one run (round 5 had it as a Known limit).</summary>
    [Fact]
    public void ANamespaceThatTheOldPrefixMatchesRenamesInOneRun()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod_Scripts/MainScript.psc", "ScriptName MyMod_Scripts:MainScript Extends Quest\nQuest Property MyMod_Quest Auto Const\n");
        t.File("Builder/Program.cs", "var q = Quests.New(mod, \"MyMod_Quest\");\nvar s = \"MyMod_Scripts:MainScript\";\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--namespace", "MyMod_Scripts=BejMM_Scripts", "--write"));
        Assert.DoesNotContain("PROBLEM", o);
        Assert.Equal("ScriptName BejMM_Scripts:MainScript Extends Quest\nQuest Property BejMM_Quest Auto Const\n", Read(t.Path, "Scripts/Source/BejMM_Scripts/MainScript.psc"));
        Assert.Equal("var q = Quests.New(mod, \"BejMM_Quest\");\nvar s = \"BejMM_Scripts:MainScript\";\n", Read(t.Path, "Builder/Program.cs"));
    }

    /// <summary>Code review round 2 (0.9.0), narrowed in round 8: outside sfmod.json the namespace as a whole string
    /// (a name players see, or a path call) is listed with its line and left.</summary>
    [Fact]
    public void TheNamespaceAsAWholeStringOutsideSfmodJsonIsListedNotRenamed()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\n");
        t.File("Builder/Program.cs", "quest.Name = \"MyMod\";\nvar f = Path.Join(dir, \"MyMod\");\n");
        t.File("build.py", "src = os.path.join(root, \"MyMod\")\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--namespace", "MyMod=BejMM", "--write"));
        Assert.Equal("quest.Name = \"MyMod\";\nvar f = Path.Join(dir, \"MyMod\");\n", Read(t.Path, "Builder/Program.cs"));
        Assert.Equal("src = os.path.join(root, \"MyMod\")\n", Read(t.Path, "build.py"));
        Assert.Contains("in code  " + Path.Combine("Builder", "Program.cs") + ":1: \"MyMod\" as a whole string, not renamed", o);
        Assert.Contains("in code  " + Path.Combine("Builder", "Program.cs") + ":2: \"MyMod\" as a whole string, not renamed", o);
        Assert.Contains("in code  build.py:1: \"MyMod\" as a whole string, not renamed", o);
    }

    /// <summary>Code review round 1 (0.9.0): Papyrus project files and the builder's project file are read too.</summary>
    [Fact]
    public void PapyrusAndBuilderProjectFilesAreRead()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\n");
        t.File("MyMod.ppj", "<PapyrusProject><Folders><Folder>Scripts\\Source\\MyMod\\</Folder></Folders><Scripts><Script>MyMod:MainScript</Script><Script>MyMod_Helper</Script></Scripts></PapyrusProject>\n");
        t.File("Builder/Builder.csproj", "<Project><ItemGroup><None Include=\"..\\Scripts\\Source\\MyMod\\*.psc\" /></ItemGroup><PropertyGroup><Q>MyMod_Quest</Q></PropertyGroup></Project>\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--namespace", "MyMod=BejMM", "--write"));
        // since code review round 8 the namespace paths there are listed and left; names and OLD:Script follow
        Assert.Equal("<PapyrusProject><Folders><Folder>Scripts\\Source\\MyMod\\</Folder></Folders><Scripts><Script>BejMM:MainScript</Script><Script>BejMM_Helper</Script></Scripts></PapyrusProject>\n", Read(t.Path, "MyMod.ppj"));
        Assert.Equal("<Project><ItemGroup><None Include=\"..\\Scripts\\Source\\MyMod\\*.psc\" /></ItemGroup><PropertyGroup><Q>BejMM_Quest</Q></PropertyGroup></Project>\n", Read(t.Path, "Builder/Builder.csproj"));
        Assert.Contains("in code  MyMod.ppj:1: MyMod\\ in a path, not renamed", o);
        Assert.Contains("in code  " + Path.Combine("Builder", "Builder.csproj") + ":1: MyMod\\ in a path, not renamed", o);
    }

    /// <summary>Code review round 1 (0.9.0): a UTF-16 file (Windows PowerShell 5's `>` writes one) that holds old
    /// names isn't changed, so it stops the rename (a PROBLEM since round 4; a WARNING in round 1).</summary>
    [Fact]
    public void AUtf16FileWithOldNamesStopsTheRename()
    {
        using var t = new TempDir();
        t.File("Builder/Program.cs", "var q = \"MyMod_Quest\";\n");
        File.WriteAllBytes(Path.Combine(t.Path, "records.txt"), Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("MyMod_Cave\r\n")).ToArray());
        Assert.Equal(1, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Contains("PROBLEM  records.txt is UTF-16 text", o);
        Assert.Contains("var q = \"MyMod_Quest\";", Read(t.Path, "Builder/Program.cs"));
    }

    /// <summary>Code review round 4 (0.9.0): a script saved in Windows-1252 (an accented letter in a comment) that
    /// holds old names can't be changed, so the rename stops before writing anything, instead of renaming every
    /// reference to it and leaving the script itself under its old name.</summary>
    [Fact]
    public void ANonUtf8ScriptWithOldNamesStopsTheRename()
    {
        using var t = new TempDir();
        var psc = Path.Combine(t.Path, "Scripts", "Source", "MyMod_Quest.psc");
        Directory.CreateDirectory(Path.GetDirectoryName(psc)!);
        File.WriteAllBytes(psc, Encoding.ASCII.GetBytes("; caf").Concat(new byte[] { 0xE9 }).Concat(Encoding.ASCII.GetBytes("\nScriptName MyMod_Quest Extends Quest\n")).ToArray());
        t.File("Builder/Program.cs", "var q = \"MyMod_Quest\";\n");
        Assert.Equal(1, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Contains("PROBLEM  Scripts" + Path.DirectorySeparatorChar + "Source" + Path.DirectorySeparatorChar + "MyMod_Quest.psc isn't UTF-8 text", o);
        Assert.Contains("RESULT: NOT RENAMED", o);
        Assert.Contains("var q = \"MyMod_Quest\";", Read(t.Path, "Builder/Program.cs"));
        Assert.True(File.Exists(psc));
    }

    /// <summary>Code review round 4 (0.9.0): Papyrus ignores case, so one name spelled two ways (MyMod_QuestScript in
    /// the script, MyMod_Questscript in the project file) is renamed in both, not stopped with a crash.</summary>
    [Fact]
    public void OneNameInTwoLetterCasesIsRenamedInBoth()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod_QuestScript.psc", "ScriptName MyMod_QuestScript Extends Quest\n");
        t.File("MyMod.ppj", "<PapyrusProject><Scripts><Script>MyMod_Questscript</Script></Scripts></PapyrusProject>\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.DoesNotContain("CANNOT RUN", o);
        Assert.True(File.Exists(Path.Combine(t.Path, "Scripts", "Source", "BejMM_QuestScript.psc")));
        Assert.Contains("BejMM_Questscript", Read(t.Path, "MyMod.ppj"));
    }

    /// <summary>Code review round 4 (0.9.0): a namespace spelled in another letter case (ScriptName mymod:Helper; Papyrus
    /// ignores case) isn't renamed, so a WARNING names it, as one does for a record name in another case.</summary>
    [Fact]
    public void ANamespaceInAnotherCaseIsAWarning()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\n");
        t.File("Scripts/Source/MyMod/Helper.psc", "ScriptName mymod:Helper Extends Quest\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--namespace", "MyMod=BejMM"));
        Assert.Contains("WARNING  Scripts" + Path.DirectorySeparatorChar + "Source" + Path.DirectorySeparatorChar + "MyMod" + Path.DirectorySeparatorChar + "Helper.psc: mymod: is the namespace MyMod in another case", o);
    }

    /// <summary>Code review round 1 (0.9.0): when a write fails partway, running the same command again can't finish
    /// (the renamed files now hold the new names), so the message says to put the project back first.</summary>
    [Fact]
    public void AFailedWriteSaysToPutTheProjectBackFirst()
    {
        if (!OperatingSystem.IsWindows()) return;   // a read-only file stops the replace only on Windows
        using var t = new TempDir();
        t.File("Builder/A.cs", "var q = \"MyMod_Quest\";\n");
        t.File("Builder/B.cs", "var q = \"MyMod_Quest\";\n");
        var b = Path.Combine(t.Path, "Builder", "B.cs");
        File.SetAttributes(b, FileAttributes.ReadOnly);
        try
        {
            Assert.Equal(2, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
            Assert.Contains("RESULT: CANNOT WRITE", o);
            Assert.Contains("put the project back as it was", o);
            Assert.DoesNotContain("renames only what is left", o);
            Assert.False(File.Exists(b + ".sfmb-rename.tmp"));
        }
        finally { File.SetAttributes(b, FileAttributes.Normal); }
    }

    /// <summary>0.9.0 security review: a link already at the temp file's name must not be written through, so the file
    /// it shares or points to (outside the project) stays as it was.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WriteDoesNotFollowALinkAtTheTempFilesName(bool symbolic)
    {
        using var t = new TempDir();
        var outside = t.File("outside.txt", "not the mod's");
        var source = t.File("mod/Builder/A.cs", "var q = \"MyMod_Quest\";\n");
        var temp = source + ".sfmb-rename.tmp";
        if (symbolic)
        {
            try { File.CreateSymbolicLink(temp, outside); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; } // no file symlinks without admin or Developer Mode
        }
        else if (!AssetsTests.HardLink(temp, outside)) return;
        Assert.Equal(0, RunApp(out var o, "rename", Path.Combine(t.Path, "mod"), "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Contains("RESULT: OK, renamed", o);
        Assert.Equal("not the mod's", File.ReadAllText(outside));
        Assert.Equal("var q = \"BejMM_Quest\";\n", File.ReadAllText(source));
        Assert.Null(new FileInfo(source).LinkTarget);
        Assert.False(File.Exists(temp));
    }

    [Fact]
    public void WriteKeepsTheByteOrderMarkAndLineEnds()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        Assert.Equal(0, RunApp(out _, "rename", root, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        var bytes = File.ReadAllBytes(Path.Combine(root, "lists.tsv"));
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        Assert.Equal("name\tworld\r\nBejMM_Cave\tCaveWorld\r\n", Encoding.UTF8.GetString(bytes[3..]));
    }

    [Fact]
    public void ASecondRunFindsNothingToRename()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        Assert.Equal(0, RunApp(out _, "rename", root, "--from", "MyMod_", "--to", "BejMM_", "--keep", "MyMod_WORK", "--write"));
        var before = Snapshot(root);
        Assert.Equal(0, RunApp(out var o, "rename", root, "--from", "MyMod_", "--to", "BejMM_", "--keep", "MyMod_WORK", "--write"));
        Assert.Contains("RESULT: OK, nothing to rename", o);
        foreach (var (k, v) in before) Assert.Equal(v, File.ReadAllBytes(Path.Combine(root, k)));
    }

    [Fact]
    public void ANewPrefixThatStartsWithTheOldOneIsNotAppliedTwice()
    {
        using var t = new TempDir();
        t.File("Builder/Program.cs", "\"MyMod_Quest\"");
        Assert.Equal(0, RunApp(out _, "rename", t.Path, "--from", "MyMod_", "--to", "MyMod_Bej_", "--write"));
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "MyMod_Bej_", "--write"));
        Assert.Equal("\"MyMod_Bej_Quest\"", Read(t.Path, "Builder/Program.cs"));
        Assert.Contains("nothing to rename", o);
    }

    [Fact]
    public void ANewNameThatAlreadyExistsStopsTheRenameBeforeAnyWrite()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        t.File("Builder/Extra.cs", "var x = \"BejMM_Quest\";");
        var before = Snapshot(root);
        var code = RunApp(out var o, "rename", root, "--from", "MyMod_", "--to", "BejMM_", "--write");
        Assert.Equal(1, code);
        Assert.Contains("PROBLEM  MyMod_Quest would become BejMM_Quest, a name the project already has", o);
        Assert.Contains("RESULT: NOT RENAMED", o);
        foreach (var (k, v) in before) Assert.Equal(v, File.ReadAllBytes(Path.Combine(root, k)));
    }

    [Fact]
    public void ThePrefixAloneThatIsListedToKeepIsKeptAndNamed()
    {
        using var t = new TempDir();
        t.File("Builder/Copies.cs", "// copies of another author's records\n\ncopy.EditorID = \"MyMod_\" + r.EditorID;\nvar own = \"MyMod_Quest\";\n");
        t.File("bej-exceptions.txt", "MyMod_\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Contains("in code  " + Path.Combine("Builder", "Copies.cs") + ":3: MyMod_ alone, a name made in code; kept (listed to keep)", o);
        Assert.Equal("// copies of another author's records\n\ncopy.EditorID = \"MyMod_\" + r.EditorID;\nvar own = \"BejMM_Quest\";\n", Read(t.Path, "Builder/Copies.cs"));
    }

    [Fact]
    public void ANameInAnotherCaseIsAWarningAndStaysAsItIs()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/Other.psc", "ScriptName MyMod:Other\nmymod_option_debug.GetValue()\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Contains("WARNING  " + Path.Combine("Scripts", "Source", "MyMod", "Other.psc") + ": mymod_option_debug starts with MyMod_ in another case", o);
        Assert.Contains("mymod_option_debug", Read(t.Path, "Scripts/Source/MyMod/Other.psc"));
    }

    /// <summary>Code review round 3 (0.9.0): a plugin whose name goes on after the prefix's word with a hyphen or a dot
    /// (MyMod_Core-Patch.esm) keeps its name too, whether sfmod.json names it or only the built file is there.</summary>
    [Fact]
    public void APluginNameWithAHyphenIsKept()
    {
        using var t = new TempDir();
        t.File("sfmod.json", "{ \"plugin\": \"MyMod.esm\", \"parts\": [ { \"plugin\": \"MyMod_Core-Patch.esm\" } ],\n  \"zip\": { \"archives\": [\"MyMod_Lite-Patch - Main.ba2\"] } }\n");
        t.File("Builder/Program.cs", "var key = new ModKey(\"MyMod_Core-Patch\", ModType.Master);\nvar q = \"MyMod_Quest\";\n");
        File.WriteAllBytes(Path.Combine(t.Path, "MyMod_Lite-Patch.esp"), Encoding.ASCII.GetBytes("TES4\0"));
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Equal("{ \"plugin\": \"MyMod.esm\", \"parts\": [ { \"plugin\": \"MyMod_Core-Patch.esm\" } ],\n  \"zip\": { \"archives\": [\"MyMod_Lite-Patch - Main.ba2\"] } }\n", Read(t.Path, "sfmod.json"));
        Assert.Equal("var key = new ModKey(\"MyMod_Core-Patch\", ModType.Master);\nvar q = \"BejMM_Quest\";\n", Read(t.Path, "Builder/Program.cs"));
        Assert.Contains("WARNING  sfmod.json:1: MyMod_Core is in the name of the plugin MyMod_Core-Patch.esm, so it wasn't renamed", o);
        Assert.Contains("WARNING  sfmod.json:2: MyMod_Lite is in the name of the plugin MyMod_Lite-Patch.esp", o);
    }

    /// <summary>Code review round 3 (0.9.0): "OLD:" followed by a space is text players see ("MyMod: Settings saved"),
    /// not a script name, so --namespace leaves it.</summary>
    [Fact]
    public void TheNamespaceWordBeforeAColonAndASpaceIsText()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\nDebug.Notification(\"MyMod: Settings saved\")\n");
        t.File("lines.txt", "MyMod: a better outpost\n");
        Assert.Equal(0, RunApp(out _, "rename", t.Path, "--namespace", "MyMod=BejMM", "--write"));
        Assert.Equal("ScriptName BejMM:MainScript Extends Quest\nDebug.Notification(\"MyMod: Settings saved\")\n", Read(t.Path, "Scripts/Source/BejMM/MainScript.psc"));
        Assert.Equal("MyMod: a better outpost\n", Read(t.Path, "lines.txt"));
    }

    /// <summary>Code review round 3 (0.9.0), narrowed in round 8: in sfmod.json a namespace path follows the folder,
    /// but one that ends before a space may go on into another name ("dist/MyMod Builds"), so it is listed and left;
    /// outside sfmod.json every one is listed and left (a .ppj's Import, a .bat's robocopy).</summary>
    [Fact]
    public void ANamespacePathInSfmodJsonFollowsUnlessASpaceComesAfterIt()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\n");
        t.File("sfmod.json", "{ \"plugin\": \"Demo.esm\", \"scripts\": { \"source\": \"Scripts/Source\", \"files\": [\"MyMod/MainScript\"] }, \"zip\": { \"folder\": \"dist/MyMod Builds\" } }\n");
        const string ppj = "<Imports><Import>Scripts\\Source\\MyMod;Scripts\\Source\\Base</Import></Imports>\n";
        const string bat = "robocopy Scripts\\Source\\MyMod Data\\Scripts\\Source\\MyMod /E\n";
        t.File("MyMod.ppj", ppj);
        t.File("build.bat", bat);
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--namespace", "MyMod=BejMM", "--write"));
        Assert.Equal("{ \"plugin\": \"Demo.esm\", \"scripts\": { \"source\": \"Scripts/Source\", \"files\": [\"BejMM/MainScript\"] }, \"zip\": { \"folder\": \"dist/MyMod Builds\" } }\n", Read(t.Path, "sfmod.json"));
        Assert.Contains("in code  sfmod.json:1: MyMod at the end of a path, not renamed", o);
        Assert.Equal(ppj, Read(t.Path, "MyMod.ppj"));
        Assert.Equal(bat, Read(t.Path, "build.bat"));
        Assert.Contains("in code  MyMod.ppj:1: MyMod at the end of a path, not renamed", o);
        Assert.Contains("in code  build.bat:1: MyMod at the end of a path, not renamed (only the script folders move). If it points into one, change it to BejMM by hand", o);
    }

    /// <summary>Code review round 3 (0.9.0): the project's own bej-exceptions.txt is never renamed, even when
    /// --exceptions names another file.</summary>
    [Fact]
    public void TheProjectsOwnExceptionsFileIsNeverRenamed()
    {
        using var t = new TempDir();
        t.File("project/bej-exceptions.txt", "MyMod_Legacy\n");
        t.File("project/Builder/Program.cs", "var q = \"MyMod_Quest\";\n");
        t.File("shared-exceptions.txt", "MyMod_Shared\n");
        var root = Path.Combine(t.Path, "project");
        Assert.Equal(0, RunApp(out _, "rename", root, "--from", "MyMod_", "--to", "BejMM_", "--exceptions", Path.Combine(t.Path, "shared-exceptions.txt"), "--write"));
        Assert.Equal("MyMod_Legacy\n", Read(root, "bej-exceptions.txt"));
        Assert.Equal("var q = \"BejMM_Quest\";\n", Read(root, "Builder/Program.cs"));
    }

    /// <summary>Code review round 3 (0.9.0): Papyrus ignores case, so a script whose file name differs in case from its
    /// ScriptName (mymod_questscript.psc) is moved too.</summary>
    [Fact]
    public void AScriptFileInAnotherCaseIsRenamedToo()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/mymod_questscript.psc", "ScriptName MyMod_QuestScript Extends Quest\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Equal(new[] { "BejMM_QuestScript.psc" }, Directory.GetFiles(Path.Combine(t.Path, "Scripts", "Source")).Select(Path.GetFileName));
        Assert.Contains("ScriptName BejMM_QuestScript", Read(t.Path, "Scripts/Source/BejMM_QuestScript.psc"));
    }

    /// <summary>Code review round 3 (0.9.0): with an old prefix that starts with the new one (BejMM_Old_ to BejMM_), an
    /// old name the rename changes anyway isn't a clash.</summary>
    [Fact]
    public void AnOldPrefixThatStartsWithTheNewOneIsNoClash()
    {
        using var t = new TempDir();
        t.File("Builder/Program.cs", "var a = \"BejMM_Old_Marker\";\nvar b = \"BejMM_Old_Old_Marker\";\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "BejMM_Old_", "--to", "BejMM_", "--write"));
        Assert.Equal("var a = \"BejMM_Marker\";\nvar b = \"BejMM_Old_Marker\";\n", Read(t.Path, "Builder/Program.cs"));
    }

    [Theory]
    [InlineData("--from|MyMod_")]                                  // no --to
    [InlineData("--to|BejMM_")]                                    // no --from
    [InlineData("--from|My Mod|--to|BejMM_")]                      // not a name prefix
    [InlineData("--from|MyMod_|--to|MyMod_")]                      // the same
    [InlineData("--namespace|MyMod")]                              // no =NEW
    [InlineData("--from|MyMod_|--to|BejMM_|--keep|MyMod_*")]       // keeps every name
    [InlineData("--from|MyMod_|--to|BejMM_|--keep|*")]             // keeps every name
    [InlineData("--from|MyMod_|--to|BejMM_|--exceptions|no-such-file.txt")]
    public void BadInputIsRefusedAndNothingIsWritten(string joined)
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        var before = Snapshot(root);
        var options = joined.Split('|').Select(x => x == "no-such-file.txt" ? Path.Combine(root, x) : x);
        var code = RunApp(out var o, new[] { "rename", root }.Concat(options).Append("--write").ToArray());
        Assert.Equal(2, code);
        Assert.Contains("RESULT: CANNOT RENAME", o);
        foreach (var (k, v) in before) Assert.Equal(v, File.ReadAllBytes(Path.Combine(root, k)));
    }

    /// <summary>Round 9: a dry run's report saved in the project (UTF-8 or UTF-16) or a --log file from it
    /// (AGENTS.md's sf-mod-build-log.txt) is the tool's own output: the --write run that follows skips it instead
    /// of taking its new names for clashes.</summary>
    [Fact]
    public void ASavedReportOrLogInTheProjectDoesNotStopTheWrite()
    {
        using var t = new TempDir();
        var root = MakeMod(t);
        string[] args = { "rename", root, "--from", "MyMod_", "--to", "BejMM_", "--namespace", "MyMod=BejMM", "--keep", "MyMod_WORK" };
        Assert.Equal(0, RunApp(out var plan, args));
        t.File("rename-plan.txt", plan);
        File.WriteAllBytes(Path.Combine(root, "rename-plan-ps5.txt"), new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes(plan)).ToArray());
        t.File("sf-mod-build-log.txt", "    0.00s  sf-mod-build 0.9.0 by Richard Bejtlich - GPL-3.0 - https://github.com/taosecurity/sf-mod-build\n" +
            "    0.01s  command line: sf-mod-build rename . --from MyMod_ --to BejMM_ --log sf-mod-build-log.txt\n" +
            "    0.20s  rename: MyMod_Quest -> BejMM_Quest\n    0.20s  rename: MyMod_Cave -> BejMM_Cave\n");
        var saved = Snapshot(root).Where(kv => kv.Key.EndsWith(".txt") && kv.Key != "bej-exceptions.txt").ToList();
        var code = RunApp(out var o, args.Append("--write").ToArray());
        Assert.Equal(0, code);
        Assert.DoesNotContain("PROBLEM", o);
        Assert.Contains("\"BejMM_Quest\"", Read(root, "Builder/Program.cs"));
        foreach (var (k, v) in saved) Assert.Equal(v, File.ReadAllBytes(Path.Combine(root, k)));
    }

    /// <summary>0.9.0 release check: while "rename ... > rename-plan.txt" runs, the shell holds the report open for
    /// writing, empty or with its first lines in it. That is the run's own output, so it gets no WARNING; another file
    /// a program holds open for writing still does.</summary>
    [Theory]
    [InlineData("", false)]
    [InlineData("rename: C:\\Mods\\MyMod\n  names: MyMod_... to BejMM_...\n", false)]
    [InlineData("name\tworld\nMyMod_Cave\tCaveWorld\n", true)]
    public void TheReportThisRunIsWritingGetsNoWarning(string soFar, bool warns)
    {
        if (!OperatingSystem.IsWindows()) return;   // elsewhere a file open for writing can still be read
        using var t = new TempDir();
        var root = MakeMod(t);
        using var held = new FileStream(Path.Combine(root, "rename-plan.txt"), FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite);
        held.Write(Encoding.UTF8.GetBytes(soFar));
        held.Flush();
        Assert.Equal(0, RunApp(out var o, "rename", root, "--from", "MyMod_", "--to", "BejMM_", "--keep", "MyMod_WORK"));
        Assert.Equal(warns, o.Contains("WARNING  rename-plan.txt couldn't be read; not changed"));
        Assert.DoesNotContain("changed  rename-plan.txt", o);
    }

    /// <summary>Code review round 10 (0.9.0): EditorIDs and Papyrus ignore case, so a name bej-exceptions.txt or --keep
    /// lists is kept wherever a file spells it in another case (a script property MyMod_QUEST for the record MyMod_Quest),
    /// and a prefix entry keeps names in any case too.</summary>
    [Fact]
    public void AKeptNameInAnotherCaseIsKept()
    {
        using var t = new TempDir();
        t.File("Builder/Program.cs", "var q = Quests.New(mod, \"MyMod_Quest\");\nvar g = \"MyMod_Gal_Ship\";\nvar own = \"MyMod_Own\";\n");
        t.File("Scripts/Source/MyMod/Main.psc", "ScriptName MyMod:Main\nQuest Property MyMod_QUEST Auto\nShip Property MyMod_GAL_Ship Auto\n");
        t.File("bej-exceptions.txt", "MyMod_Quest\nMyMod_gal_*\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Equal("var q = Quests.New(mod, \"MyMod_Quest\");\nvar g = \"MyMod_Gal_Ship\";\nvar own = \"BejMM_Own\";\n", Read(t.Path, "Builder/Program.cs"));
        Assert.Equal("ScriptName MyMod:Main\nQuest Property MyMod_QUEST Auto\nShip Property MyMod_GAL_Ship Auto\n", Read(t.Path, "Scripts/Source/MyMod/Main.psc"));
        Assert.Equal(2, RunApp(out var all, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--keep", "mymod_*"));
        Assert.Contains("matches every name that starts with MyMod_", all);
    }

    /// <summary>Code review round 12 (0.9.0, revises round 11's PROBLEM, which no later run could get past): a subfolder
    /// with its own bej-exceptions.txt is a sub-project renamed on its own run, so a run in the folder above leaves it
    /// alone with a WARNING and renames the rest with its own list.</summary>
    [Fact]
    public void ASubProjectWithItsOwnListIsLeftForItsOwnRun()
    {
        using var t = new TempDir();
        t.File("bej-exceptions.txt", "MyMod_RootInherited\n");
        t.File("Builder/Program.cs", "var a = \"MyMod_RootInherited\";\nvar b = \"MyMod_Own\";\n");
        t.File("Addon/Builder/Program.cs", "var c = \"MyMod_Inherited\";\nvar d = \"MyMod_AddonOwn\";\n");
        t.File("Addon/bej-exceptions.txt", "MyMod_Inherited\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Contains("WARNING  Addon has its own bej-exceptions.txt", o);
        Assert.Contains("run rename in Addon on its own", o);
        Assert.Equal("var a = \"MyMod_RootInherited\";\nvar b = \"BejMM_Own\";\n", Read(t.Path, "Builder/Program.cs"));
        Assert.Equal("var c = \"MyMod_Inherited\";\nvar d = \"MyMod_AddonOwn\";\n", Read(t.Path, "Addon/Builder/Program.cs"));
        // run in the sub-project, its own list keeps the inherited name
        Assert.Equal(0, RunApp(out var a, "rename", Path.Combine(t.Path, "Addon"), "--from", "MyMod_", "--to", "BejMM_", "--write"));
        Assert.Equal("var c = \"MyMod_Inherited\";\nvar d = \"BejMM_AddonOwn\";\n", Read(t.Path, "Addon/Builder/Program.cs"));
        // the list given with --exceptions is the one that counts, and its folder is renamed with it
        File.WriteAllText(Path.Combine(t.Path, "Builder", "Program.cs"), "var b = \"MyMod_Own2\";\n");
        Assert.Equal(0, RunApp(out var e, "rename", t.Path, "--from", "MyMod_", "--to", "BejMM_", "--exceptions", Path.Combine(t.Path, "Addon", "bej-exceptions.txt"), "--write"));
        Assert.DoesNotContain("WARNING  Addon has its own", e);
        Assert.Equal("var b = \"BejMM_Own2\";\n", Read(t.Path, "Builder/Program.cs"));
    }

    /// <summary>Code review round 12 (0.9.0): with --from the namespace word and a --to that isn't the new namespace
    /// (--from MyMod --to BejMyMod --namespace MyMod=BejMM), sfmod.json's "namespaces" entry follows the namespace, so it
    /// names the folder the scripts move to.</summary>
    [Fact]
    public void ANamespacesEntryFollowsTheNamespaceWhenFromIsTheSameWord()
    {
        using var t = new TempDir();
        t.File("Scripts/Source/MyMod/MainScript.psc", "ScriptName MyMod:MainScript Extends Quest\nQuest Property MyModQuest Auto Const\n");
        t.File("sfmod.json", "{ \"plugin\": \"BejMMMain.esm\", \"scripts\": { \"source\": \"Scripts/Source\", \"namespaces\": [\"MyMod\"] } }\n");
        t.File("Builder/Program.cs", "var q = Quests.New(mod, \"MyModQuest\");\n");
        Assert.Equal(0, RunApp(out var o, "rename", t.Path, "--from", "MyMod", "--to", "BejMyMod", "--namespace", "MyMod=BejMM", "--write"));
        Assert.Equal("{ \"plugin\": \"BejMMMain.esm\", \"scripts\": { \"source\": \"Scripts/Source\", \"namespaces\": [\"BejMM\"] } }\n", Read(t.Path, "sfmod.json"));
        Assert.Equal("ScriptName BejMM:MainScript Extends Quest\nQuest Property BejMyModQuest Auto Const\n", Read(t.Path, "Scripts/Source/BejMM/MainScript.psc"));
        Assert.Equal("var q = Quests.New(mod, \"BejMyModQuest\");\n", Read(t.Path, "Builder/Program.cs"));
    }

    [Fact]
    public void AMissingFolderIsRefused()
    {
        using var t = new TempDir();
        Assert.Equal(2, RunApp(out var o, "rename", Path.Combine(t.Path, "nope"), "--from", "MyMod_", "--to", "BejMM_"));
        Assert.Contains("isn't a folder", o);
    }

    [Fact]
    public void TheHelpNamesTheCommand()
    {
        Assert.Equal(0, RunApp(out var o, "--help"));
        Assert.Contains("  rename ", o);
        Assert.Equal(0, RunApp(out var h, "rename", "--help"));
        Assert.Contains("--exceptions", h);
        Assert.Contains("without --write nothing is written", h);
        Assert.Contains("point into the script folder by hand.\n  A text file that holds old names", h.Replace("\r\n", "\n"));
    }
}
