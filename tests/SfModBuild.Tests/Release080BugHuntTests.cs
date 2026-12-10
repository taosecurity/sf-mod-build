using Xunit;

namespace SfModBuild.Tests;

// 0.8.0 bug hunt: what the user reads must match what 0.8.0 does.
public class Release080BugHuntTests
{
    // the command list still said voice was "PC only" and named only the _xbox archives, though with "xbox": true the
    // voice step makes the console copies and pack makes the _ps archives too
    [Fact]
    public void TheCommandListNamesTheConsoleVoiceAndThePlayStationArchives()
    {
        var usage = App.Usage;
        Assert.DoesNotContain("PC only", usage);
        Assert.Contains("PlayStation copies (WEM Opus) for Main_xbox and Main_ps", usage);
        Assert.Contains("_ps", usage);
        // every command's description starts in the same column
        foreach (var line in usage.Split('\n').Where(l => l.StartsWith("  ") && !l.StartsWith("   ") && !l.StartsWith("  --")))
            Assert.True(line.Length > 15 && line[13] == ' ' && line[14] != ' ', $"misaligned: \"{line}\"");
    }
}
