using Xunit;

namespace SfModBuild.Tests;

/// <summary>0.9.0: with check.movedRefs, check finds the older build of a made-up mod's zip by itself and passes it to
/// the checker with --moved-since: a spike is compared with the newest older build (a WARNING with a line for the test
/// notes), a release with the newest older release (--moved-as-problem, so a move fails it).</summary>
public class MovedRefsTests
{
    static string Json(string version, string zipName = "{name}-{version}.zip", string movedRefs = "true", string extra = "") => $$"""
        {
          "plugin": "MyMod.esm",
          "version": "{{version}}",
          "builder": { "prebuilt": "Original/MyMod.esm" },
          "zip": { "name": "{{zipName}}" },
          "check": { "movedRefs": {{movedRefs}}{{extra}} }
        }
        """;

    /// <summary>A made-up mod whose zip (and the older zips named) already sit in the mod folder, a fake game, and
    /// sf-mod-check on PATH.</summary>
    static (TempDir t, string sfmod, string game, FakeHostEnv env) Setup(string json, string current, params string[] older)
    {
        var t = new TempDir();
        t.File(Path.Combine("mod", "Original", "MyMod.esm"), "made-up plugin");
        var sfmod = t.File(Path.Combine("mod", "sfmod.json"), json);
        foreach (var z in older.Append(current)) t.File(Path.Combine("mod", z), "made-up zip");
        var game = Fake.Game(t, "game");
        t.Dir(Path.Combine("game", "Data"));
        var env = Fake.EnvWithPath(t, "sf-mod-check");
        env.Vars["LOCALAPPDATA"] = t.Dir("appdata");
        env.Vars["XDG_DATA_HOME"] = Path.Combine(t.Path, "appdata");
        return (t, sfmod, game, env);
    }

    static string Mod(TempDir t, string file) => Path.Combine(t.Path, "mod", file);

    static int RunApp(IHostEnv env, out string output, params string[] args)
    {
        var sw = new StringWriter();
        var code = App.Run(args, env, sw);
        output = sw.ToString();
        return code;
    }

    const string MovedWarning = "WARNING  [moved-ref] MyMod.esm: persistent reference 000822 MM_Marker (REFR) moved since MyMod-spike-0.1.1.zip: (0.00, 0.00, 0.00) -> (5.00, 0.00, 0.00), 5.00 m. A save that has seen it keeps its old place.\n";

    /// <summary>A fake checker that reports one moved reference when given --moved-since: a WARNING, or with
    /// --moved-as-problem a PROBLEM and exit 1.</summary>
    static ProcessResult FakeChecker(string exe, string args, string wd) =>
        !args.Contains("--moved-since") ? new ProcessResult(0, "RESULT: OK (0 problems, 0 to review, 0 warnings)\n")
        : args.Contains("--moved-as-problem")
            ? new ProcessResult(1, MovedWarning.Replace("WARNING ", "PROBLEM ") + "RESULT: FAIL (1 problems, 0 to review, 0 warnings)\n")
            : new ProcessResult(0, MovedWarning + "NOTE     [moved-ref] MyMod.esm: 3 persistent references compared, 1 moved\nRESULT: OK (0 problems, 0 to review, 1 warnings)\n");

    [Fact]
    public void ASpikeIsComparedWithTheNewestOlderBuildAndWarnsForTheTestNotes()
    {
        // 0.1.10 is newer than this build (0.1.2) and 0.1.0 older than 0.1.1, so 0.1.1 is the one; a part-like name and
        // another mod's zip don't count
        var (t, sfmod, game, env) = Setup(Json("0.1.2", "{name}-spike-{version}.zip"), "MyMod-spike-0.1.2.zip",
            "MyMod-spike-0.1.0.zip", "MyMod-spike-0.1.1.zip", "MyMod-spike-0.1.10.zip", "MyMod-0.0.9.zip", "MyMod-Extra-spike-0.1.1.zip", "OtherMod-spike-0.1.1.zip");
        using (t)
        {
            env.ExecResult = FakeChecker;
            var code = RunApp(env, out var output, "check", sfmod, "--game", game);
            Assert.True(code == ExitCodes.Ok, output);
            var (_, args, _) = Assert.Single(env.Execs);
            Assert.Equal($"release {Mod(t, "MyMod-spike-0.1.2.zip")} --data {Path.Combine(game, "Data")} --moved-since {Mod(t, "MyMod-spike-0.1.1.zip")}", args);
            Assert.Contains("moved references: comparing MyMod-spike-0.1.2.zip with MyMod-spike-0.1.1.zip", output);
            Assert.Contains("WARNING  1 persistent reference moved since MyMod-spike-0.1.1.zip", output);
            Assert.Contains("For the test notes", output);
            Assert.StartsWith("RESULT: OK", output.TrimEnd().Split('\n')[^1]);
        }
    }

