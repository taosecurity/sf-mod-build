using System.IO.Compression;
using System.Text.RegularExpressions;
using Xunit;

namespace SfModBuild.Tests;

/// <summary>parts (0.4.0): other plugins the builder writes into dist, each with optional scripts of its own.</summary>
public class PartsTests
{
    const string Extra = "{ \"plugin\": \"MyMod-Extra.esm\", \"scripts\": { \"namespaces\": [\"MYMX\"] } }";
    const string Patch = "{ \"plugin\": \"MyMod-Patch.esm\" }";

    static string Json(string parts, string more = "", string builder = "\"project\": \"Builder\", \"args\": [\"{data}\", \"{dist}\"]") => $$"""
        {
          "plugin": "MyMod.esm",
          "version": "0.1.0",{{more}}
          "scripts": { "source": "Scripts/Source", "namespaces": ["MYM"] },
          "builder": { {{builder}} },
          "parts": [ {{parts}} ]
        }
        """;

    /// <summary>A made-up mod: MYM\Alpha for the main plugin, MYMX\Gamma for the part, and a fake game.</summary>
    static (TempDir t, string sfmod, string game, FakeHostEnv env) Setup(string json)
    {
        var t = new TempDir();
        t.File(Path.Combine("mod", "Builder", "Builder.csproj"), "<Project />");
        t.File(Path.Combine("mod", "Scripts", "Source", "MYM", "Alpha.psc"), "ScriptName MYM:Alpha extends Quest\n");
        t.File(Path.Combine("mod", "Scripts", "Source", "MYMX", "Gamma.psc"), "ScriptName MYMX:Gamma extends Quest\n");
        t.File(Path.Combine("mod", "Original", "MyMod.esm"), "a ready plugin");
        var sfmod = t.File(Path.Combine("mod", "sfmod.json"), json);
        var game = Fake.Game(t, "game");
        t.Dir(Path.Combine("game", "Data"));
        var env = Fake.EnvWithPath(t, "dotnet");
        env.ExecResult = FakeArchive2;
        return (t, sfmod, game, env);
    }

    static string Mod(TempDir t, params string[] parts) => Path.Combine(new[] { t.Path, "mod" }.Concat(parts).ToArray());

    static int RunApp(IHostEnv env, out string output, params string[] args)
    {
        var sw = new StringWriter();
        var code = App.Run(args, env, sw);
        output = sw.ToString();
        return code;
    }

