using SfModBuild;
using Xunit;

namespace SfModBuild.Tests;

/// <summary>Real launches: the command-line quoting must survive cmd.exe (Windows only), and a stopped program must be gone.</summary>
public class BatchLaunchTests
{
    // 0.12.1: Exec came back while the stopped program was still ending, so its half-written file couldn't be deleted
    [Fact]
    public void AStoppedProgramHasEndedAndItsFileCanBeDeleted()
    {
        using var t = new TempDir();
        var held = Path.Combine(t.Path, "held.ba2");
        var pid = Path.Combine(t.Path, "pid.txt");
        // it holds a file open, and on Windows enough memory that ending it takes a moment
        var (exe, line) = OperatingSystem.IsWindows()
            ? ("powershell.exe", $"-NonInteractive -Command \"$f = [IO.File]::Open('{held}', 'Create', 'Write', 'None'); $b = New-Object byte[] 300MB; [Array]::Clear($b, 0, $b.Length); [IO.File]::WriteAllText('{pid}', $PID); Start-Sleep 100\"")
            : ("/bin/sh", $"-c \"exec 3>'{held}'; echo $$ > '{pid}'; sleep 100\"");
        // the first limit is long enough on a quick PC; a slow one gets more time to start
        foreach (var seconds in new[] { 4, 15, 60 })
        {
            var r = new RealHostEnv().Exec(exe, line, t.Path, TimeSpan.FromSeconds(seconds));
            Assert.Equal($"it did not finish within {seconds} seconds", r.Why);
            if (!File.Exists(pid)) continue;
            var id = int.Parse(File.ReadAllText(pid));
            File.Delete(held);
            Assert.DoesNotContain(System.Diagnostics.Process.GetProcesses(), p => p.Id == id);
            return;
        }
        Assert.Fail("the program didn't start within 60 seconds");
    }

    [Fact]
    public void ABatchProgramInAFolderWithASpaceGetsItsQuotedArgument()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var t = new TempDir();
        var record = Path.Combine(t.Path, "My Mods", "record.txt");
        var exe = t.File(Path.Combine("My Mods", "tools", "check.cmd"),
            "@echo off\r\n" +
            $"echo [%~1]> \"{record}\"\r\n" +
            $"echo [%~2]>> \"{record}\"\r\n" +
            "exit /b 0\r\n");
        var arg1 = Path.Combine(t.Path, "My Mods", "dist");
        var line = Plugin.Join(new[] { arg1, "--x=1,2" }, exe);
        var r = new RealHostEnv().Exec(exe, line, t.Path, TimeSpan.FromSeconds(30));
        Assert.True(r.ExitCode == 0, r.Output);
        var lines = File.ReadAllLines(record);
        Assert.Equal($"[{arg1}]", lines[0].TrimEnd());
        Assert.Equal("[--x=1,2]", lines[1].TrimEnd());
    }
}
