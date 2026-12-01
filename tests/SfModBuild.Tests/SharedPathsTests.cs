// Shared test set 5 (paths-and-programs), read from tests/shared as tools\pmt\shared-tests\DESIGN.md says: the
// program lookup (PathSearch) and the path spellings (Common.Same / Common.Under). One theory row per case id.
using System.Text.Json;
using Xunit;

namespace SfModBuild.Tests;

public class SharedPathsTests
{
    static JsonElement Doc()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "shared", "paths-and-programs.json");
        return JsonDocument.Parse(File.ReadAllText(file)).RootElement;
    }

    static HashSet<string> KnownLimits()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "shared", "ADOPTION.json");
        return JsonDocument.Parse(File.ReadAllText(file)).RootElement.GetProperty("known_limits")
            .EnumerateObject().Select(p => p.Name).ToHashSet();
    }

    static IEnumerable<object[]> Ids(string section) =>
        Doc().GetProperty(section).EnumerateArray().Select(c => new object[] { c.GetProperty("id").GetString()! });

    public static IEnumerable<object[]> LookupIds() => Ids("lookup");
    public static IEnumerable<object[]> SpellingIds() => Ids("spellings");

    static JsonElement Case(string section, string id) =>
        Doc().GetProperty(section).EnumerateArray().First(c => c.GetProperty("id").GetString() == id);

    [Fact]
    public void The_copy_is_there_and_every_case_has_a_row()
    {
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "shared", "ADOPTION.json")));
        Assert.True(LookupIds().Count() >= 11);
        Assert.True(SpellingIds().Count() >= 14);
    }

    [Theory]
    [MemberData(nameof(LookupIds))]
    public void Lookup_case(string id)
    {
        var c = Case("lookup", id);
        if (c.TryGetProperty("only_if", out var oi) && oi.GetString() == "windows" && !OperatingSystem.IsWindows()) return;
        if (c.TryGetProperty("kind", out var kind) && kind.GetString() == "system_tool") return; // not a PathSearch case

        using var t = new TempDir();
        var cwd = t.Dir("cwd");
        string Prog(string n) => n == "$PROG" ? (OperatingSystem.IsWindows() ? "tool.exe" : "tool") : n;
        void Make(string folder, IEnumerable<string> files)
        {
            Directory.CreateDirectory(folder);
            foreach (var f in files)
            {
                var p = Path.Combine(folder, Prog(f));
                File.WriteAllText(p, "x");
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(p, UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.UserWrite);
            }
        }
        if (c.TryGetProperty("cwd_files", out var cf)) Make(cwd, cf.EnumerateArray().Select(x => x.GetString()!));

        var entries = new List<string>();
        if (c.TryGetProperty("path", out var path))
            foreach (var e in path.EnumerateArray())
            {
                var files = e.TryGetProperty("files", out var fl) ? fl.EnumerateArray().Select(x => x.GetString()!).ToList() : new List<string>();
                if (e.TryGetProperty("dir", out var dir))
                {
                    var full = Path.Combine(t.Path, dir.GetString()!.Replace('/', Path.DirectorySeparatorChar));
                    Make(full, files);
                    entries.Add(e.TryGetProperty("quoted", out var q) && q.GetBoolean() ? "\"" + full + "\"" : full);
                }
                else if (e.TryGetProperty("entry", out var entry)) entries.Add(entry.GetString()!);
                else if (e.TryGetProperty("relative", out var rel))
                {
                    Make(Path.Combine(cwd, rel.GetString()!), files);
                    entries.Add(rel.GetString()!);
                }
            }

        var env = new FakeHostEnv { IsWindows = OperatingSystem.IsWindows() };
        env.Vars["PATH"] = string.Join(Path.PathSeparator, entries);
        var query = c.GetProperty("query").GetString()!.Replace("{T}", t.Path.Replace('\\', '/'));
        var expect = c.GetProperty("expect");

        var saved = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = cwd;
            if (expect.TryGetProperty("given", out _))
            {
                // a path with a folder part is the user's choice and is never searched (the callers use it as given)
                var given = query.Replace("$PROG", Prog("$PROG")).Replace('/', Path.DirectorySeparatorChar);
                Assert.True(Path.IsPathRooted(given) && File.Exists(given));
                return;
            }
            var found = PathSearch.Find(env, Prog(query == "$PROG" ? "tool" : query));
            if (expect.GetProperty("found").ValueKind == JsonValueKind.Null) Assert.Null(found);
            else
            {
                Assert.NotNull(found);
                var want = Path.GetFullPath(Path.Combine(t.Path, expect.GetProperty("found").GetString()!.Replace('/', Path.DirectorySeparatorChar)));
                Assert.Equal(want, Path.GetFullPath(Path.GetDirectoryName(found!)!).TrimEnd(Path.DirectorySeparatorChar), ignoreCase: OperatingSystem.IsWindows());
            }
        }
        finally { Environment.CurrentDirectory = saved; }
    }

    [Theory]
    [MemberData(nameof(SpellingIds))]
    public void Spelling_case(string id)
    {
        var c = Case("spellings", id);
        if (KnownLimits().Contains(id)) return; // recorded in tests/shared/ADOPTION.json and the README's Known limits
        var flavor = c.GetProperty("flavor").GetString();
        if (flavor == "windows" && !OperatingSystem.IsWindows()) return;
        if (flavor == "posix" && OperatingSystem.IsWindows()) return;
        var a = Common.Full(c.GetProperty("a").GetString()!);
        var b = Common.Full(c.GetProperty("b").GetString()!);
        var got = c.GetProperty("relation").GetString() == "same" ? Common.Same(a, b) : Common.Same(a, b) || Common.Under(a, b);
        Assert.Equal(c.GetProperty("expect").GetBoolean(), got);
    }
}