    [Fact]
    public void ASpikeAfterAReleaseIsComparedWithThatRelease()
    {
        var (t, sfmod, game, env) = Setup(Json("0.2.1", "{name}-spike-{version}.zip"), "MyMod-spike-0.2.1.zip",
            "MyMod-spike-0.1.9.zip", "MyMod-0.2.0.zip");
        using (t)
        {
            env.ExecResult = FakeChecker;
            Assert.Equal(ExitCodes.Ok, RunApp(env, out var output, "check", sfmod, "--game", game));
            Assert.EndsWith($"--moved-since {Mod(t, "MyMod-0.2.0.zip")}", Assert.Single(env.Execs).Arguments);
        }
    }

    [Fact]
    public void AReleaseIsComparedWithTheLastReleaseAndAMoveFailsIt()
    {
        // the spike 0.1.5 is newer than the release 0.1.0, but players' saves come from the release
        var (t, sfmod, game, env) = Setup(Json("0.2.0"), "MyMod-0.2.0.zip", "MyMod-0.1.0.zip", "MyMod-spike-0.1.5.zip");
        using (t)
        {
            env.ExecResult = FakeChecker;
            Assert.Equal(ExitCodes.Failed, RunApp(env, out var output, "check", sfmod, "--game", game));
            Assert.EndsWith($"--moved-since {Mod(t, "MyMod-0.1.0.zip")} --moved-as-problem", Assert.Single(env.Execs).Arguments);
            Assert.Contains("a release: a move fails the check", output);
            Assert.Contains("PROBLEM  [moved-ref]", output);
            Assert.Contains("RESULT: FAILED", output);
        }
    }

