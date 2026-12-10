using System.IO.Compression;
using Xunit;

namespace SfModBuild.Tests;

// 0.7.0: the zip time follows the commit, a checksum list beside each zip, and sf-mod-build verify.
public partial class ZipCheckBuildTests
{
    static readonly DateTime Commit1 = new(2023, 11, 14, 22, 13, 20);
    static readonly DateTime Commit2 = new(2027, 1, 15, 8, 0, 0);

    static void GitSays(FakeHostEnv env, long epoch) =>
        env.ExecResult = (exe, args, _) => Path.GetFileNameWithoutExtension(exe) == "git" && args.Contains(" log ")
            ? new ProcessResult(0, epoch + "\n") : new ProcessResult(0, "");

    static List<DateTime> EntryTimes(string zip)
    {
        using var z = ZipFile.OpenRead(zip);
        return z.Entries.Select(e => e.LastWriteTime.DateTime).ToList();
    }

    [Fact]
    public void ZipTimeIsTheLastGitCommitAndChangesWithTheCommit()
    {
        var (t, sfmod, _, env) = Setup(onPath: "git");
        using (t)
        {
            var zip = Mod(t, "MyMod-0.1.0.zip");
            GitSays(env, 1700000000);
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod));
            Assert.All(EntryTimes(zip), x => Assert.Equal(Commit1, x));
            var first = Sha(zip);
            GitSays(env, 1800000000);
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod));
            Assert.All(EntryTimes(zip), x => Assert.Equal(Commit2, x));
            Assert.NotEqual(first, Sha(zip));
            // the git call asks the mod folder for its own last commit
            Assert.Contains(env.Execs, x => x.Arguments.Contains(" log ") && x.WorkingDirectory == Path.GetFullPath(Mod(t)));
        }
    }

    [Fact]
    public void TheGitTimeCallTurnsOffSignatureChecksAndTheFsMonitor()
    {
        // 0.7.2: a mod's own .git\config with log.showSignature=true made git run its gpg.program during zip.
        var (t, sfmod, _, env) = Setup(onPath: "git");
        using (t)
        {
            Mod(t, "MyMod-0.1.0.zip");
            GitSays(env, 1700000000);
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod));
            var git = Assert.Single(env.Execs, x => Path.GetFileNameWithoutExtension(x.Exe) == "git");
            // 0.8.0: core.fsmonitor empty (git before 2.36 runs a non-boolean value as a hook) and no lazy fetch
            Assert.Equal("-c core.fsmonitor= -c protocol.allow=never log --no-show-signature -1 --format=%ct -- .", git.Arguments);
        }
    }

    [Fact]
    public void TheSameCommitGivesByteIdenticalZipsEvenWhenFilesAreTouched()
    {
        var (t, sfmod, _, env) = Setup(onPath: "git");
        using (t)
        {
            GitSays(env, 1700000000);
            var zip = Mod(t, "MyMod-0.1.0.zip");
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod));
            var bytes = File.ReadAllBytes(zip);
            File.Delete(zip);
            foreach (var f in Directory.GetFiles(Mod(t, "dist")).Append(Mod(t, "README.md"))) File.SetLastWriteTime(f, DateTime.Now.AddDays(-9));
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod));
            Assert.Equal(bytes, File.ReadAllBytes(zip));
        }
    }

    [Fact]
    public void ZipTimeOverridesGoOptionThenEnvironmentThenGit()
    {
        var (t, sfmod, _, env) = Setup(onPath: "git");
        using (t)
        {
            var zip = Mod(t, "MyMod-0.1.0.zip");
            GitSays(env, 1700000000);
            env.Vars["SOURCE_DATE_EPOCH"] = "1800000000";
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod));
            Assert.All(EntryTimes(zip), x => Assert.Equal(Commit2, x));
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod, "--source-date", "2020-05-06T07:08:09Z"));
            Assert.All(EntryTimes(zip), x => Assert.Equal(new DateTime(2020, 5, 6, 7, 8, 8), x));
        }
    }

    [Fact]
    public void ABadSourceDateStopsBeforeAnyZipIsWritten()
    {
        var (t, sfmod, _, env) = Setup(onPath: "git");
        using (t)
        {
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var o1, "zip", sfmod, "--source-date", "last tuesday"));
            Assert.Contains("--source-date \"last tuesday\" isn't a time", o1);
            env.Vars["SOURCE_DATE_EPOCH"] = "soon";
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var o2, "zip", sfmod));
            Assert.Contains("SOURCE_DATE_EPOCH \"soon\" isn't a time", o2);
            Assert.False(File.Exists(Mod(t, "MyMod-0.1.0.zip")));
        }
    }

    [Fact]
    public void WithoutGitTheNewestFileGoingInGivesTheTime()
    {
        var (t, sfmod, _, env) = Setup();
        using (t)
        {
            var stamp = new DateTime(2024, 2, 3, 4, 5, 6, DateTimeKind.Utc);
            foreach (var f in Directory.GetFiles(Mod(t, "dist")).Append(Mod(t, "README.md")).Append(Mod(t, "LICENSE")))
                File.SetLastWriteTimeUtc(f, stamp.AddDays(-30));
            File.SetLastWriteTimeUtc(Mod(t, "README.md"), stamp);
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod));
            Assert.All(EntryTimes(Mod(t, "MyMod-0.1.0.zip")), x => Assert.Equal(new DateTime(2024, 2, 3, 4, 5, 6), x));
        }
    }

    [Fact]
    public void ZipWritesASha256sumListBesideTheZip()
    {
        var (t, sfmod, _, env) = Setup();
        using (t)
        {
            Assert.Equal(ExitCodes.Ok, RunApp(env, out var output, "zip", sfmod));
            var list = Mod(t, "MyMod-0.1.0.zip.files.sha256");
            Assert.Contains("files    MyMod-0.1.0.zip.files.sha256", output);
            var text = File.ReadAllText(list);
            Assert.DoesNotContain('\r', text);
            var lines = text.TrimEnd('\n').Split('\n');
            Assert.Equal(new[] { "LICENSE-MyMod.txt", "MyMod - Main.ba2", "MyMod.esm", "README-MyMod.md" }, lines.Select(l => l[66..]));
            using var z = ZipFile.OpenRead(Mod(t, "MyMod-0.1.0.zip"));
            foreach (var l in lines)
            {
                Assert.Equal("  ", l.Substring(64, 2));
                using var s = z.GetEntry(l[66..])!.Open();
                Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(s)).ToLowerInvariant(), l[..64]);
            }
            Assert.False(File.Exists(list + Zip.PartialSuffix));
        }
    }

    [Fact]
    public void TheSumListInDistIsNeitherShippedNorForeign()
    {
        var (t, sfmod, _, env) = Setup(Json.Replace("\"zip\": {", "\"zip\": { \"folder\": \"dist\","));
        using (t)
        {
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod));
            Assert.True(File.Exists(Mod(t, "dist", "MyMod-0.1.0.zip.files.sha256")));
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod));
            Assert.DoesNotContain(EntryNames(Mod(t, "dist", "MyMod-0.1.0.zip")), n => n.EndsWith(".sha256"));
            Assert.False(Common.Shippable(Mod(t, "dist", "MyMod-0.1.0.zip.files.sha256")));
        }
    }

    // ---- verify

    static string MadeZip(TempDir t, IDictionary<string, string> files, string name = "other.zip")
    {
        var path = Path.Combine(t.Path, name);
        using var z = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (n, text) in files)
        {
            using var w = new StreamWriter(z.CreateEntry(n).Open());
            w.Write(text);
        }
        return path;
    }

    [Fact]
    public void VerifyOkWhenEveryFileMatchesAFolderOrAnotherZip()
    {
        var (t, sfmod, _, env) = Setup();
        using (t)
        {
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod));
            var zip = Mod(t, "MyMod-0.1.0.zip");
            var data = t.Dir("Data");
            using (var z = ZipFile.OpenRead(zip)) z.ExtractToDirectory(data);
            File.WriteAllText(Path.Combine(data, "extra.txt"), "not in the zip");
            Assert.Equal(ExitCodes.Ok, RunApp(env, out var o1, "verify", zip, "--against", data));
            Assert.Contains("ok       MyMod.esm", o1);
            Assert.Contains("RESULT: OK, all 4 files", o1);
            var copy = Path.Combine(t.Path, "copy.zip");
            File.Copy(zip, copy);
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "verify", zip, "--against", copy));
        }
    }

    [Fact]
    public void VerifyExit1ListsAChangedAndAMissingFile()
    {
        var (t, sfmod, _, env) = Setup();
        using (t)
        {
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod));
            var zip = Mod(t, "MyMod-0.1.0.zip");
            var data = t.Dir("Data");
            using (var z = ZipFile.OpenRead(zip)) z.ExtractToDirectory(data);
            File.WriteAllText(Path.Combine(data, "MyMod.esm"), "changed");
            File.Delete(Path.Combine(data, "MyMod - Main.ba2"));
            Assert.Equal(ExitCodes.Failed, RunApp(env, out var output, "verify", zip, "--against", data));
            Assert.Contains("DIFFERS  MyMod.esm", output);
            Assert.Contains("MISSING  MyMod - Main.ba2", output);
            Assert.Contains("ok       LICENSE-MyMod.txt", output);
            Assert.Contains("2 match, 1 differ and 1 are missing", output);
            // against a zip with one file changed and one left out
            var other = MadeZip(t, new Dictionary<string, string> { ["MyMod.esm"] = "changed", ["README-MyMod.md"] = "# MyMod\n" });
            Assert.Equal(ExitCodes.Failed, RunApp(env, out var o2, "verify", zip, "--against", other));
            Assert.Contains("DIFFERS  MyMod.esm", o2);
            Assert.Contains("MISSING  LICENSE-MyMod.txt", o2);
            Assert.Contains("ok       README-MyMod.md", o2);
        }
    }

    [Fact]
    public void VerifyExit2WhenItCannotCheck()
    {
        var (t, sfmod, _, env) = Setup();
        using (t)
        {
            Assert.Equal(ExitCodes.Ok, RunApp(env, out _, "zip", sfmod));
            var zip = Mod(t, "MyMod-0.1.0.zip");
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var o1, "verify", zip, "--against", Path.Combine(t.Path, "nope")));
            Assert.Contains("isn't there", o1);
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var o2, "verify", Path.Combine(t.Path, "nope.zip"), "--against", t.Path));
            Assert.Contains("isn't a file", o2);
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var o3, "verify", zip));
            Assert.Contains("CANNOT VERIFY", o3);
            var notZip = t.File("not.zip", "this is not a zip");
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var o4, "verify", notZip, "--against", zip));
            Assert.Contains("CANNOT VERIFY", o4);
        }
    }

    [Fact]
    public void VerifyNeverMatchesAnEntryNameThatClimbsOutOfTheFolder()
    {
        var (t, _, _, env) = Setup();
        using (t)
        {
            t.File("outside.txt", "same");
            var data = t.Dir("Data");
            var zip = MadeZip(t, new Dictionary<string, string> { ["../outside.txt"] = "same" }, "evil.zip");
            Assert.Equal(ExitCodes.Failed, RunApp(env, out var output, "verify", zip, "--against", data));
            Assert.Contains("MISSING", output);
        }
    }

    /// <summary>0.7.0 code-review round 2: an entry name can't fake an ok line or move the cursor.</summary>
    [Fact]
    public void VerifyEscapesEntryNames()
    {
        var (t, _, _, env) = Setup();
        using (t)
        {
            var data = t.Dir("Data");
            var zip = MadeZip(t, new Dictionary<string, string> { ["Bad.esm\rok       Bad.esm"] = "x", ["Two\u001b[2K.esm"] = "y" }, "odd.zip");
            Assert.Equal(ExitCodes.Failed, RunApp(env, out var output, "verify", zip, "--against", data));
            Assert.Contains("MISSING  Bad.esm\\rok       Bad.esm", output);
            Assert.Contains("MISSING  Two\\u001b[2K.esm", output);
            Assert.False(output.Replace("\r\n", "\n").Contains('\r'));
            Assert.False(output.Contains('\u001b'));
        }
    }

    /// <summary>0.7.0 code-review round 2: without git the zip's bytes follow dist's file times, and zip says so.</summary>
    [Fact]
    public void ZipSaysWhenNoGitCommitGivesTheTime()
    {
        var (t, sfmod, _, env) = Setup();
        using (t)
        {
            Assert.Equal(ExitCodes.Ok, RunApp(env, out var o1, "zip", sfmod));
            Assert.Contains("note     no git commit found", o1);
            Assert.Equal(ExitCodes.Ok, RunApp(env, out var o2, "zip", sfmod, "--source-date", "1700000000"));
            Assert.DoesNotContain("no git commit found", o2);
        }
    }
}
