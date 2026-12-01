using System.Security.AccessControl;
using System.Security.Principal;
using Xunit;

namespace SfModBuild.Tests;

// 0.7.0 (PMTW6) small items: triage rows 1, 6, 7, 21 of sf-mod-build and the records-only closing note.
public partial class ZipCheckBuildTests
{
    // row 7: validate says what compile already refused
    [Theory]
    [InlineData("dist", ".build/stage/out")]
    [InlineData("creationsOut", ".build/stage/co")]
    public void ValidateRefusesDistOrCreationsOutInsideStage(string field, string value)
    {
        var (t, sfmod, _, env) = Setup(Json.Replace("\"xbox\": false", $"\"xbox\": false, \"{field}\": \"{value}\""));
        using (t)
        {
            var code = RunApp(env, out var output, "validate", sfmod);
            Assert.Equal(ExitCodes.BadInput, code);
            Assert.Contains($"{field}: it is inside stage", output.Replace("\r", ""), StringComparison.Ordinal);
        }
    }

    // bug hunt (step 9 of the relay): validate's xbox line names the _ps archive that pack writes
    [Fact]
    public void ValidateXboxLineNamesThePsArchive()
    {
        var (t, sfmod, _, env) = Setup(Json.Replace("\"xbox\": false", "\"xbox\": true"));
        using (t)
        {
            RunApp(env, out var output, "validate", sfmod);
            Assert.Contains("Main_ps.ba2", output);
        }
    }

    // row 6: the hint no longer tells a modder to leave dist, which is allowed
    [Fact]
    public void ZipFolderInsideStageHintSaysAFolderInsideDistIsAllowed()
    {
        var (t, sfmod, _, env) = Setup(Json.Replace("\"zip\": {", "\"zip\": { \"folder\": \".build/stage/zips\","));
        using (t)
        {
            Assert.Equal(ExitCodes.BadInput, RunApp(env, out var output, "validate", sfmod));
            Assert.Contains("a folder inside dist is allowed", output);
            Assert.DoesNotContain("outside dist and stage", output);
        }
    }

    // row 1: a read-only file is "access denied", which closing programs doesn't cure
    [Fact]
    public void DeleteHintNamesTheReadOnlyMarkForAccessDeniedOnly()
    {
        Assert.Contains("read-only", Common.DeleteFix(new UnauthorizedAccessException("denied")));
        Assert.Contains("close any program", Common.DeleteFix(new UnauthorizedAccessException("denied")));
        var inUse = Common.DeleteFix(new IOException("in use"));
        Assert.Contains("close any program", inUse);
        Assert.DoesNotContain("read-only", inUse);
    }

    // row 21: a voice.source or wwiseProject folder that can't be read is a PROBLEM line, not an exception
    [Fact]
    public void ValidateReportsAnUnreadableVoiceSourceAndWwiseFolder()
    {
        if (!OperatingSystem.IsWindows()) return; // a deny rule is how a folder is made unreadable here
        var json = Json.Replace("\"xbox\": false", "\"xbox\": false, \"voice\": { \"source\": \"Voice\", \"wwiseProject\": \"Wwise\" }");
        var (t, sfmod, _, env) = Setup(json);
        using (t)
        {
            var voice = t.Dir(Path.Combine("mod", "Voice", "npcfa"));
            t.File(Path.Combine("mod", "Voice", "npcfa", "00000001.wav"));
            var wwise = t.Dir(Path.Combine("mod", "Wwise"));
            var me = WindowsIdentity.GetCurrent().User!;
            var rule = new FileSystemAccessRule(me, FileSystemRights.ListDirectory, AccessControlType.Deny);
            var dirs = new[] { new DirectoryInfo(Mod(t, "Voice")), new DirectoryInfo(wwise) };
            try
            {
                foreach (var d in dirs) { var s = d.GetAccessControl(); s.AddAccessRule(rule); d.SetAccessControl(s); }
                var code = RunApp(env, out var output, "validate", sfmod);
                Assert.Equal(ExitCodes.BadInput, code);
                Assert.Contains("voice.source", output);
                Assert.Contains("can't be read", output);
                Assert.Contains("voice.wwiseProject", output);
            }
            finally
            {
                foreach (var d in dirs) { var s = d.GetAccessControl(); s.RemoveAccessRule(rule); d.SetAccessControl(s); }
            }
        }
    }

    // fold-in (a): a records-only mod has no creations-out, so the closing note names dist
    [Fact]
    public void RecordsOnlyXboxBuildNamesTheDistFolderInTheCreationsNote()
    {
        var json = Json.Replace("\"scripts\": { \"source\": \"Scripts/Source\", \"namespaces\": [\"MYM\"] },", "").Replace("\"xbox\": false", "\"xbox\": true");
        var (t, sfmod, game, env) = Setup(json, built: false, onPath: "sfmodcheck");
        using (t)
        {
            env.ExecResult = FakeAll();
            var code = RunApp(env, out var output, "build", sfmod, "--game", game);
            Assert.True(code == ExitCodes.Ok, output);
            Assert.Contains("nothing to pack", output);
            Assert.Contains($"sf-mod-check release \"{Mod(t, "dist")}\" --profile creations", output);
            Assert.DoesNotContain("creations-out\" --profile", output);
        }
    }
}
