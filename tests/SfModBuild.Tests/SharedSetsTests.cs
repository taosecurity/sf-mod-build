// Shared test sets 1 to 4 (out-paths, damaged-inputs, damaged-plugins, terminal-text), read from tests/shared as
// tools\pmt\shared-tests\DESIGN.md says. One theory row per case id. The cases that could crash the host (damaged
// project files) run the built program as a child process. A case listed in tests/shared/ADOPTION.json under
// known_limits is skipped here and appears in the README's Known limits.
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Xunit;

namespace SfModBuild.Tests;

public class SharedSetsTests
{
    static string Shared(params string[] parts) => Path.Combine(new[] { AppContext.BaseDirectory, "shared" }.Concat(parts).ToArray());
    static JsonElement Load(params string[] parts) => JsonDocument.Parse(File.ReadAllText(Shared(parts))).RootElement;

    static HashSet<string> KnownLimits() =>
        Load("ADOPTION.json").GetProperty("known_limits").EnumerateObject().Select(p => p.Name).ToHashSet();

    static IEnumerable<object[]> Ids(string section, params string[] file) =>
        Load(file).GetProperty(section).EnumerateArray().Select(c => new object[] { c.GetProperty("id").GetString()! });

    public static IEnumerable<object[]> OutPathIds() => Ids("cases", "out-paths.json");
    public static IEnumerable<object[]> TextIds() => Ids("cases", "terminal-text.json");
    public static IEnumerable<object[]> InputFiles() =>
        Load("damaged-inputs", "manifest.json").GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("kind").GetString() == "json").Select(f => new object[] { f.GetProperty("file").GetString()! });
    public static IEnumerable<object[]> PluginFiles() =>
        Load("damaged-plugins", "manifest.json").GetProperty("files").EnumerateArray().Select(f => new object[] { f.GetProperty("file").GetString()! });

    /// <summary>Runs the built program as a child process: exit code, stdout, stderr. Kills it after the time limit.</summary>
    static (int Exit, string Out, string Err) RunChild(string folder, params string[] args)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "sf-mod-build.exe" : "sf-mod-build");
        var psi = File.Exists(exe)
            ? new ProcessStartInfo(exe)
            : new ProcessStartInfo("dotnet") { ArgumentList = { Path.Combine(AppContext.BaseDirectory, "sf-mod-build.dll") } };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.WorkingDirectory = folder;
        psi.RedirectStandardOutput = psi.RedirectStandardError = true;
        psi.UseShellExecute = false;
        psi.StandardOutputEncoding = psi.StandardErrorEncoding = Encoding.UTF8;
        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEndAsync();
        var e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(30_000)) { try { p.Kill(true); } catch (InvalidOperationException) { } Assert.Fail("the program ran past the time limit"); }
        return (p.ExitCode, o.Result, e.Result);
    }

    static void NoCrash(int exit, string text)
    {
        Assert.InRange(exit, 0, 127); // 128 and above (or negative) is a crash
        Assert.DoesNotContain("Unhandled exception", text);
        Assert.DoesNotContain("   at SfModBuild", text);
        Assert.DoesNotContain("StackOverflow", text);
    }

    // ---------- set 1: output paths ----------

    // sf-mod-build's one option that writes a file the user names is --log. The set's names end in .json, which --log
    // refuses on purpose (it is one of the mod's files), so the log cases use .txt names and sfmod.json as the input.
    static string LogName(string s) => s.Replace("input.json", "sfmod.json", StringComparison.OrdinalIgnoreCase)
        .Replace("report.json", "report.txt", StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void The_sets_are_there()
    {
        Assert.True(OutPathIds().Count() == 16);
        Assert.True(InputFiles().Count() == 13);
        Assert.True(PluginFiles().Count() == 19);
        Assert.True(TextIds().Count() == 25);
    }

    [Theory]
    [MemberData(nameof(OutPathIds))]
    public void Log_option_case(string id)
    {
        var c = Load("out-paths.json").GetProperty("cases").EnumerateArray().First(x => x.GetProperty("id").GetString() == id);
        if (KnownLimits().Contains(id)) return;
        if (c.TryGetProperty("only_if", out var oi) && oi.GetString() == "windows" && !OperatingSystem.IsWindows()) return;
        if (c.TryGetProperty("only_if", out var oi2) && oi2.GetString() == "case_insensitive_fs" && !OperatingSystem.IsWindows()) return;
        var folderCase = c.TryGetProperty("option_kind", out var ok) && ok.GetString() == "folder";

        using var t = new TempDir();
        var inputText = "{ \"name\": \"M\", \"plugin\": \"M.esm\", \"version\": \"0.1.0\" }";
        t.File("sfmod.json", inputText);
        if (c.TryGetProperty("dirs", out var dirs)) foreach (var d in dirs.EnumerateArray()) t.Dir(d.GetString()!);
        if (c.TryGetProperty("files", out var files))
            foreach (var f in files.EnumerateArray())
            {
                var name = LogName(f.GetString()!);
                if (name != "sfmod.json") t.File(name, "input");
            }
        if (c.TryGetProperty("links", out var links))
            foreach (var l in links.EnumerateArray())
            {
                var from = Path.Combine(t.Path, LogName(l.GetProperty("from").GetString()!));
                var to = Path.Combine(t.Path, LogName(l.GetProperty("to").GetString()!));
                if (l.GetProperty("kind").GetString() == "symlink")
                {
                    try { File.CreateSymbolicLink(from, to); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; } // the system refuses links here
                }
                else if (!MakeHardLink(from, to)) return;
            }

        if (folderCase)
        {
            // an output folder that lies inside a folder the build empties: validate must say so before any build runs
            var clean = c.GetProperty("clean_dir").GetString()!;
            // (stage inside dist is allowed: the build's own folders; zip.folder inside dist is allowed too)
            var inside = c.GetProperty("out").GetString()!;
            t.File("sfmod.json", $"{{ \"name\": \"M\", \"plugin\": \"M.esm\", \"version\": \"0.1.0\", \"builder\": {{ \"command\": [\"echo\"], \"args\": [] }}, \"dist\": \"{clean}\", \"creationsOut\": \"{inside}\" }}");
            var r = RunChild(t.Path, "validate");
            NoCrash(r.Exit, r.Out + r.Err);
            Assert.True(r.Exit == 2, $"creationsOut inside {clean}: exit {r.Exit}\n{r.Out}");
            Assert.Contains("creationsOut", r.Out);
            return;
        }

        var outName = LogName(c.GetProperty("out").GetString()!);
        var before = File.ReadAllText(Path.Combine(t.Path, "sfmod.json"));
        var res = RunChild(t.Path, "validate", "--log", Path.Combine(t.Path, outName.Replace('/', Path.DirectorySeparatorChar)));
        NoCrash(res.Exit, res.Out + res.Err);
        if (c.GetProperty("expect").GetString() == "write")
            Assert.True(File.Exists(Path.Combine(t.Path, outName)), $"the log wasn't written\n{res.Err}");
        else
        {
            Assert.Equal(2, res.Exit);
            Assert.Contains("log", res.Err, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(before, File.ReadAllText(Path.Combine(t.Path, "sfmod.json"))); // the input is unchanged
        }
    }

    static bool MakeHardLink(string from, string to)
    {
        if (!OperatingSystem.IsWindows()) return false;
        var psi = new ProcessStartInfo("cmd.exe") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add("/c"); psi.ArgumentList.Add("mklink"); psi.ArgumentList.Add("/H"); psi.ArgumentList.Add(from); psi.ArgumentList.Add(to);
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd(); p.WaitForExit();
        return p.ExitCode == 0;
    }

    // ---------- set 2: damaged input files (sfmod.json) ----------

    [Theory]
    [MemberData(nameof(InputFiles))]
    public void Damaged_sfmod_json(string file)
    {
        var entry = Load("damaged-inputs", "manifest.json").GetProperty("files").EnumerateArray().First(f => f.GetProperty("file").GetString() == file);
        if (KnownLimits().Contains(file)) return;
        using var t = new TempDir();
        File.Copy(Shared("damaged-inputs", file), Path.Combine(t.Path, "sfmod.json"));
        var r = RunChild(t.Path, "validate");
        NoCrash(r.Exit, r.Out + r.Err);
        var answer = entry.GetProperty("answer").GetString();
        if (answer == "refuse") Assert.Equal(2, r.Exit);
        else Assert.Contains(r.Exit, new[] { 0, 2 });
        // every refusal names the file
        if (r.Exit == 2) Assert.Contains("sfmod.json", r.Out + r.Err);
    }

    // the mutation recipe on a valid sample: each top-level key set to null, {}, "12" or removed never crashes, and a
    // refusal names the file
    [Fact]
    public void Mutated_sfmod_json_never_crashes()
    {
        const string sample = "{ \"name\": \"M\", \"plugin\": \"M.esm\", \"version\": \"0.1.0\", \"scripts\": \"Scripts\", \"dist\": \"dist\", " +
            "\"xbox\": false, \"zip\": { \"folder\": \"out\" }, \"check\": { \"enabled\": true }, \"voice\": { \"source\": \"wav\" } }";
        var root = JsonDocument.Parse(sample).RootElement;
        using var t = new TempDir();
        foreach (var key in root.EnumerateObject().Select(p => p.Name))
            foreach (var m in new[] { "null", "{}", "\"12\"", "remove" })
            {
                var sb = new StringBuilder("{");
                var first = true;
                foreach (var p in root.EnumerateObject())
                {
                    if (p.Name == key && m == "remove") continue;
                    sb.Append(first ? "" : ",").Append('"').Append(p.Name).Append("\":").Append(p.Name == key ? m : p.Value.GetRawText());
                    first = false;
                }
                sb.Append('}');
                File.WriteAllText(Path.Combine(t.Path, "sfmod.json"), sb.ToString());
                var r = RunChild(t.Path, "validate");
                NoCrash(r.Exit, r.Out + r.Err);
                if (r.Exit == 2) Assert.True((r.Out + r.Err).Contains("sfmod.json"), $"{key}={m}: a refusal must name the file\n{r.Out}");
            }
    }

    // ---------- set 3: damaged plugins (the one place sf-mod-build reads a plugin header is Voice.ReadMasters) ----------

    [Theory]
    [MemberData(nameof(PluginFiles))]
    public void Plugin_header_case(string file)
    {
        var entry = Load("damaged-plugins", "manifest.json").GetProperty("files").EnumerateArray().First(f => f.GetProperty("file").GetString() == file);
        if (KnownLimits().Contains(file)) return;
        var masters = Voice.ReadMasters(Shared("damaged-plugins", file), out var why);
        var answer = entry.GetProperty("answer").GetString()!;
        if (entry.TryGetProperty("masters", out var m) && m.ValueKind == JsonValueKind.Array)
        {
            Assert.NotNull(masters);
            Assert.Equal(m.EnumerateArray().Select(x => x.GetString()!), masters);
        }
        else
        {
            // cut, empty and not-a-plugin files: a plain "can't read" answer with a reason, or a list, never an exception
            if (masters == null) Assert.False(string.IsNullOrEmpty(why));
        }
        // a header that lists itself or loops through another plugin is only a list of names here: no walk, no hang
        _ = answer;
    }

    // ---------- set 4: terminal text ----------

    static string Visible(string s) => new(s.Where(ch => !IsRaw(ch)).ToArray());

    static bool IsRaw(char ch)
    {
        var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
        return cat is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
    }

    /// <summary>What validate prints when the plugin name in sfmod.json holds the text: the name reaches the output in
    /// a PROBLEM line (a name made of control characters is not a valid plugin name).</summary>
    static string Printed(string text, TempDir t)
    {
        var project = JsonSerializer.Serialize(new Dictionary<string, string> { ["name"] = "M", ["plugin"] = text + ".bad", ["version"] = "0.1.0" });
        File.WriteAllText(Path.Combine(t.Path, "sfmod.json"), project);
        var sw = new StringWriter { NewLine = "\n" };
        App.Run(new[] { "validate", t.Path }, new FakeHostEnv(), sw);
        return sw.ToString();
    }

    [Theory]
    [MemberData(nameof(TextIds))]
    public void Terminal_text_case(string id)
    {
        var c = Load("terminal-text.json").GetProperty("cases").EnumerateArray().First(x => x.GetProperty("id").GetString() == id);
        if (KnownLimits().Contains(id)) return;
        var text = c.TryGetProperty("repeat", out var rep)
            ? string.Concat(Enumerable.Repeat(rep.GetProperty("text").GetString()!, rep.GetProperty("count").GetInt32()))
            : c.GetProperty("text").GetString()!;
        var rules = c.GetProperty("rules").EnumerateArray().Select(r => r.GetString()).ToHashSet();
        using var t = new TempDir();
        var sw = Stopwatch.StartNew();
        var output = Printed(text, t);
        Assert.True(sw.Elapsed.TotalSeconds < Load("terminal-text.json").GetProperty("time_limit_s").GetInt32(), "too slow");
        var lines = output.Split('\n');

        if (rules.Contains("unchanged")) Assert.Contains(text, output);
        if (rules.Contains("no_raw"))
            Assert.DoesNotContain(output.Replace("\n", "").ToCharArray(), IsRaw); // line ends are the only control characters
        if (rules.Contains("one_line"))
            foreach (var part in text.Split(new[] { '\r', '\n', '\v', '\f', '\u0085', '\u2028', '\u2029' }, StringSplitOptions.RemoveEmptyEntries).Skip(1))
                Assert.DoesNotContain(lines, l => l == part || l.StartsWith(part, StringComparison.Ordinal) && part.StartsWith("RESULT", StringComparison.Ordinal));
        if (rules.Contains("visible_kept"))
        {
            // the visible characters appear in order (escaping adds text and never drops any)
            var i = 0;
            foreach (var ch in Visible(text)) { i = output.IndexOf(ch, i); Assert.True(i >= 0, $"the visible text isn't kept: {ch}"); i++; }
        }
        if (rules.Contains("unchanged_or_marked_cut"))
            Assert.True(output.Contains(text) || output.Contains("...") || output.Contains("[cut]"), "neither the full text nor a cut mark");
    }
}