    static ProcessResult FakeArchive2(string exe, string args, string workDir)
    {
        var m = Regex.Match(args, "^(\"(?<sq>[^\"]+)\"|(?<sb>\\S+)) (\"-c=(?<q>[^\"]+)\"|-c=(?<b>\\S+))");
        if (!m.Success) return new ProcessResult(3, "fake archive2: no -c= in " + args);
        var source = m.Groups["sq"].Success ? m.Groups["sq"].Value : m.Groups["sb"].Value;
        var ba2 = m.Groups["q"].Success ? m.Groups["q"].Value : m.Groups["b"].Value;
        var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(source, f)).Order(StringComparer.OrdinalIgnoreCase);
        File.WriteAllText(ba2, Fake.Ba2(string.Join("\n", files)));
        return new ProcessResult(0, "");
    }

    /// <summary>A fake compiler: writes the .pex the real one would, into -o under the script's namespace folder.</summary>
    static ProcessResult FakeCompiler(string exe, string args, string workDir)
    {
        var m = Regex.Match(args, "^\"(?<psc>[^\"]+)\\.psc\" .* -o=\"(?<out>[^\"]+)\" -optimize$");
        if (!m.Success) return new ProcessResult(3, "fake compiler: unexpected command line " + args);
        if (!File.Exists(Path.Combine(workDir, m.Groups["psc"].Value + ".psc"))) return new ProcessResult(1, "fake compiler: no such script");
        var pex = Path.Combine(m.Groups["out"].Value, m.Groups["psc"].Value + ".pex");
        Directory.CreateDirectory(Path.GetDirectoryName(pex)!);
        File.WriteAllText(pex, "made-up pex");
        return new ProcessResult(0, "Compilation succeeded.\n");
    }

    static List<ProjectProblem> Load(string sfmod, out SfModProject? project)
    {
        var problems = new List<ProjectProblem>();
        project = SfModProject.Load(sfmod, problems);
        return problems;
    }

    // ---- the project file

    [Fact]
    public void ValidateListsEachPartAndTheZipHoldsThem()
    {
        var (t, sfmod, _, env) = Setup(Json(Extra + ", " + Patch));
        using (t)
        {
            var problems = Load(sfmod, out var p);
            Assert.Empty(problems);
            Assert.Equal(new[] { "MyMod-Extra.esm", "MyMod-Patch.esm" }, p!.Parts.Select(x => x.Plugin));
            Assert.Equal(new[] { Mod(t, "Scripts", "Source") }, p.Parts[0].Scripts!.Sources);   // the top-level source
            Assert.Null(p.Parts[1].Scripts);
            Assert.Equal(new[] { "MyMod - Main.ba2", "MyMod-Extra - Main.ba2" }, p.ArchiveNames);
            var code = RunApp(env, out var output, "validate", sfmod);
            Assert.True(code == ExitCodes.Ok, output);
            Assert.Contains("part:     MyMod-Extra.esm (archive \"MyMod-Extra - Main.ba2\")", output);
            Assert.Contains($"          scripts from {Mod(t, "Scripts", "Source")}", output);
            Assert.Contains("part:     MyMod-Patch.esm (no scripts, so no archive)", output);
            Assert.Contains("holds MyMod.esm, MyMod - Main.ba2, and the other top-level files in dist", output);
            Assert.Contains("MyMod-Extra-0.1.0.zip", output);
            Assert.Contains("holds MyMod-Extra.esm, MyMod-Extra - Main.ba2, and a copy of each LICENSE or COPYING file", output);
            Assert.Contains("holds MyMod-Patch.esm, and a copy", output);
        }
    }

    [Fact]
    public void APartWithoutScriptsIsAllowedWithXbox()
    {
        var (t, sfmod, _, _) = Setup(Json(Patch, " \"xbox\": true,"));
        using (t)
        {
            var problems = Load(sfmod, out var p);
            Assert.True(p != null, string.Join("\n", problems.Select(x => x.Format(sfmod))));
        }
    }

    [Theory]
    [InlineData("{ \"plugin\": \"MyMod.esp\" }", "", "parts[0].plugin", "same name as the main plugin")]
    [InlineData(Patch + ", { \"plugin\": \"mymod-patch.esp\" }", "", "parts[1].plugin", "same name as parts[0].plugin")]
    [InlineData("{ \"plugin\": \"MyMod-Starfield.esm\" }", "", "parts[0].plugin", "ends in the official plugin name")]
    [InlineData("{ \"plugin\": \"MyMod-Extra.txt\" }", "", "parts[0].plugin", "doesn't end in .esm")]
    [InlineData("{ \"plugin\": \"Sub/MyMod-Extra.esm\" }", "", "parts[0].plugin", "isn't a plain file name")]
    [InlineData("{ \"scripts\": { \"namespaces\": [\"MYMX\"] } }", "", "parts[0].plugin", "it is missing")]
    [InlineData("{ \"plugin\": \"MyMod-Extra.esm\", \"scripts\": { \"files\": [\"MYM/Alpha\"] } }", "", "parts[0].scripts", "also in the top-level scripts")]
    [InlineData(Extra + ", { \"plugin\": \"MyMod-More.esm\", \"scripts\": { \"files\": [\"MYMX/Gamma\"] } }", "", "parts[1].scripts", "also in parts[0].scripts")]
    [InlineData("{ \"plugin\": \"MyMod-Extra.esm\", \"scripts\": { \"namespaces\": [\"NOPE\"] } }", "", "parts[0].scripts.namespaces[0]", "there is no folder")]
    [InlineData("{ \"plugin\": \"MyMod-Extra.esm\", \"script\": {} }", "", "parts[0].script", "isn't a field")]
    [InlineData("\"MyMod-Extra.esm\"", "", "parts[0]", "not an object")]
    public void BadPartsAreRefused(string parts, string more, string field, string expected)
    {
        var (t, sfmod, _, _) = Setup(Json(parts, more));
        using (t)
        {
            var problems = Load(sfmod, out var p);
            Assert.Null(p);
            Assert.Contains(problems, x => !x.IsWarning && x.Field == field && x.Problem.Contains(expected));
        }
    }

    [Fact]
    public void PartsMustBeAList()
    {
        var (t, sfmod, _, _) = Setup(Json("").Replace("\"parts\": [  ]", "\"parts\": " + Patch));
        using (t)
        {
            Assert.Contains(Load(sfmod, out var p), x => x.Field == "parts" && x.Problem.Contains("not a list"));
            Assert.Null(p);
        }
    }

    [Fact]
    public void APrebuiltPluginCantHaveParts()
    {
        var (t, sfmod, _, _) = Setup(Json(Patch, builder: "\"prebuilt\": \"Original/MyMod.esm\""));
        using (t)
        {
            Assert.Contains(Load(sfmod, out var p), x => x.Field == "parts" && x.Problem.Contains("prebuilt"));
            Assert.Null(p);
        }
    }

    [Fact]
    public void APartsArchiveCantTakeAnotherArchivesName()
    {
        // "MyMod - Extra.esm" packs into "MyMod - Extra - Main.ba2", the name of the archives entry with suffix "Extra - Main"
        var json = Json("{ \"plugin\": \"MyMod - Extra.esm\", \"scripts\": { \"namespaces\": [\"MYMX\"] } }")
            .Replace("\"parts\":", "\"archives\": [ { \"suffix\": \"Extra - Main\", \"source\": \"Later\" } ], \"parts\":");
        var (t, sfmod, _, _) = Setup(json);
        using (t)
        {
            Assert.Contains(Load(sfmod, out var p), x => x.Field == "parts[0].plugin" && x.Problem.Contains("another archive"));
            Assert.Null(p);
        }
    }

    [Fact]
    public void ZipFilesCantTakeAPartPluginsName()
    {
        var json = Json(Patch).Replace("\"parts\":", "\"zip\": { \"files\": { \"Original/MyMod.esm\": \"MyMod-Patch.esm\" } }, \"parts\":");
        var (t, sfmod, _, _) = Setup(json);
        using (t)
        {
            Assert.Contains(Load(sfmod, out var p), x => x.Field == "zip.files" && x.Problem.Contains("the build itself puts in the zip"));
            Assert.Null(p);
        }
    }

    // ---- compile

    [Fact]
    public void CompileWritesEachPartsScriptsIntoItsOwnFolder()
    {
        var json = Json(Extra + ", { \"plugin\": \"MyMod-Own.esm\", \"scripts\": { \"source\": \"Own\", \"files\": [\"OWN/Delta\"] } }");
        var (t, sfmod, _, env) = Setup(json);
        using (t)
        {
            t.File(Path.Combine("mod", "Own", "OWN", "Delta.psc"), "ScriptName OWN:Delta extends Quest\n");
            Assert.Empty(Load(sfmod, out var p));
            env.ExecResult = FakeCompiler;
            var sw = new StringWriter();
            var code = Compile.CompileAll(p!, Compile.ScriptList(p!), "compiler", "vanilla", env, sw);
            var output = sw.ToString();
            Assert.True(code == ExitCodes.Ok, output);
            var stage = Mod(t, ".build", "stage");
            var top = Mod(t, "Scripts", "Source");
            var own = Mod(t, "Own");
            const string vanilla = "vanilla";
            Assert.Equal(3, env.Execs.Count);
            Assert.Equal($"\"{Path.Combine("MYM", "Alpha")}.psc\" -i=\"{top};{vanilla}\" -f=\"Starfield_Papyrus_Flags.flg\" -o=\"{Path.Combine(stage, "Scripts")}\" -optimize", env.Execs[0].Arguments);
            Assert.Equal($"\"{Path.Combine("MYMX", "Gamma")}.psc\" -i=\"{top};{vanilla}\" -f=\"Starfield_Papyrus_Flags.flg\" -o=\"{Path.Combine(stage, "parts", "MyMod-Extra", "Scripts")}\" -optimize", env.Execs[1].Arguments);
            // a part's own source comes first in its imports, then the top-level one
            Assert.Equal($"\"{Path.Combine("OWN", "Delta")}.psc\" -i=\"{own};{top};{vanilla}\" -f=\"Starfield_Papyrus_Flags.flg\" -o=\"{Path.Combine(stage, "parts", "MyMod-Own", "Scripts")}\" -optimize", env.Execs[2].Arguments);
            Assert.True(File.Exists(Path.Combine(stage, "parts", "MyMod-Extra", "Scripts", "MYMX", "Gamma.pex")));
            Assert.False(File.Exists(Path.Combine(stage, "Scripts", "MYMX", "Gamma.pex")), "a part's script never goes into the main archive");
            Assert.Contains("RESULT: OK, 3 script(s) compiled into", output);
        }
    }

    [Fact]
    public void OptimizeFalseLeavesOutTheOptionAndAPartFollowsItUnlessItSetsItsOwn()
    {
        var json = Json(Extra + ", { \"plugin\": \"MyMod-Own.esm\", \"scripts\": { \"source\": \"Own\", \"files\": [\"OWN/Delta\"], \"optimize\": true } }")
            .Replace("\"namespaces\": [\"MYM\"] }", "\"namespaces\": [\"MYM\"], \"optimize\": false }");
        var (t, sfmod, _, env) = Setup(json);
        using (t)
        {
            t.File(Path.Combine("mod", "Own", "OWN", "Delta.psc"), "ScriptName OWN:Delta extends Quest\n");
            Assert.Empty(Load(sfmod, out var p));
            Assert.False(p!.Scripts!.Optimize);
            RunApp(env, out var shown, "validate", sfmod);
            Assert.Contains("compiled without -optimize", shown);
            env.Execs.Clear();
            env.ExecResult = (exe, args, workDir) =>
            {
                var m = Regex.Match(args, "^\"(?<psc>[^\"]+)\\.psc\" .* -o=\"(?<out>[^\"]+)\"( -optimize)?$");
                if (!m.Success) return new ProcessResult(3, "fake compiler: unexpected command line " + args);
                var pex = Path.Combine(m.Groups["out"].Value, m.Groups["psc"].Value + ".pex");
                Directory.CreateDirectory(Path.GetDirectoryName(pex)!);
                File.WriteAllText(pex, "made-up pex");
                return new ProcessResult(0, "Compilation succeeded.\n");
            };
            var sw = new StringWriter();
            var code = Compile.CompileAll(p, Compile.ScriptList(p), "compiler", "vanilla", env, sw);
            Assert.True(code == ExitCodes.Ok, sw.ToString());
            Assert.Equal(3, env.Execs.Count);
            Assert.DoesNotContain("-optimize", env.Execs[0].Arguments); // top-level, optimize false
            Assert.DoesNotContain("-optimize", env.Execs[1].Arguments); // MyMod-Extra follows the top-level value
            Assert.EndsWith(" -optimize", env.Execs[2].Arguments);      // MyMod-Own sets its own
        }
    }

    [Fact]
    public void OptimizeMustBeTrueOrFalse()
    {
        var json = Json(Patch).Replace("\"namespaces\": [\"MYM\"] }", "\"namespaces\": [\"MYM\"], \"optimize\": \"no\" }");
        var (t, sfmod, _, _) = Setup(json);
        using (t)
            Assert.Contains(Load(sfmod, out _), x => x.Field == "scripts.optimize" && x.Problem.Contains("not true or false"));
    }

    [Fact]
    public void OnlyAPartNeedsToHaveScripts()
    {
        var json = Json(Extra).Replace("\"scripts\": { \"source\": \"Scripts/Source\", \"namespaces\": [\"MYM\"] },", "");
        var (t, sfmod, _, env) = Setup(json);
        using (t)
        {
            var problems = Load(sfmod, out var p);
            Assert.True(p != null, string.Join("\n", problems.Select(x => x.Format(sfmod))));
            Assert.Equal(new[] { Mod(t, "Scripts", "Source") }, p!.Parts[0].Scripts!.Sources);   // the default source
            Assert.False(p.HasMainArchive);
            env.ExecResult = FakeCompiler;
            var sw = new StringWriter();
            Assert.True(Compile.CompileAll(p, Compile.ScriptList(p), "compiler", "vanilla", env, sw) == ExitCodes.Ok, sw.ToString());
            Assert.Single(env.Execs);
            Assert.True(File.Exists(Mod(t, ".build", "stage", "parts", "MyMod-Extra", "Scripts", "MYMX", "Gamma.pex")));
        }
    }

    // ---- plugin

    [Fact]
    public void PluginFailsWhenTheBuilderWritesNoPartPlugin()
    {
        var (t, sfmod, game, env) = Setup(Json(Extra + ", " + Patch));
        using (t)
        {
            env.ExecResult = (_, _, _) =>
            {
                File.WriteAllText(Mod(t, "dist", "MyMod.esm"), "made-up plugin");
                File.WriteAllText(Mod(t, "dist", "MyMod-Extra.esm"), "made-up part");
                return new ProcessResult(0, "");
            };
            var code = RunApp(env, out var output, "plugin", sfmod, "--game", game);
            Assert.Equal(ExitCodes.Failed, code);
            Assert.Contains("wrote no MyMod-Patch.esm", output);
            Assert.Contains("lists it", output);
            env.ExecResult = (_, _, _) =>
            {
                foreach (var name in new[] { "MyMod.esm", "MyMod-Extra.esm", "MyMod-Patch.esm" })
                    File.WriteAllText(Mod(t, "dist", name), "made-up plugin");
                return new ProcessResult(0, "");
            };
            code = RunApp(env, out output, "plugin", sfmod, "--game", game);
            Assert.True(code == ExitCodes.Ok, output);
            Assert.Contains($"RESULT: OK, MyMod.esm and 2 part plugin(s) built into {Mod(t, "dist")}", output);
        }
    }

    // ---- pack

    [Fact]
    public void PackMakesEachPartsArchiveFromItsOwnFolder()
    {
        var (t, sfmod, game, env) = Setup(Json(Extra + ", " + Patch));
        using (t)
        {
            t.File(Path.Combine("mod", ".build", "stage", "Scripts", "MYM", "Alpha.pex"), "pex");
            t.File(Path.Combine("mod", "dist", "MyMod.esm"), "made-up plugin");
            var code = RunApp(env, out var output, "pack", sfmod, "--game", game);
            Assert.Equal(ExitCodes.BadInput, code);
            Assert.Contains("no compiled scripts for the part MyMod-Extra.esm", output);
            Assert.Empty(env.Execs);

            t.File(Path.Combine("mod", ".build", "stage", "parts", "MyMod-Extra", "Scripts", "MYMX", "Gamma.pex"), "pex");
            t.File(Path.Combine("mod", "dist", "MyMod-Patch - Main.ba2"), "left from an earlier build");
            code = RunApp(env, out output, "pack", sfmod, "--game", game);
            Assert.True(code == ExitCodes.Ok, output);
            Assert.Equal(2, env.Execs.Count);
            var root = Mod(t, ".build", "stage", "parts", "MyMod-Extra");
            Assert.Equal($"{Path.Combine(root, "Scripts")} \"-c={Mod(t, "dist", "MyMod-Extra - Main.ba2")}\" -r={root} -q", env.Execs[1].Arguments);
            Assert.Equal(Path.Combine("MYMX", "Gamma.pex"), Fake.Ba2Text(Mod(t, "dist", "MyMod-Extra - Main.ba2")));
            Assert.Equal(Path.Combine("MYM", "Alpha.pex"), Fake.Ba2Text(Mod(t, "dist", "MyMod - Main.ba2")));
            Assert.False(File.Exists(Mod(t, "dist", "MyMod-Patch - Main.ba2")), "a records-only part's old archive is deleted");
            Assert.DoesNotContain("WARNING", output);
        }
    }

    // 0.12.1: pack asked only for one .pex, so after a failed compile it packed the scripts that had compiled and ended OK
    [Theory]
    [InlineData("MYM", "Beta")]
    [InlineData("MYMX", "Zeta")]
    public void PackRefusesUntilEveryScriptIsCompiled(string ns, string bad)
    {
        var (t, sfmod, game, env) = Setup(Json(Extra));
        using (t)
        {
            t.File(Path.Combine("mod", "Scripts", "Source", ns, bad + ".psc"), $"ScriptName {ns}:{bad} extends Quest\n");
            t.File(Path.Combine("mod", "dist", "MyMod.esm"), "made-up plugin");
            var ba2 = t.File(Path.Combine("mod", "dist", "MyMod - Main.ba2"), "the last good archive");
            Assert.Empty(Load(sfmod, out var p));
            var pex = Path.Combine(ns, bad + ".pex");
            int CompileMod(bool fails)
            {
                env.ExecResult = (exe, args, wd) => fails && args.Contains(bad + ".psc") ? new ProcessResult(1, "made-up script error") : FakeCompiler(exe, args, wd);
                var code = Compile.CompileAll(p!, Compile.ScriptList(p!), "compiler", "vanilla", env, new StringWriter());
                env.ExecResult = FakeArchive2;
                env.Execs.Clear();
                return code;
            }
            // the part's Gamma is there whichever script failed, so only the missing script can stop pack
            Assert.Equal(ExitCodes.Failed, CompileMod(fails: true));
            t.File(Path.Combine("mod", ".build", "stage", "parts", "MyMod-Extra", "Scripts", "MYMX", "Gamma.pex"), "pex");
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "pack", sfmod, "--game", game));
            var scripts = ns == "MYM" ? Mod(t, ".build", "stage", "Scripts") : Mod(t, ".build", "stage", "parts", "MyMod-Extra", "Scripts");
            Assert.Contains($"RESULT: CANNOT PACK (1 of 2 scripts has no compiled file in {scripts}: {pex}", output);
            Assert.Contains("run sf-mod-build compile until it ends OK", output);
            Assert.Empty(env.Execs);
            Assert.Equal("the last good archive", File.ReadAllText(ba2));

            // compile clears the refusal, and a .pex that no script in the list makes is still allowed
            Assert.Equal(ExitCodes.Ok, CompileMod(fails: false));
            t.File(Path.Combine("mod", ".build", "stage", "Scripts", "OTHER", "Extra.pex"), "pex");
            var code = RunApp(env, out output, "pack", sfmod, "--game", game);
            Assert.True(code == ExitCodes.Ok, output);
            Assert.Contains(pex, Fake.Ba2Text(Mod(t, "dist", ns == "MYM" ? "MyMod - Main.ba2" : "MyMod-Extra - Main.ba2")));
            Assert.Contains(Path.Combine("OTHER", "Extra.pex"), Fake.Ba2Text(ba2));
        }
    }

    [Fact]
    public void PackKeepsAPartsArchiveThatZipArchivesLists()
    {
        // a records-only part whose archive the builder writes on purpose, the fix the stray-archive message gives
        var (t, sfmod, game, env) = Setup(Json(Patch, "\n  \"zip\": { \"archives\": [\"MyMod-Patch - Main.ba2\"] },"));
        using (t)
        {
            Assert.DoesNotContain(Load(sfmod, out _), p => !p.IsWarning);
            t.File(Path.Combine("mod", ".build", "stage", "Scripts", "MYM", "Alpha.pex"), "pex");
            t.File(Path.Combine("mod", "dist", "MyMod.esm"), "made-up plugin");
            t.File(Path.Combine("mod", "dist", "MyMod-Patch.esm"), "made-up plugin");
            t.File(Path.Combine("mod", "dist", "MyMod-Patch - Main.ba2"), "the builder's own archive");
            var code = RunApp(env, out var output, "pack", sfmod, "--game", game);
            Assert.True(code == ExitCodes.Ok, output);
            Assert.True(File.Exists(Mod(t, "dist", "MyMod-Patch - Main.ba2")), output);
            Assert.DoesNotContain("deleted", output);
        }
    }

    // ---- zip

    [Fact]
    public void ZipShipsThePartsAndNeedsThem()
    {
        var (t, sfmod, _, env) = Setup(Json(Extra + ", " + Patch));
        using (t)
        {
            foreach (var name in new[] { "MyMod.esm", "MyMod - Main.ba2", "MyMod-Extra.esm" })
                t.File(Path.Combine("mod", "dist", name), name.EndsWith(".ba2", StringComparison.Ordinal) ? Fake.Ba2("made-up") : "made-up");
            var code = RunApp(env, out var output, "zip", sfmod);
            Assert.Equal(ExitCodes.BadInput, code);
            Assert.Contains("there is no \"MyMod-Extra - Main.ba2\"", output);
            t.File(Path.Combine("mod", "dist", "MyMod-Extra - Main.ba2"), Fake.Ba2("made-up"));
            code = RunApp(env, out output, "zip", sfmod);
            Assert.Equal(ExitCodes.BadInput, code);
            Assert.Contains("there is no MyMod-Patch.esm", output);
            Assert.Contains("lists it in parts", output);
            t.File(Path.Combine("mod", "dist", "MyMod-Patch.esm"), "made-up");
            code = RunApp(env, out output, "zip", sfmod);
            Assert.True(code == ExitCodes.Ok, output);
            using var zip = ZipFile.OpenRead(Mod(t, "MyMod-0.1.0.zip"));
            Assert.Equal(new[] { "MyMod - Main.ba2", "MyMod.esm" }, zip.Entries.Select(e => e.FullName));
            using var extra = ZipFile.OpenRead(Mod(t, "MyMod-Extra-0.1.0.zip"));
            Assert.Equal(new[] { "MyMod-Extra - Main.ba2", "MyMod-Extra.esm" }, extra.Entries.Select(e => e.FullName));
            using var patch = ZipFile.OpenRead(Mod(t, "MyMod-Patch-0.1.0.zip"));
            Assert.Equal(new[] { "MyMod-Patch.esm" }, patch.Entries.Select(e => e.FullName));
        }
    }

    // ---- a part's own files and loose files (0.11.0)

    const string OwnExtra = "{ \"plugin\": \"MyMod-Extra.esm\", \"scripts\": { \"namespaces\": [\"MYMX\"] }, \"assets\": { \"source\": \"Assets-Extra\" }, \"files\": { \"Docs/Extra.md\": \"README-{plugin}.md\" } }";
    const string OwnPatch = "{ \"plugin\": \"MyMod-Patch.esm\", \"assets\": { \"source\": \"Assets-Patch\" }, \"files\": { \"Docs/Patch.md\": \"Docs/{name}-{version}.md\" } }";

    /// <summary>The made-up mod with a README and loose files for each part, ready for pack.</summary>
    static (TempDir t, string sfmod, string game, FakeHostEnv env) SetupOwn(string json)
    {
        var s = Setup(json);
        void Put(string text, params string[] path) => s.t.File(Path.Combine(path.Prepend("mod").ToArray()), text);
        Put("extra readme", "Docs", "Extra.md");
        Put("patch readme", "Docs", "Patch.md");
        Put("mesh", "Assets-Extra", "Meshes", "X", "Lamp.nif");
        Put("texture", "Assets-Extra", "Textures", "X", "Lamp.dds");
        Put("sound", "Assets-Patch", "Sound", "FX", "Click.wem");
        Put("pex", ".build", "stage", "Scripts", "MYM", "Alpha.pex");
        Put("pex", ".build", "stage", "parts", "MyMod-Extra", "Scripts", "MYMX", "Gamma.pex");
        foreach (var name in new[] { "MyMod.esm", "MyMod-Extra.esm", "MyMod-Patch.esm" }) Put("made-up plugin", "dist", name);
        return s;
    }

    static string[] Names(string zip)
    {
        using var z = ZipFile.OpenRead(zip);
        return z.Entries.Select(e => e.FullName).ToArray();
    }

    [Fact]
    public void PackPutsAPartsLooseFilesInItsOwnArchives()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra + ", " + OwnPatch));
        using (t)
        {
            var code = RunApp(env, out var output, "pack", sfmod, "--game", game);
            Assert.True(code == ExitCodes.Ok, output);
            string Held(string name) => Fake.Ba2Text(Mod(t, "dist", name)).Replace('\\', '/');
            Assert.Equal("MYM/Alpha.pex", Held("MyMod - Main.ba2"));
            Assert.Equal("Meshes/X/Lamp.nif\nScripts/MYMX/Gamma.pex", Held("MyMod-Extra - Main.ba2"));
            Assert.Equal("Textures/X/Lamp.dds", Held("MyMod-Extra - Textures.ba2"));
            Assert.Equal("Sound/FX/Click.wem", Held("MyMod-Patch - Main.ba2"));
            string Line(string archive) => env.Execs.Single(e => e.Arguments.Contains(archive)).Arguments;
            Assert.DoesNotContain("-compression", Line("MyMod-Extra - Main.ba2"));
            Assert.Contains("-format=DDS", Line("MyMod-Extra - Textures.ba2"));
            Assert.Contains("-compression=None", Line("MyMod-Patch - Main.ba2"));   // a .wem plays silent when compressed
            Assert.Contains("for MyMod-Extra.esm", output);
        }
    }

    [Fact]
    public void APartsMainIsStoredUncompressedWhenAsked()
    {
        // terrain (.btd), say: the modder's choice, as in the archives list
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra.Replace("\"Assets-Extra\"", "\"Assets-Extra\", \"compression\": \"none\"")));
        using (t)
        {
            File.Delete(Mod(t, "dist", "MyMod-Patch.esm"));
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.Contains("-compression=None", env.Execs.Single(e => e.Arguments.Contains("MyMod-Extra - Main.ba2")).Arguments);
            Assert.DoesNotContain("-compression", env.Execs.Single(e => e.Arguments.Contains("MyMod-Extra - Textures.ba2")).Arguments);
            Assert.True(RunApp(env, out output, "validate", sfmod) == ExitCodes.Ok, output);
            Assert.Contains("1 texture(s) (Main is packed uncompressed)", output);
        }
    }

    [Fact]
    public void APartsScriptsAreStoredUncompressedWhenAskedWithTexturesOnly()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra.Replace("\"Assets-Extra\"", "\"Assets-Extra\", \"compression\": \"none\""), XboxOn));
        using (t)
        {
            File.Delete(Mod(t, "dist", "MyMod-Patch.esm"));
            Directory.Delete(Mod(t, "Assets-Extra", "Meshes"), true);
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            foreach (var kind in new[] { "", "_xbox" })
                Assert.EndsWith(" -compression=None -q", env.Execs.Single(e => e.Arguments.Contains($"MyMod-Extra - Main{kind}.ba2")).Arguments);
            Assert.True(RunApp(env, out output, "validate", sfmod) == ExitCodes.Ok, output);
            Assert.Contains("(Main is packed uncompressed)", output);
        }
    }

    [Fact]
    public void EachPartsZipHoldsItsOwnFilesAndArchives()
    {
        var json = Json(OwnExtra + ", " + OwnPatch, "\n  \"zip\": { \"files\": { \"README.md\": \"README-{name}.md\" } },");
        var (t, sfmod, game, env) = SetupOwn(json);
        using (t)
        {
            t.File(Path.Combine("mod", "README.md"), "main readme");
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "zip", sfmod));
            Assert.Contains("there is no \"MyMod-Extra - Main.ba2\"", output);
            Assert.True(RunApp(env, out output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            File.Delete(Mod(t, "dist", "MyMod-Extra - Textures.ba2"));
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out output, "zip", sfmod));
            Assert.Contains("there is no \"MyMod-Extra - Textures.ba2\"", output);
            Assert.Contains("has loose textures", output);
            Assert.True(RunApp(env, out output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.True(RunApp(env, out output, "zip", sfmod) == ExitCodes.Ok, output);
            Assert.Equal(new[] { "MyMod - Main.ba2", "MyMod.esm", "README-MyMod.md" }, Names(Mod(t, "MyMod-0.1.0.zip")));
            Assert.Equal(new[] { "MyMod-Extra - Main.ba2", "MyMod-Extra - Textures.ba2", "MyMod-Extra.esm", "README-MyMod-Extra.md" }, Names(Mod(t, "MyMod-Extra-0.1.0.zip")));
            Assert.Equal(new[] { "Docs/MyMod-0.1.0.md", "MyMod-Patch - Main.ba2", "MyMod-Patch.esm" }, Names(Mod(t, "MyMod-Patch-0.1.0.zip")));

            Assert.True(RunApp(env, out output, "validate", sfmod) == ExitCodes.Ok, output);
            Assert.Contains("part:     MyMod-Extra.esm (archives \"MyMod-Extra - Main.ba2\" and \"MyMod-Extra - Textures.ba2\")", output);
            Assert.Contains($"          assets from {Mod(t, "Assets-Extra")}: 1 general file(s), 1 texture(s)", output);
            Assert.Contains("holds MyMod.esm, MyMod - Main.ba2, README-MyMod.md, and the other", output);
            Assert.Contains("holds MyMod-Extra.esm, MyMod-Extra - Main.ba2, MyMod-Extra - Textures.ba2, README-MyMod-Extra.md, and a copy", output);

            File.Delete(Mod(t, "Docs", "Extra.md"));
            Assert.Contains(Load(sfmod, out _), x => x.Field == "parts[0].files[\"Docs/Extra.md\"]" && x.Problem.Contains("isn't there"));
        }
    }

    [Fact]
    public void OneZipForAllHoldsThePartsFilesToo()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra, "\n  \"zip\": { \"split\": false },"));
        using (t)
        {
            File.Delete(Mod(t, "dist", "MyMod-Patch.esm"));
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.True(RunApp(env, out output, "zip", sfmod) == ExitCodes.Ok, output);
            Assert.Equal(new[] { "MyMod - Main.ba2", "MyMod-Extra - Main.ba2", "MyMod-Extra - Textures.ba2", "MyMod-Extra.esm", "MyMod.esm", "README-MyMod-Extra.md" }, Names(Mod(t, "MyMod-0.1.0.zip")));
        }
    }

    [Fact]
    public void APartsOwnLicenseReplacesTheCopyOfThatName()
    {
        var part = OwnPatch.Replace("\"Docs/Patch.md\": ", "\"Docs/LICENSE\": \"LICENSE-{plugin}.txt\", \"Docs/Patch.md\": ");
        var (t, sfmod, game, env) = SetupOwn(Json(part, "\n  \"zip\": { \"files\": { \"LICENSE\": \"LICENSE-{name}.txt\" } },"));
        using (t)
        {
            t.File(Path.Combine("mod", "LICENSE"), "the mod's license");
            t.File(Path.Combine("mod", "Docs", "LICENSE"), "the part's license");
            File.Delete(Mod(t, "dist", "MyMod-Extra.esm"));
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.True(RunApp(env, out output, "zip", sfmod) == ExitCodes.Ok, output);
            using var z = ZipFile.OpenRead(Mod(t, "MyMod-Patch-0.1.0.zip"));
            using var r = new StreamReader(z.GetEntry("LICENSE-MyMod-Patch.txt")!.Open());
            Assert.Equal("the part's license", r.ReadToEnd());
        }
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void OneNameInTwoListsIsReported(string split, bool warningOnly)
    {
        // README-{name}.md copied from zip.files into a part's files names the main README again
        var part = "{ \"plugin\": \"MyMod-Patch.esm\", \"files\": { \"Docs/Patch.md\": \"README-{name}.md\" } }";
        var (t, sfmod, _, _) = SetupOwn(Json(part, $"\n  \"zip\": {{ \"split\": {split}, \"files\": {{ \"Docs/Extra.md\": \"README-{{name}}.md\" }} }},"));
        using (t)
        {
            var x = Assert.Single(Load(sfmod, out _));
            Assert.Equal("parts[0].files", x.Field);
            Assert.Equal(warningOnly, x.IsWarning);
            Assert.Contains("\"README-MyMod.md\" is also in zip.files", x.Problem);
            Assert.Contains("README-{plugin}.md", x.Fix);
        }
    }

    [Theory]
    [InlineData("\"assets\": { \"source\": \"Nope\" }", "", "parts[0].assets.source", "isn't there")]
    [InlineData("\"assets\": { \"source\": \"dist\" }", "", "parts[0].assets.source", "is, holds or is inside dist")]
    [InlineData("\"assets\": { \"source\": \"Scripts\" }", "", "parts[0].assets.source", "script source folder")]
    [InlineData("\"assets\": { \"source\": \"Assets-Extra\" }", "\n \"assets\": { \"source\": \"Assets-Extra\" },", "parts[0].assets.source", "is, holds or is inside assets.source")]
    [InlineData("\"assets\": { \"source\": \"Assets-Patch\" }", "\n \"xbox\": true,", "parts[0].assets.source (Sound/FX/Click.wem)", "play silent on Xbox")]
    [InlineData("\"assets\": { \"source\": \"Docs\" }", "", "parts[0].assets.source (Extra.md)", "at the top of the assets folder")]
    [InlineData("\"assets\": { \"source\": \"Assets-Extra\", \"xboxTextures\": \"X\" }", "", "parts[0].assets.xboxTextures", "isn't a field")]
    [InlineData("\"assets\": { \"source\": \"Assets-Extra\", \"compression\": \"zip\" }", "", "parts[0].assets.compression", "isn't a compression pack knows")]
    [InlineData("\"files\": [\"Docs/Extra.md\"]", "", "parts[0].files", "not an object")]
    [InlineData("\"files\": { \"Docs/Extra.md\": \"MyMod-Extra.esm\" }", "", "parts[0].files", "the build itself puts in the zip")]
    [InlineData("\"files\": { \"Docs/Extra.md\": \"Extra.ba2\" }", "", "parts[0].files[\"Docs/Extra.md\"]", "parts[0].files takes other files only")]
    public void BadPartFilesAreRefused(string more, string top, string field, string expected)
    {
        var (t, sfmod, _, _) = SetupOwn(Json("{ \"plugin\": \"MyMod-Extra.esm\", " + more + " }", top));
        using (t)
        {
            var problems = Load(sfmod, out var p);
            Assert.Null(p);
            Assert.True(problems.Any(x => !x.IsWarning && x.Field.Replace('\\', '/') == field && x.Problem.Contains(expected)), string.Join("\n", problems.Select(x => x.Format(sfmod))));
        }
    }

    [Fact]
    public void ATexturesArchiveAPartDoesntMakeIsNeverDeleted()
    {
        // without assets in the part, a builder's textures archive that zip.archives doesn't list stops zip, as before
        var (t, sfmod, game, env) = SetupOwn(Json(Patch));
        using (t)
        {
            File.Delete(Mod(t, "dist", "MyMod-Extra.esm"));
            t.File(Path.Combine("mod", "dist", "MyMod-Patch - Textures.ba2"), "the builder's own archive");
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.True(File.Exists(Mod(t, "dist", "MyMod-Patch - Textures.ba2")));
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out output, "zip", sfmod));
            Assert.Contains("doesn't make", output);
        }
    }

    // ---- a Creations set for each plugin (0.11.0)

    const string XboxOn = "\n  \"xbox\": true,";

    /// <summary>Everything in creations-out, with / between folders, without the made lists.</summary>
    static string[] CreationsFiles(TempDir t) =>
        Directory.GetFiles(Mod(t, "creations-out"), "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) != Common.MadeList)
            .Select(f => Path.GetRelativePath(Mod(t, "creations-out"), f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public void OnceAPartHasArchivesEachPluginGetsItsOwnCreationsSet()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra + ", " + Patch, XboxOn));
        using (t)
        {
            // twice: the second pack replaces what the first one made
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.True(RunApp(env, out output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.Equal(new[]
            {
                "MyMod-Extra/MyMod-Extra - Main.ba2", "MyMod-Extra/MyMod-Extra - Main_ps.ba2", "MyMod-Extra/MyMod-Extra - Main_xbox.ba2",
                "MyMod-Extra/MyMod-Extra - Textures.ba2", "MyMod-Extra/MyMod-Extra - Textures_ps.ba2", "MyMod-Extra/MyMod-Extra - Textures_xbox.ba2",
                "MyMod-Extra/MyMod-Extra.esm",
                "MyMod-Patch/MyMod-Patch.esm",
                "MyMod/MyMod - Main.ba2", "MyMod/MyMod - Main_ps.ba2", "MyMod/MyMod - Main_xbox.ba2", "MyMod/MyMod.esm",
            }, CreationsFiles(t));
            string Set(string name) => Fake.Ba2Text(Mod(t, "creations-out", "MyMod-Extra", name)).Replace('\\', '/');
            foreach (var kind in new[] { "", "_xbox", "_ps" })
            {
                Assert.Equal("Meshes/X/Lamp.nif\nScripts/MYMX/Gamma.pex", Set($"MyMod-Extra - Main{kind}.ba2"));
                Assert.Equal("Textures/X/Lamp.dds", Set($"MyMod-Extra - Textures{kind}.ba2"));
            }
            string Line(string archive) => env.Execs.Last(e => e.Arguments.Contains(archive)).Arguments;
            Assert.EndsWith(" -compression=XBox -q", Line("MyMod-Extra - Main_xbox.ba2"));
            Assert.EndsWith(" -format=DDS -compression=XBox -q", Line("MyMod-Extra - Textures_xbox.ba2"));
            Assert.Contains("copied   MyMod-Extra - Main.ba2 as MyMod-Extra - Main_ps.ba2", output);
            Assert.Contains("\"MyMod-Extra - Textures_xbox.ba2\" holds the PC-format textures", output);
            Assert.Contains("in the folders MyMod, MyMod-Extra, MyMod-Patch", output);

            // the zips never hold the console archives
            Assert.True(RunApp(env, out output, "zip", sfmod) == ExitCodes.Ok, output);
            Assert.Equal(new[] { "MyMod-Extra - Main.ba2", "MyMod-Extra - Textures.ba2", "MyMod-Extra.esm", "README-MyMod-Extra.md" }, Names(Mod(t, "MyMod-Extra-0.1.0.zip")));

            Assert.True(RunApp(env, out output, "validate", sfmod) == ExitCodes.Ok, output);
            Assert.Contains($"xbox:     yes, \"MyMod - Main_xbox.ba2\", \"MyMod - Main_ps.ba2\" in {Mod(t, "creations-out", "MyMod")}", output);
            Assert.Contains($"          \"MyMod-Extra - Main_xbox.ba2\", \"MyMod-Extra - Main_ps.ba2\", \"MyMod-Extra - Textures_xbox.ba2\", \"MyMod-Extra - Textures_ps.ba2\" in {Mod(t, "creations-out", "MyMod-Extra")}", output);
            Assert.Contains($"          MyMod-Patch.esm without archives in {Mod(t, "creations-out", "MyMod-Patch")}", output);
        }
    }

    [Fact]
    public void APartsMainStoredUncompressedStaysSoOnXbox()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra.Replace("\"Assets-Extra\"", "\"Assets-Extra\", \"compression\": \"none\""), XboxOn));
        using (t)
        {
            File.Delete(Mod(t, "dist", "MyMod-Patch.esm"));
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.EndsWith(" -compression=None -q", env.Execs.Single(e => e.Arguments.Contains("MyMod-Extra - Main_xbox.ba2")).Arguments);
            Assert.EndsWith(" -compression=XBox -q", env.Execs.Single(e => e.Arguments.Contains("MyMod - Main_xbox.ba2")).Arguments);
        }
    }

    [Fact]
    public void TheCreationsCommandOfAPartNamesTheFolderWithItsMaster()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra, XboxOn));
        using (t)
        {
            env.Vars["LOCALAPPDATA"] = t.Dir("appdata");
            env.Vars["XDG_DATA_HOME"] = Path.Combine(t.Path, "appdata");
            var vanilla = Path.Combine(game, "Tools", "ContentResources.zip");
            File.Delete(vanilla);
            using (var z = ZipFile.Open(vanilla, ZipArchiveMode.Create))
            using (var w = new StreamWriter(z.CreateEntry("Scripts/Source/Starfield_Papyrus_Flags.flg").Open()))
                w.Write("made-up flags");
            env.ExecResult = (exe, args, wd) =>
            {
                if (args.Contains(".flg")) return FakeCompiler(exe, args, wd);
                if (args.Contains("-c=")) return FakeArchive2(exe, args, wd);
                foreach (var name in new[] { "MyMod.esm", "MyMod-Extra.esm" }) File.WriteAllText(Mod(t, "dist", name), "made-up plugin");
                return new ProcessResult(0, "");
            };
            File.Delete(Mod(t, "dist", "MyMod-Patch.esm"));
            Assert.True(RunApp(env, out var output, "build", sfmod, "--game", game) == ExitCodes.Ok, output);
            // the part's own folder has no MyMod.esm, its master; the main plugin's needs no other folder
            Assert.Contains($"Run: sf-mod-check release \"{Mod(t, "creations-out", "MyMod")}\" --profile creations and "
                + $"sf-mod-check release \"{Mod(t, "creations-out", "MyMod-Extra")}\" --profile creations --masters-dir \"{Mod(t, "dist")}\"", output);
        }
    }

    [Fact]
    public void AFileOfTheUsersInAPluginsSetStopsPack()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra + ", " + Patch, XboxOn));
        using (t)
        {
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            var mine = t.File(Path.Combine("mod", "creations-out", "MyMod-Extra", "description draft.txt"), "the user's");
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out output, "pack", sfmod, "--game", game));
            Assert.Contains($"holds \"MyMod-Extra{Path.DirectorySeparatorChar}description draft.txt\", which sf-mod-build didn't make", output);
            Assert.True(File.Exists(mine));
            Assert.Equal(13, CreationsFiles(t).Length);   // nothing was deleted
            File.Delete(mine);
            // a folder that no build made is the user's, as before
            t.Dir(Path.Combine("mod", "creations-out", "Notes"));
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out output, "pack", sfmod, "--game", game));
            Assert.Contains("holds \"Notes\" (a folder), which sf-mod-build didn't make", output);
        }
    }

    /// <summary>A file of dist's that is no plugin or archive goes into the main plugin's set, so a file of that name
    /// beside the sets is the user's, and one in the main set is about to be replaced.</summary>
    [Fact]
    public void WithASetPerPluginDistsOtherFilesAreExpectedOnlyInTheMainSet()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra + ", " + Patch, XboxOn));
        using (t)
        {
            t.File(Path.Combine("mod", "dist", "notes.txt"), "the builder's");
            var mine = t.File(Path.Combine("mod", "creations-out", "notes.txt"), "the user's");
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "pack", sfmod, "--game", game));
            Assert.Contains("holds \"notes.txt\", which sf-mod-build didn't make", output);
            Assert.Equal("the user's", File.ReadAllText(mine));
            File.Delete(mine);
            Assert.True(RunApp(env, out output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            t.File(Path.Combine("mod", "dist", "more.txt"), "the builder's");
            t.File(Path.Combine("mod", "creations-out", "MyMod", "more.txt"), "an old copy");
            Assert.True(RunApp(env, out output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.Equal("the builder's", File.ReadAllText(Mod(t, "creations-out", "MyMod", "more.txt")));
        }
    }

    /// <summary>Only creations-out's made list makes a folder a plugin's set: one of the user's with a plugin's name
    /// (a copy of the last upload) stops pack, though its files have the mod's own names.</summary>
    [Theory]
    [InlineData("MyMod", "MyMod.esm")]
    [InlineData("MyMod-Extra", "MyMod-Extra - Main_xbox.ba2")]
    public void AFolderOfTheUsersWithAPluginsNameStopsPack(string folder, string name)
    {
        // the mod was packed as one set before its part got scripts
        var (t, sfmod, game, env) = SetupOwn(Json("{ \"plugin\": \"MyMod-Extra.esm\" }, " + Patch, XboxOn));
        using (t)
        {
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            var before = CreationsFiles(t);
            var mine = t.File(Path.Combine("mod", "creations-out", folder, name), "the last upload");
            File.WriteAllText(sfmod, Json(OwnExtra + ", " + Patch, XboxOn));
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out output, "pack", sfmod, "--game", game));
            Assert.Contains($"holds \"{folder}\" (a folder), which sf-mod-build didn't make", output);
            Assert.Equal("the last upload", File.ReadAllText(mine));
            Assert.Equal(before.Length + 1, CreationsFiles(t).Length);   // nothing was deleted
        }
    }

    [Fact]
    public void TheSetsFoldersComeAndGoWithThePartsArchives()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra + ", " + Patch, XboxOn));
        using (t)
        {
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            var split = CreationsFiles(t);
            File.WriteAllText(sfmod, Json("{ \"plugin\": \"MyMod-Extra.esm\" }, " + Patch, XboxOn));
            foreach (var old in Directory.GetFiles(Mod(t, "dist"), "MyMod-Extra - *.ba2")) File.Delete(old);
            Assert.True(RunApp(env, out output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.Empty(Directory.GetDirectories(Mod(t, "creations-out")));
            Assert.Equal(new[] { "MyMod - Main.ba2", "MyMod - Main_ps.ba2", "MyMod - Main_xbox.ba2", "MyMod-Extra.esm", "MyMod-Patch.esm", "MyMod.esm" }, CreationsFiles(t));
            // and back: the one set's files at the top go
            File.WriteAllText(sfmod, Json(OwnExtra + ", " + Patch, XboxOn));
            Assert.True(RunApp(env, out output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.Equal(split, CreationsFiles(t));
        }
    }

    [Fact]
    public void WithNothingToPackThePartsOldCreationsArchivesGo()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra + ", " + Patch, XboxOn));
        using (t)
        {
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            var json = Json("{ \"plugin\": \"MyMod-Extra.esm\" }, " + Patch, XboxOn);
            File.WriteAllText(sfmod, Regex.Replace(json, " *\"scripts\": \\{ \"source\".*\n", ""));
            Assert.True(RunApp(env, out output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.Contains("nothing to pack", output);
            Assert.Equal(new[] { "MyMod-Extra/MyMod-Extra.esm", "MyMod-Patch/MyMod-Patch.esm", "MyMod/MyMod.esm" }, CreationsFiles(t));
        }
    }

    [Fact]
    public void OnlyThePartsHaveArchives()
    {
        var json = Regex.Replace(Json(OwnExtra.Replace("[\"MYMX\"]", "[\"MYMX\"], \"source\": \"Scripts/Source\""), XboxOn), " *\"scripts\": \\{ \"source\".*\n", "");
        var (t, sfmod, game, env) = SetupOwn(json);
        using (t)
        {
            File.Delete(Mod(t, "dist", "MyMod-Patch.esm"));
            Assert.True(RunApp(env, out var output, "validate", sfmod) == ExitCodes.Ok, output);
            Assert.Contains($"xbox:     yes, MyMod.esm without archives in {Mod(t, "creations-out", "MyMod")}", output);
            Assert.True(RunApp(env, out output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.Equal(7, CreationsFiles(t).Count(f => f.StartsWith("MyMod-Extra/", StringComparison.Ordinal)));
            Assert.Equal("MyMod/MyMod.esm", Assert.Single(CreationsFiles(t), f => !f.StartsWith("MyMod-Extra/", StringComparison.Ordinal)));
        }
    }

    [Fact]
    public void AConsoleArchiveAPartDoesntMakeIsNeverDeleted()
    {
        // the patch has no scripts or loose files, so no build made this archive: pack stops and names it
        var (t, sfmod, game, env) = SetupOwn(Json(Patch, XboxOn));
        using (t)
        {
            File.Delete(Mod(t, "dist", "MyMod-Extra.esm"));
            foreach (var name in new[] { "MyMod-Patch - Main_xbox.ba2", "MyMod-Patch - Textures_ps.ba2" })
            {
                var mine = t.File(Path.Combine("mod", "creations-out", name), "the user's own archive");
                Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "pack", sfmod, "--game", game));
                Assert.Contains($"holds \"{name}\", which sf-mod-build didn't make", output);
                Assert.Equal("the user's own archive", File.ReadAllText(mine));
                File.Delete(mine);
            }
        }
    }

    [Fact]
    public void ALooseCopyOfAnotherArchivesScriptIsAWarning()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra + ", " + OwnPatch));
        using (t)
        {
            var old = t.File(Path.Combine("mod", "Assets-Extra", "scripts", "mym", "alpha.pex"), "an old build");
            var gamma = t.File(Path.Combine("mod", "Assets-Patch", "Scripts", "MYMX", "Gamma.pex"), "an old build");
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.Equal(2, output.Split('\n').Count(l => l.StartsWith("WARNING")));
            Assert.Contains($"WARNING  {old} goes into \"MyMod-Extra - Main.ba2\", and \"MyMod - Main.ba2\" holds the same file (from {Mod(t, ".build", "stage", "Scripts", "MYM", "Alpha.pex")})", output);
            Assert.Contains($"WARNING  {gamma} goes into \"MyMod-Patch - Main.ba2\", and \"MyMod-Extra - Main.ba2\" holds the same file", output);
        }
    }

    [Fact]
    public void ALooseCopyOfTheMainPluginsVoiceFileIsAWarning()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra + ", " + OwnPatch, "\n  \"voice\": { \"source\": \"Voice\" },"));
        using (t)
        {
            t.Dir(Path.Combine("mod", "Voice"));
            var line = Path.Combine("Sound", "Voice", "MyMod.esm", "npcfmyvoice", "0001A2B3.wem");
            var made = t.File(Path.Combine("mod", ".build", "voice", "data", line), "a new take");
            var old = t.File(Path.Combine("mod", "Assets-Patch", line), "an old take");
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.Contains($"WARNING  {old} goes into \"MyMod-Patch - Main.ba2\", and \"MyMod - Main.ba2\" holds the same file (from {made})", Assert.Single(output.Split('\n'), l => l.StartsWith("WARNING")));
        }
    }

    /// <summary>pack skips the folder that holds zip.folder when it looks for files of the user's, so zip.folder may not
    /// be in the folder of a plugin's own set, which pack writes into.</summary>
    [Theory]
    [InlineData("creations-out/MyMod", "MyMod")]
    [InlineData("creations-out/MyMod/zips", "MyMod")]
    [InlineData("creations-out/MyMod-Extra/zips", "MyMod-Extra")]
    public void AZipFolderInAPluginsCreationsSetIsRefused(string zipFolder, string set)
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra + ", " + Patch, XboxOn + $"\n  \"zip\": {{ \"folder\": \"{zipFolder}\" }},"));
        using (t)
        {
            var mine = t.File(Path.Combine("mod", "creations-out", set, set + ".esm"), "the last upload");
            foreach (var step in new[] { new[] { "pack", sfmod, "--game", game }, new[] { "validate", sfmod } })
            {
                Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, step));
                Assert.Contains($"PROBLEM: {sfmod}: zip.folder: it is ", output);
                Assert.Contains($"{Mod(t, "creations-out", set)}, where pack makes the Creations set of {set}.esm", output);
            }
            Assert.Equal("the last upload", File.ReadAllText(mine));
            Assert.Single(CreationsFiles(t));
            Assert.Equal(3, Directory.GetFiles(Mod(t, "dist")).Length);   // and nothing was packed
        }
    }

    [Fact]
    public void AZipFolderThatIsALinkInAPluginsPlaceIsRefused()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra + ", " + Patch, XboxOn + "\n  \"zip\": { \"folder\": \"creations-out/MyMod\" },"));
        using (t)
        {
            var outside = t.Dir("outside");
            t.Dir(Path.Combine("mod", "creations-out"));
            AssetsTests.Link(Mod(t, "creations-out", "MyMod"), outside);
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "pack", sfmod, "--game", game));
            Assert.Contains($"PROBLEM: {sfmod}: zip.folder: it is ", output);
            Assert.Empty(Directory.GetFileSystemEntries(outside));
        }
    }

    /// <summary>Only the folder of a plugin's own set is refused, and only when there is a set per plugin.</summary>
    [Theory]
    [InlineData("creations-out", true)]
    [InlineData("creations-out/zips", true)]
    [InlineData("creations-out/MyMod", false)]
    public void AnyOtherZipFolderInCreationsOutStays(string zipFolder, bool setPerPlugin)
    {
        var (t, sfmod, game, env) = SetupOwn(Json(setPerPlugin ? OwnExtra + ", " + Patch : Patch, XboxOn + $"\n  \"zip\": {{ \"folder\": \"{zipFolder}\" }},"));
        using (t)
        {
            if (!setPerPlugin) File.Delete(Mod(t, "dist", "MyMod-Extra.esm"));
            for (var i = 0; i < 2; i++)
            {
                Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
                Assert.True(RunApp(env, out output, "zip", sfmod) == ExitCodes.Ok, output);
            }
            Assert.True(File.Exists(Path.Combine(Mod(t), zipFolder, "MyMod-0.1.0.zip")));
        }
    }

    /// <summary>The other way round: the main mod's assets hold an old copy of a script that a part's archive gets.</summary>
    [Fact]
    public void ALooseCopyOfAPartsScriptInTheMainAssetsIsAWarning()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra, "\n  \"assets\": { \"source\": \"Assets\" },"));
        using (t)
        {
            t.File(Path.Combine("mod", "Assets", "Meshes", "X", "Door.nif"), "mesh");
            var old = t.File(Path.Combine("mod", "Assets", "scripts", "mymx", "gamma.pex"), "an old build");
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.Contains($"WARNING  {old} goes into \"MyMod - Main.ba2\", and \"MyMod-Extra - Main.ba2\" holds the same file (from {Mod(t, ".build", "stage", "parts", "MyMod-Extra", "Scripts", "MYMX", "Gamma.pex")}), so the game uses only one of them. Fix: remove it from {Mod(t, "Assets")}",
                Assert.Single(output.Split('\n'), l => l.StartsWith("WARNING")));
        }
    }

    /// <summary>Two files with one name in a zip: the fix names the list the extra one is in.</summary>
    [Theory]
    [InlineData("", "Notes.txt", "give the parts[0].files entry in ")]
    [InlineData(", \"files\": { \"Docs/Patch.md\": \"notes.txt\" }", "README-{plugin}.md", "give the zip.files entry in ")]
    public void AClashWithAFileOfDistNamesItsList(string zipFiles, string partName, string fix)
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra.Replace("README-{plugin}.md", partName), $"\n  \"zip\": {{ \"split\": false{zipFiles} }},"));
        using (t)
        {
            File.Delete(Mod(t, "dist", "MyMod-Patch.esm"));
            t.File(Path.Combine("mod", "dist", "Notes.txt"), "the builder's");
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out output, "zip", sfmod));
            Assert.Contains("two files would both be \"Notes.txt\" in the zip", output);
            Assert.Contains($"Fix: {fix}{sfmod} another name, or remove the extra file from dist", output);
        }
    }

    /// <summary>validate can't see what the builder writes into dist, so zip warns when a part's file has the name of one.</summary>
    [Fact]
    public void AFileOfDistWithTheNameOfAPartsFileIsAWarning()
    {
        var (t, sfmod, game, env) = SetupOwn(Json(OwnExtra.Replace("README-{plugin}.md", "notes.txt") + ", " + Patch));
        using (t)
        {
            var mine = t.File(Path.Combine("mod", "dist", "Notes.txt"), "the builder's");
            Assert.True(RunApp(env, out var output, "pack", sfmod, "--game", game) == ExitCodes.Ok, output);
            Assert.True(RunApp(env, out output, "zip", sfmod) == ExitCodes.Ok, output);
            Assert.Contains($"WARNING  MyMod-0.1.0.zip and MyMod-Extra-0.1.0.zip both hold \"Notes.txt\" ({mine} and {Mod(t, "Docs", "Extra.md")}), so with both installed, one replaces the other. Fix: give the parts[0].files entry in {sfmod} another name",
                Assert.Single(output.Split('\n'), l => l.StartsWith("WARNING")));
            Assert.Contains("Notes.txt", Names(Mod(t, "MyMod-0.1.0.zip")));
            Assert.Contains("notes.txt", Names(Mod(t, "MyMod-Extra-0.1.0.zip")));
        }
    }
}
