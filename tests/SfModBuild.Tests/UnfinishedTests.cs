using Xunit;

namespace SfModBuild.Tests;

// 0.12.1: pack, zip and kit run by themselves after a failed or killed plugin step took the plugin it left and ended OK
public partial class PluginPackTests
{
    const string AfterPluginAndKit = "\"steps\": { \"afterPlugin\": [[\"python\", \"patch.py\", \"{dist}\"]] }, \"kit\": { \"nexus\": { \"texts\": [\"store.txt\"] } }";

    static (TempDir T, string Sfmod, string Game, FakeHostEnv Env) SetupUnfinished()
    {
        var (t, sfmod, game, env) = Setup(WithSteps(AfterPluginAndKit));
        CompiledScripts(t);
        t.File(Path.Combine("bin", Fake.ExeName("python")));
        t.File(Path.Combine("mod", "store.txt"), "made-up text");
        env.Vars["SOURCE_DATE_EPOCH"] = "1796119200";
        return (t, sfmod, game, env);
    }

    /// <summary>A builder that writes the plugin and an .ini, a step that patches the plugin, and an Archive2 that makes
    /// a whole archive. how: "good"; "builder" (it writes both, then exits 1); "empties" (the same, but it empties dist
    /// first); "step" (the step exits 1 after its patch). written is called once the builder or the step has written.</summary>
    static Func<string, string, string, ProcessResult> Steered(TempDir t, string how, Action<string>? written = null) => (exe, _, _) =>
    {
        var plugin = Mod(t, "dist", "MyMod.esm");
        switch (Path.GetFileNameWithoutExtension(exe).ToLowerInvariant())
        {
            case "dotnet":
                if (how == "empties") foreach (var f in Directory.GetFiles(Mod(t, "dist"))) File.Delete(f);
                File.WriteAllText(plugin, how is "builder" or "empties" ? "rejected" : "good");
                File.WriteAllText(Mod(t, "dist", "MyMod.ini"), "made-up ini");
                written?.Invoke("builder");
                return new ProcessResult(how is "builder" or "empties" ? 1 : 0, "");
            case "python":
                File.AppendAllText(plugin, " and patched");
                File.WriteAllText(Mod(t, "dist", "MyMod_step.txt"), "made by the step");
                written?.Invoke("step");
                return new ProcessResult(how == "step" ? 1 : 0, "");
            case "archive2":
                File.WriteAllText(Mod(t, "dist", "MyMod - Main.ba2"), Fake.Ba2("made-up"));
                return new ProcessResult(0, "");
            default:
                return new ProcessResult(0, "");
        }
    };

    static void RunOk(FakeHostEnv env, params string[] args)
    {
        var code = RunApp(env, out var output, args);
        Assert.True(code == ExitCodes.Ok, output);
    }

    /// <summary>plugin, pack and zip, all OK. Returns the zip's SHA-256.</summary>
    static string GoodBuild(TempDir t, string sfmod, string game, FakeHostEnv env)
    {
        env.ExecResult = Steered(t, "good");
        RunOk(env, "plugin", sfmod, "--game", game);
        RunOk(env, "pack", sfmod, "--game", game);
        RunOk(env, "zip", sfmod);
        return Zip.Sha256(Mod(t, "MyMod-0.1.0.zip"));
    }

    static void AssertRefusedUntilPluginEndsOk(TempDir t, string sfmod, string game, FakeHostEnv env, string tested)
    {
        var mark = Mod(t, "dist", Common.UnfinishedFile);
        Assert.True(File.Exists(mark));
        env.Execs.Clear();
        env.ExecResult = Steered(t, "good");
        var kit = new[] { "kit", sfmod, "--site", "nexus", "--tested", tested, "--out", Mod(t, "up") };
        foreach (var (command, said) in new[] { (new[] { "pack", sfmod, "--game", game }, "CANNOT PACK"), (new[] { "zip", sfmod }, "CANNOT ZIP"), (kit, "CANNOT MAKE THE KIT") })
        {
            var code = RunApp(env, out var refused, command);
            Assert.True(code == ExitCodes.BadInput, refused);
            Assert.Contains($"RESULT: {said} (the last plugin step didn't end OK", refused);
            Assert.Contains(mark, refused);
            Assert.Contains("run sf-mod-build plugin until it ends OK", refused);
        }
        Assert.DoesNotContain(env.Execs, x => x.Exe.EndsWith("Archive2.exe"));
        Assert.Equal(tested, Zip.Sha256(Mod(t, "MyMod-0.1.0.zip")));
        Assert.False(Directory.Exists(Mod(t, "up")));

        // the author deletes nothing by hand: the same steps again clear it, and the same files give the same zip
        Assert.Equal(tested, GoodBuild(t, sfmod, game, env));
        RunOk(env, kit);
        Assert.False(File.Exists(mark));
        using var zip = System.IO.Compression.ZipFile.OpenRead(Mod(t, "MyMod-0.1.0.zip"));
        Assert.Equal(new[] { "MyMod - Main.ba2", "MyMod.esm", "MyMod.ini", "MyMod_step.txt" }, zip.Entries.Select(e => e.FullName));
    }