    /// <summary>Code review round 5 (0.9.0): --moved-since came with sf-mod-check 0.31.0, so an older checker refuses
    /// it (exit 2); the RESULT names the version, and check's help says it too.</summary>
    [Fact]
    public void AnOlderCheckerThatRefusesMovedSinceIsNamed()
    {
        var (t, sfmod, game, env) = Setup(Json("0.2.0"), "MyMod-0.2.0.zip", "MyMod-0.1.0.zip");
        using (t)
        {
            env.ExecResult = (_, _, _) => new ProcessResult(2, "error: unknown option --moved-since\n");
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "check", sfmod, "--game", game));
            Assert.Contains("RESULT: CANNOT CHECK (the checker couldn't run, exit code 2; see its message above). Fix: what it says; check.movedRefs needs sf-mod-check 0.31.0 or later", output);
            env.ExecResult = (_, _, _) => new ProcessResult(2, "error: no such file\n");
            File.WriteAllText(sfmod, Json("0.2.0", movedRefs: "false"));
            RunApp(env, out var plain, "check", sfmod, "--game", game);
            Assert.DoesNotContain("0.31.0", plain);
        }
        Assert.Equal(0, RunApp(new FakeHostEnv(), out var help, "check", "--help"));
        Assert.Contains("needs sf-mod-check 0.31.0 or later", help);
    }

    [Fact]
    public void NoOlderBuildIsAWarningAndTheZipIsStillChecked()
    {
        var (t, sfmod, game, env) = Setup(Json("0.1.0"), "MyMod-0.1.0.zip", "MyMod-spike-0.0.9.zip");
        using (t)
        {
            env.ExecResult = FakeChecker;
            Assert.Equal(ExitCodes.Ok, RunApp(env, out var output, "check", sfmod, "--game", game));
            Assert.DoesNotContain("--moved-since", Assert.Single(env.Execs).Arguments);
            Assert.Contains("WARNING  moved references weren't checked for MyMod-0.1.0.zip: there is no older release", output);
        }
    }

    [Fact]
    public void TheValueOverridesTheZipName()
    {
        // "release" on a zip named spike, "spike" on a plain name
        var (t, sfmod, game, env) = Setup(Json("0.1.2", "{name}-spike-{version}.zip", "\"release\""), "MyMod-spike-0.1.2.zip", "MyMod-spike-0.1.1.zip");
        using (t)
        {
            env.ExecResult = FakeChecker;
            Assert.Equal(ExitCodes.Failed, RunApp(env, out _, "check", sfmod, "--game", game));
            Assert.EndsWith("--moved-as-problem", Assert.Single(env.Execs).Arguments);
            File.WriteAllText(sfmod, Json("0.1.2", movedRefs: "\"spike\""));
            t.File(Path.Combine("mod", "MyMod-0.1.2.zip"), "made-up zip");
            t.File(Path.Combine("mod", "MyMod-0.1.1.zip"), "made-up zip");
            env.Execs.Clear();
            Assert.Equal(ExitCodes.Ok, RunApp(env, out var output, "check", sfmod, "--game", game));
            Assert.EndsWith($"--moved-since {Mod(t, "MyMod-0.1.1.zip")}", Assert.Single(env.Execs).Arguments);
            Assert.Contains("For the test notes", output);
        }
    }

    /// <summary>Code review round 6 (0.9.0): older builds are told apart by name only, so a zip checked as a spike by
    /// "spike" whose name has no spike word gets a WARNING: a later release would take it for a release.</summary>
    [Fact]
    public void ASpikeValueOnAZipNamedLikeAReleaseIsWarned()
    {
        var (t, sfmod, game, env) = Setup(Json("0.2.9", movedRefs: "\"spike\""), "MyMod-0.2.9.zip", "MyMod-0.2.0.zip");
        using (t)
        {
            env.ExecResult = FakeChecker;
            Assert.Equal(ExitCodes.Ok, RunApp(env, out var output, "check", sfmod, "--game", game));
            Assert.Contains("WARNING  MyMod-0.2.9.zip is checked as a spike (check.movedRefs \"spike\"), but its name has no word spike, so the check of a later release takes it for a release and compares with it, not with the release players have. Fix: put spike in zip.name", output);
            File.WriteAllText(sfmod, Json("0.2.9", "{name}-spike-{version}.zip", "\"spike\""));
            t.File(Path.Combine("mod", "MyMod-spike-0.2.9.zip"), "made-up zip");
            RunApp(env, out var named, "check", sfmod, "--game", game);
            Assert.DoesNotContain("has no word spike", named);
        }
    }

    [Fact]
    public void MovedSinceInTheArgsWinsAndFalseTurnsItOff()
    {
        var (t, sfmod, game, env) = Setup(Json("0.1.2", extra: ", \"args\": [\"--moved-since\", \"D:/Old/MyMod-0.1.0.zip\"]"), "MyMod-0.1.2.zip", "MyMod-0.1.1.zip");
        using (t)
        {
            env.ExecResult = FakeChecker;
            RunApp(env, out var output, "check", sfmod, "--game", game);
            Assert.EndsWith("--moved-since D:/Old/MyMod-0.1.0.zip", Assert.Single(env.Execs).Arguments);
            Assert.Contains("check.args gives --moved-since", output);
            File.WriteAllText(sfmod, Json("0.1.2", movedRefs: "false"));
            env.Execs.Clear();
            Assert.Equal(ExitCodes.Ok, RunApp(env, out output, "check", sfmod, "--game", game));
            Assert.DoesNotContain("--moved-since", Assert.Single(env.Execs).Arguments);
            Assert.DoesNotContain("moved references", output);
        }
    }

    [Fact]
    public void APartZipIsComparedWithThePartOfTheMainZipsOlderBuild()
    {
        // code review round 2: a part zip's name has no spike word, so the spike 0.2.9's part looks like a release.
        // The release 0.3.0's part is compared with the part of the release 0.2.0 that its main zip is compared with
        const string json = """
            {
              "plugin": "MyMod.esm",
              "version": "0.3.0",
              "builder": { "project": "Builder", "args": ["{data}", "{dist}"] },
              "parts": [ { "plugin": "MyMod-Extra.esm" } ],
              "check": { "movedRefs": true }
            }
            """;
        var (t, sfmod, game, env) = Setup(json, "MyMod-0.3.0.zip", "MyMod-Extra-0.3.0.zip",
            "MyMod-0.2.0.zip", "MyMod-Extra-0.2.0.zip", "MyMod-spike-0.2.9.zip", "MyMod-Extra-0.2.9.zip");
        using (t)
        {
            t.File(Path.Combine("mod", "Builder", "Builder.csproj"), "<Project />");
            env.ExecResult = FakeChecker;
            RunApp(env, out var output, "check", sfmod, "--game", game);
            Assert.True(env.Execs.Count == 2, output);
            Assert.EndsWith($"--moved-since {Mod(t, "MyMod-0.2.0.zip")} --moved-as-problem", env.Execs[0].Arguments);
            Assert.EndsWith($"--moved-since {Mod(t, "MyMod-Extra-0.2.0.zip")} --moved-as-problem", env.Execs[1].Arguments);

            // an older build without the part (the part is new): the part zip isn't compared, with a WARNING
            File.Delete(Mod(t, "MyMod-Extra-0.2.0.zip"));
            env.Execs.Clear();
            RunApp(env, out output, "check", sfmod, "--game", game);
            Assert.DoesNotContain("--moved-since", env.Execs[1].Arguments);
            Assert.Contains("WARNING  moved references weren't checked for MyMod-Extra-0.3.0.zip: MyMod-0.2.0.zip, the older build of the main zip, has no MyMod-Extra-0.2.0.zip beside it", output);
        }
    }

    [Theory]
    [InlineData("\"sometimes\"", "isn't a value it takes")]
    [InlineData("1", "not true, false")]
    public void ABadValueIsAProblem(string value, string expected)
    {
        var (t, sfmod, _, _) = Setup(Json("0.1.0", movedRefs: value), "MyMod-0.1.0.zip");
        using (t)
        {
            Assert.Equal(ExitCodes.BadInput, RunApp(new FakeHostEnv(), out var output, "validate", sfmod));
            Assert.Contains("check.movedRefs", output);
            Assert.Contains(expected, output);
        }
    }

    /// <summary>validate shows what a build would use, so its check line says whether moved references are compared.</summary>
    [Theory]
    [InlineData("true", "moved references compared (a zip named with spike is a spike)")]
    [InlineData("\"spike\"", "moved references compared (as a spike)")]
    [InlineData("\"release\"", "moved references compared (as a release)")]
    [InlineData("false", null)]
    public void ValidateNamesTheMovedReferenceCompare(string value, string? expected)
    {
        var (t, sfmod, _, _) = Setup(Json("0.1.0", movedRefs: value), "MyMod-0.1.0.zip");
        using (t)
        {
            Assert.Equal(ExitCodes.Ok, RunApp(new FakeHostEnv(), out var output, "validate", sfmod));
            var line = output.Split('\n').Single(l => l.StartsWith("check:", StringComparison.Ordinal));
            if (expected == null) Assert.DoesNotContain("moved", line);
            else Assert.Contains(expected, line);
        }
    }

    [Theory]
    [InlineData("MyMod-spike-0.1.0.zip", "MyMod", true, "MyMod-0.1.0.zip")]
    [InlineData("MyMod_Spike_0.1.0.zip", "MyMod", true, "MyMod_0.1.0.zip")]
    [InlineData("spike-MyMod-0.1.0.zip", "MyMod", true, "MyMod-0.1.0.zip")]
    [InlineData("MyMod-0.1.0.zip", "MyMod", false, null)]
    [InlineData("SpikeTrap-0.1.0.zip", "SpikeTrap", false, null)]     // the mod's own name doesn't count
    [InlineData("MyMod-spiked-0.1.0.zip", "MyMod", false, null)]      // only the whole word
    public void SpikeNames(string file, string mod, bool spike, string? twin)
    {
        Assert.Equal(spike, MovedRefs.IsSpike(file, mod));
        Assert.Equal(twin, MovedRefs.SpikeTwin(file, mod));
    }

    [Theory]
    [InlineData("0.1.10", "0.1.9", 1)]
    [InlineData("0.1", "0.1.0", 0)]
    [InlineData("1.0.0", "0.9.99", 1)]
    [InlineData("0.01.0", "0.1.0", 0)]
    public void VersionsCompareByNumber(string a, string b, int expected)
    {
        Assert.Equal(expected, MovedRefs.CompareVersions(a, b));
        Assert.Equal(-expected, MovedRefs.CompareVersions(b, a));
    }
}
