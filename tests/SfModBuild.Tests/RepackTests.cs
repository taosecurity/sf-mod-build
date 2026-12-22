using System.IO.Compression;
using System.Security.Cryptography;
using Xunit;

namespace SfModBuild.Tests;

/// <summary>0.8.0: sf-mod-build repack replaces only text entries (README, FEATURES) in a passed zip and proves every
/// other entry byte-identical. Every zip here is a made-up mod's.</summary>
public class RepackTests
{
    static readonly DateTimeOffset Stamp = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    static int RunApp(out string output, params string[] args)
    {
        var sw = new StringWriter();
        var code = App.Run(args, new FakeHostEnv(), sw);
        output = sw.ToString();
        return code;
    }

    /// <summary>A zip with the given entries (name, bytes), each with the same time, in the order given.</summary>
    static string MakeZip(TempDir t, string name, params (string Name, byte[] Data)[] entries)
    {
        var path = Path.Combine(t.Path, name);
        using var fs = new FileStream(path, FileMode.CreateNew);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        foreach (var (n, d) in entries)
        {
            var e = zip.CreateEntry(n, n.EndsWith(".ba2", StringComparison.Ordinal) ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
            e.LastWriteTime = Stamp;
            using var s = e.Open();
            s.Write(d);
        }
        return path;
    }

    static byte[] B(string text) => System.Text.Encoding.UTF8.GetBytes(text);

    /// <summary>A made-up mod's passed zip: a plugin and an archive (binary, with NUL bytes), README, FEATURES and a license.</summary>
    static string PassedZip(TempDir t, string name = "MyMod-0.1.0.zip") => MakeZip(t, name,
        ("FEATURES-MyMod.md", B("# Features\nOld features.\n")),
        ("LICENSE-MyMod.txt", B("made-up license\n")),
        ("MyMod - Main.ba2", B(Fake.Ba2("made-up archive"))),
        ("MyMod.esm", new byte[] { 0x54, 0x45, 0x53, 0x34, 0, 0, 0, 0, 9, 9 }),
        ("README-MyMod.md", B("# MyMod\nOld readme with a typo.\n")));

    static List<(string Name, string Sha, DateTimeOffset Time, long Compressed)> Read(string zip)
    {
        using var z = ZipFile.OpenRead(zip);
        return z.Entries.Select(e =>
        {
            using var s = e.Open();
            return (e.FullName, Convert.ToHexString(SHA256.HashData(s)), e.LastWriteTime, e.CompressedLength);
        }).ToList();
    }

    static string FileSha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public void ReplacesTheReadmeAndKeepsEveryOtherEntryByteIdentical()
    {
        using var t = new TempDir();
        var zip = PassedZip(t);
        var before = FileSha(zip);
        var readme = t.File("README.md", "# MyMod\nFixed readme.\n");
        var outZip = Path.Combine(t.Path, "out", "MyMod-0.1.0.zip");
        Assert.Equal(ExitCodes.Ok, RunApp(out var o, "repack", zip, "--set", "README-MyMod.md=" + readme, "--out", outZip));
        Assert.Contains("RESULT: OK, 1 text entry replaced, 4 entries byte-identical", o);
        Assert.Equal(before, FileSha(zip));
        var a = Read(zip);
        var b = Read(outZip);
        Assert.Equal(a.Select(x => x.Name), b.Select(x => x.Name));
        for (var i = 0; i < a.Count; i++)
        {
            Assert.Equal(a[i].Time, b[i].Time);
            if (a[i].Name == "README-MyMod.md") Assert.Equal(FileSha(readme), b[i].Sha);
            else Assert.Equal(a[i].Sha, b[i].Sha);
        }
        // the stored archive stays stored
        Assert.Equal(a.Single(x => x.Name == "MyMod - Main.ba2").Compressed, b.Single(x => x.Name == "MyMod - Main.ba2").Compressed);
        // the checksum list beside it, as zip writes one
        var sums = File.ReadAllText(outZip + ".files.sha256");
        Assert.Contains(FileSha(readme).ToLowerInvariant() + "  README-MyMod.md\n", sums);
        Assert.Equal(5, sums.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.False(File.Exists(outZip + Zip.PartialSuffix));
    }

    [Fact]
    public void ReplacesTwoTextEntriesAndSaysSo()
    {
        using var t = new TempDir();
        var zip = PassedZip(t);
        var readme = t.File("README.md", "new readme\r\n");
        var features = t.File("FEATURES.md", "new features\r\n");
        var outZip = Path.Combine(t.Path, "new.zip");
        Assert.Equal(ExitCodes.Ok, RunApp(out var o, "repack", zip, "--set", "README-MyMod.md=" + readme, "--set", "FEATURES-MyMod.md=" + features, "--out", outZip));
        Assert.Contains("RESULT: OK, 2 text entries replaced, 3 entries byte-identical", o);
        Assert.Equal(FileSha(features), Read(outZip).Single(x => x.Name == "FEATURES-MyMod.md").Sha);
    }

    [Theory]
    [InlineData("MyMod.esm")]
    [InlineData("MyMod - Main.ba2")]
    public void RefusesToReplaceAPluginOrAnArchive(string entry)
    {
        using var t = new TempDir();
        var zip = PassedZip(t);
        var file = t.File("new.md", "text");
        var outZip = Path.Combine(t.Path, "new.zip");
        Assert.Equal(ExitCodes.BadInput, RunApp(out var o, "repack", zip, "--set", entry + "=" + file, "--out", outZip));
        Assert.Contains("RESULT: CANNOT REPACK", o);
        Assert.Contains("only text entries", o);
        Assert.False(File.Exists(outZip));
    }

    // 0.12.1: a zip that an older version made with a cut-short archive was copied, and the run ended RESULT: OK
    [Theory]
    [InlineData("MyMod - Main.ba2", 0)]
    [InlineData("MyMod - Main.ba2", 20)]          // cut in the header
    [InlineData("Data/MyMod - Textures.BA2", 40)]  // cut inside the names
    public void RefusesAZipWithAnArchiveThatIsNotWhole(string name, int length)
    {
        using var t = new TempDir();
        var zip = MakeZip(t, "MyMod-0.1.0.zip", ("MyMod.esm", B("plugin")), ("MyMod - Good.ba2", B(Fake.Ba2("good"))),
            (name, B(Fake.Ba2("made-up archive"))[..length]), ("README-MyMod.md", B("old")));
        var outZip = Path.Combine(t.Path, "out", "new.zip");
        Assert.Equal(ExitCodes.BadInput, RunApp(out var o, "repack", zip, "--set", "README-MyMod.md=" + t.File("README.md", "new"), "--out", outZip));
        Assert.Contains($"RESULT: CANNOT REPACK (\"{name}\" in MyMod-0.1.0.zip isn't a whole archive", o);
        Assert.Contains("Fix: run sf-mod-build pack again, then sf-mod-build zip", o);
        Assert.False(Directory.Exists(Path.Combine(t.Path, "out")));
    }

    [Fact]
    public void TakesAnArchiveMadeWithoutNames()
    {
        using var t = new TempDir();
        var zip = MakeZip(t, "MyMod-0.1.0.zip", ("MyMod - Main.ba2", B(Fake.Ba2WithoutNames("made-up data"))), ("README-MyMod.md", B("old")));
        Assert.Equal(ExitCodes.Ok, RunApp(out _, "repack", zip, "--set", "README-MyMod.md=" + t.File("README.md", "new"), "--out", Path.Combine(t.Path, "new.zip")));
    }

    [Fact]
    public void RefusesABinaryReplacementFile()
    {
        using var t = new TempDir();
        var zip = PassedZip(t);
        var file = Path.Combine(t.Path, "binary.md");
        File.WriteAllBytes(file, new byte[] { 0x23, 0x20, 0, 1, 2 });
        var outZip = Path.Combine(t.Path, "new.zip");
        Assert.Equal(ExitCodes.BadInput, RunApp(out var o, "repack", zip, "--set", "README-MyMod.md=" + file, "--out", outZip));
        Assert.Contains("RESULT: CANNOT REPACK", o);
        Assert.Contains("isn't text", o);
        Assert.False(File.Exists(outZip));
    }

    [Fact]
    public void RefusesANameThatIsNotInTheZip()
    {
        using var t = new TempDir();
        var zip = PassedZip(t);
        var file = t.File("new.md", "text");
        var outZip = Path.Combine(t.Path, "new.zip");
        Assert.Equal(ExitCodes.BadInput, RunApp(out var o, "repack", zip, "--set", "CHANGELOG.md=" + file, "--out", outZip));
        Assert.Contains("RESULT: CANNOT REPACK", o);
        Assert.Contains("no entry \"CHANGELOG.md\"", o);
        Assert.False(File.Exists(outZip));
    }

    [Fact]
    public void RefusesTheSameEntryTwice()
    {
        using var t = new TempDir();
        var zip = PassedZip(t);
        var file = t.File("new.md", "text");
        var outZip = Path.Combine(t.Path, "new.zip");
        Assert.Equal(ExitCodes.BadInput, RunApp(out var o, "repack", zip, "--set", "README-MyMod.md=" + file, "--set", "readme-mymod.md=" + file, "--out", outZip));
        Assert.Contains("twice", o);
        Assert.False(File.Exists(outZip));
    }

    [Theory]
    [InlineData("../evil.md")]
    [InlineData("docs/../../evil.md")]
    [InlineData("/abs/evil.md")]
    [InlineData("C:/evil.md")]
    [InlineData("..\\evil.md")]
    public void RefusesAZipSlipEntryInTheInput(string bad)
    {
        using var t = new TempDir();
        var zip = MakeZip(t, "slip.zip", ("README.md", B("readme")), (bad, B("x")));
        var file = t.File("new.md", "text");
        var outZip = Path.Combine(t.Path, "new.zip");
        Assert.Equal(ExitCodes.BadInput, RunApp(out var o, "repack", zip, "--set", "README.md=" + file, "--out", outZip));
        Assert.Contains("RESULT: CANNOT REPACK", o);
        Assert.Contains("unsafe name", o);
        Assert.False(File.Exists(outZip));
    }

    [Fact]
    public void RefusesALinkEntryInTheInput()
    {
        using var t = new TempDir();
        var zip = Path.Combine(t.Path, "link.zip");
        using (var fs = new FileStream(zip, FileMode.CreateNew))
        using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            using (var s = z.CreateEntry("README.md").Open()) s.Write(B("readme"));
            var link = z.CreateEntry("Data/link");
            link.ExternalAttributes = unchecked((int)0xA1FF0000);
            using (var s = link.Open()) s.Write(B("/etc/passwd"));
        }
        var file = t.File("new.md", "text");
        var outZip = Path.Combine(t.Path, "new.zip");
        Assert.Equal(ExitCodes.BadInput, RunApp(out var o, "repack", zip, "--set", "README.md=" + file, "--out", outZip));
        Assert.Contains("link", o);
        Assert.False(File.Exists(outZip));
    }

    [Fact]
    public void RefusesDuplicateNamesInTheInput()
    {
        using var t = new TempDir();
        var zip = MakeZip(t, "dup.zip", ("README.md", B("one")), ("readme.md", B("two")));
        var file = t.File("new.md", "text");
        var outZip = Path.Combine(t.Path, "new.zip");
        Assert.Equal(ExitCodes.BadInput, RunApp(out var o, "repack", zip, "--set", "README.md=" + file, "--out", outZip));
        Assert.Contains("twice", o);
        Assert.False(File.Exists(outZip));
    }

    [Fact]
    public void NeverOverwritesTheInputZip()
    {
        using var t = new TempDir();
        var zip = PassedZip(t);
        var before = FileSha(zip);
        var file = t.File("new.md", "text");
        Assert.Equal(ExitCodes.BadInput, RunApp(out var o1, "repack", zip, "--set", "README-MyMod.md=" + file, "--out", zip));
        Assert.Contains("RESULT: CANNOT REPACK", o1);
        Assert.Equal(ExitCodes.BadInput, RunApp(out _, "repack", zip, "--set", "README-MyMod.md=" + file, "--out", zip.ToUpperInvariant()));
        Assert.Equal(before, FileSha(zip));
    }

    [Fact]
    public void NeedsTheZipASetAndOut()
    {
        using var t = new TempDir();
        var zip = PassedZip(t);
        var file = t.File("new.md", "text");
        Assert.Equal(ExitCodes.BadInput, RunApp(out var o1, "repack", zip, "--out", Path.Combine(t.Path, "a.zip")));
        Assert.Contains("CANNOT REPACK", o1);
        Assert.Equal(ExitCodes.BadInput, RunApp(out var o2, "repack", zip, "--set", "README-MyMod.md=" + file));
        Assert.Contains("CANNOT REPACK", o2);
        Assert.Equal(ExitCodes.BadInput, RunApp(out var o3, "repack", Path.Combine(t.Path, "nope.zip"), "--set", "README-MyMod.md=" + file, "--out", Path.Combine(t.Path, "a.zip")));
        Assert.Contains("CANNOT REPACK", o3);
        Assert.Equal(ExitCodes.BadInput, RunApp(out var o4, "repack", zip, "--set", "README-MyMod.md", "--out", Path.Combine(t.Path, "a.zip")));
        Assert.Contains("<name in zip>=<file>", o4);
    }
}