    [Theory]
    [InlineData("builder")]
    [InlineData("empties")]
    [InlineData("step")]
    public void PackZipAndKitRefuseWhatAFailedPluginStepLeft(string how)
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            var tested = GoodBuild(t, sfmod, game, env);
            env.ExecResult = Steered(t, how);
            Assert.Equal(ExitCodes.Failed, RunApp(env, out var output, "plugin", sfmod, "--game", game));
            // there is a plugin, so the result can't say that it wasn't built
            Assert.True(File.Exists(Mod(t, "dist", "MyMod.esm")));
            Assert.DoesNotContain("the plugin wasn't built", output);
            AssertRefusedUntilPluginEndsOk(t, sfmod, game, env, tested);
        }
    }

    // a killed run writes nothing more, so dist stays as it was then: no made list, and files only the builder or the
    // step can name
    [Theory]
    [InlineData("builder")]
    [InlineData("step")]
    public void PackZipAndKitRefuseWhatAKilledPluginStepLeft(string at)
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            var tested = GoodBuild(t, sfmod, game, env);
            var left = new Dictionary<string, byte[]>();
            env.ExecResult = Steered(t, "good", who =>
            {
                if (who == at) foreach (var f in Directory.GetFiles(Mod(t, "dist"))) left[f] = File.ReadAllBytes(f);
            });
            RunOk(env, "plugin", sfmod, "--game", game);
            foreach (var f in Directory.GetFiles(Mod(t, "dist"))) File.Delete(f);
            foreach (var (f, bytes) in left) File.WriteAllBytes(f, bytes);
            AssertRefusedUntilPluginEndsOk(t, sfmod, game, env, tested);
        }
    }

    [Fact]
    public void AFileTheUserPutInDistAfterAFailedPluginStepIsKept()
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            env.ExecResult = Steered(t, "builder");
            Assert.Equal(ExitCodes.Failed, RunApp(env, out _, "plugin", sfmod, "--game", game));
            var mine = t.File(Path.Combine("mod", "dist", "my notes.txt"), "the user's");
            env.ExecResult = Steered(t, "good");
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "plugin", sfmod, "--game", game));
            Assert.Contains("holds \"my notes.txt\", which", output);
            Assert.Equal("the user's", File.ReadAllText(mine));
            Assert.Equal("rejected", File.ReadAllText(Mod(t, "dist", "MyMod.esm")));
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out _, "zip", sfmod));
        }
    }

    [Fact]
    public void APluginStepThatStopsBeforeItChangesDistDoesntStopZip()
    {
        var (t, sfmod, game, env) = SetupUnfinished();
        using (t)
        {
            GoodBuild(t, sfmod, game, env);
            var mine = t.File(Path.Combine("mod", "dist", "my notes.txt"), "the user's");
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out _, "plugin", sfmod, "--game", game));
            File.Delete(mine);
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out _, "plugin", sfmod, "--game", t.Dir("no game here")));
            Assert.False(File.Exists(Mod(t, "dist", Common.UnfinishedFile)));
            RunOk(env, "zip", sfmod);
        }
    }

    [Fact]
    public void AMarkThatCantBeDeletedStopsPlugin()
    {
        if (!OperatingSystem.IsWindows()) return; // an open file blocks its delete only on Windows
        var (t, sfmod, game, env) = Setup();
        using (t)
        {
            FileStream? open = null;
            env.ExecResult = (exe, args, wd) =>
            {
                open = new FileStream(Mod(t, "dist", Common.UnfinishedFile), FileMode.Open, FileAccess.Read, FileShare.Read);
                return FakeDotnet(exe, args, wd);
            };
            var code = RunApp(env, out var output, "plugin", sfmod, "--game", game);
            open!.Dispose();
            Assert.Equal(ExitCodes.BadInput, code);
            Assert.Contains("can't be deleted", output);
            Assert.Single(output.Split('\n'), l => l.StartsWith("RESULT:"));
        }
    }

    [Fact]
    public void ALinkInTheMarksPlaceIsReplacedAndItsTargetKept()
    {
        var (t, sfmod, game, env) = Setup();
        using (t)
        {
            var target = t.File("outside.txt", "the user's");
            t.Dir(Path.Combine("mod", "dist"));
            var mark = Mod(t, "dist", Common.UnfinishedFile);
            try { File.CreateSymbolicLink(mark, target); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; } // this account can't make links; Linux tests it
            env.ExecResult = (_, _, _) => new ProcessResult(1, "");
            Assert.Equal(ExitCodes.Failed, RunApp(env, out _, "plugin", sfmod, "--game", game));
            Assert.Equal("the user's", File.ReadAllText(target));
            Assert.Null(new FileInfo(mark).LinkTarget);
        }
    }
}
