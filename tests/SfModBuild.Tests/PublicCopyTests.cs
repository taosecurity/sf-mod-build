using System.Text;
using Xunit;

namespace SfModBuild.Tests;

/// <summary>0.12.0: sf-mod-build public-copy writes a made-up mod's shared files to another folder, a dry run unless
/// --write, and stops on a file there that isn't shared and on a private word in a file or its name.</summary>
public class PublicCopyTests
{
    static int RunApp(out string output, params string[] args)
    {
        var sw = new StringWriter();
        var code = App.Run(args, new FakeHostEnv(), sw);
        output = sw.ToString();
        return code;
    }

    static string P(params string[] parts) => Path.Combine(parts);

    const string Share =
        "\"files\": [\"README.md\", \"build.sh\", \"sfmod.json\", \"Scripts/Source\"], \"leaveOut\": [\"Scripts/Source/MYM/Draft.psc\"], " +
        "\"own\": [\"AGENTS.md\", \"build.sh\"], \"ignored\": [\"release\"], \"words\": \"private-words.txt\"";

    /// <summary>A made-up mod in "mod". Its public folder is "pub".</summary>
    static void MakeMod(TempDir t, string share = Share)
    {
        t.File("mod/sfmod.json", "{ \"plugin\": \"MyMod.esm\", \"version\": \"1.1.0\", \"builder\": { \"command\": [\"python\"], \"args\": [\"{dist}\"] }, \"publicCopy\": { " + share + " } }");
        t.File("mod/README.md", "My Mod\r\nIt opens doors.\r\n");
        t.File("mod/build.sh", "private build");
        t.File("mod/NOTES.md", "SecretMod comes next");
        t.File("mod/private-words.txt", "# never public\nSecretMod\n\nC:\\Mods\\Mine\n");
        t.File("mod/Scripts/Source/MYM/Doors.psc", "ScriptName MYM:Doors\n");
        t.File("mod/Scripts/Source/MYM/Draft.psc", "SecretMod draft");
        t.File("mod/Scripts/Source/MYM/.cache", "SecretMod cache");
        t.File("mod/Scripts/Source/obj/x.txt", "SecretMod build output");
    }

    static int Copy(out string output, TempDir t, params string[] more) =>
        RunApp(out output, new[] { "public-copy", P(t.Path, "mod"), "--to", P(t.Path, "pub") }.Concat(more).ToArray());

    static readonly string[] Shared = { "README.md", "Scripts/Source/MYM/Doors.psc", "sfmod.json" };

    static string[] Files(TempDir t) => !Directory.Exists(P(t.Path, "pub")) ? Array.Empty<string>()
        : Directory.GetFiles(P(t.Path, "pub"), "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(P(t.Path, "pub"), f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public void ADryRunListsAndWriteCopiesOnlyWhatIsShared()
    {
        using var t = new TempDir();
        MakeMod(t);
        Assert.Equal(0, Copy(out var o, t));
        Assert.Contains("dry run: would copy 3 files (3 new, 0 changed); 0 already match", o);
        Assert.Contains("new      Scripts/Source/MYM/Doors.psc", o);
        Assert.Contains("left out Scripts/Source/MYM/Draft.psc (publicCopy.leaveOut)", o);
        Assert.Contains("left out Scripts/Source/MYM/.cache", o);
        Assert.Contains("left out Scripts/Source/obj", o);
        Assert.Contains("AGENTS.md (publicCopy.own) isn't in the public folder yet", o);
        Assert.False(Directory.Exists(P(t.Path, "pub")));

        Assert.Equal(0, Copy(out o, t, "--write"));
        Assert.Contains("RESULT: OK, copied 3 files (3 new, 0 changed)", o);
        Assert.Equal(Shared, Files(t));
        foreach (var f in Shared) Assert.Equal(File.ReadAllBytes(P(t.Path, "mod", f)), File.ReadAllBytes(P(t.Path, "pub", f)));

        Assert.Equal(0, Copy(out o, t));
        Assert.Contains("nothing to copy", o);
        Assert.Contains("matches the 3 files you share", o);
    }

    [Fact]
    public void AnUpdateTakesChangesButNotLineEndingsOrThePublicFoldersOwnFiles()
    {
        using var t = new TempDir();
        MakeMod(t);
        Assert.Equal(0, Copy(out _, t, "--write"));
        t.File("pub/README.md", "My Mod\nIt opens doors.\n");   // as git may check it out
        t.File("pub/build.sh", "public build");
        t.File("pub/release/MyMod.esm", "SecretMod");
        t.File("pub/.git/config", "SecretMod");
        t.File("mod/Scripts/Source/MYM/Doors.psc", "ScriptName MYM:Doors Extends Quest\n");
        Assert.Equal(0, Copy(out var o, t, "--write"));
        Assert.Contains("changed  Scripts/Source/MYM/Doors.psc", o);
        Assert.Contains("copied 1 file (0 new, 1 changed)", o);
        Assert.Contains("own      build.sh", o);
        Assert.Equal("My Mod\nIt opens doors.\n", File.ReadAllText(P(t.Path, "pub", "README.md")));
        Assert.Equal("public build", File.ReadAllText(P(t.Path, "pub", "build.sh")));
        Assert.Equal("ScriptName MYM:Doors Extends Quest\n", File.ReadAllText(P(t.Path, "pub", "Scripts", "Source", "MYM", "Doors.psc")));
    }

    [Fact]
    public void AFileThatIsNotSharedStopsItAndIsNotDeleted()
    {
        using var t = new TempDir();
        MakeMod(t);
        Assert.Equal(0, Copy(out _, t, "--write"));
        t.File("pub/NOTES.md", "mine");
        t.File("pub/tools/a.txt");
        t.File("pub/tools/b.txt");
        t.File("pub/Scripts/Source/MYM/Draft.psc", "an old draft");
        File.Delete(P(t.Path, "mod", "Scripts", "Source", "MYM", "Doors.psc"));   // removed from the project
        t.File("mod/README.md", "new text");
        var before = Files(t);
        Assert.Equal(1, Copy(out var o, t, "--write"));
        Assert.Contains("PROBLEM  NOTES.md is in the public folder, but publicCopy doesn't share it", o);
        Assert.Contains("PROBLEM  tools/ is in the public folder", o);
        // the project's folder MYM shares nothing now, so the public one is named as a whole
        Assert.Contains("PROBLEM  Scripts/ is in the public folder", o);
        Assert.Contains("RESULT: NOT COPIED (3 problems; nothing written)", o);
        Assert.Equal(before, Files(t));
        Assert.StartsWith("My Mod", File.ReadAllText(P(t.Path, "pub", "README.md")));
    }

    [Theory]
    [InlineData("Thanks\nand secretmod too, SECRETMOD\n", "README.md:2 has \"SecretMod\" (publicCopy.words), 2 times")]
    [InlineData("built in c:/mods/mine/x", "README.md:1 has \"C:\\Mods\\Mine\"")]
    [InlineData("{ \"at\": \"C:\\\\Mods\\\\Mine\" }", "README.md:1 has \"C:\\Mods\\Mine\"")]
    public void APrivateWordInASharedFileStopsIt(string text, string says)
    {
        using var t = new TempDir();
        MakeMod(t);
        t.File("mod/README.md", text);
        Assert.Equal(1, Copy(out var o, t, "--write"));
        Assert.Contains(says, o);
        Assert.Contains("RESULT: NOT COPIED (1 problem; nothing written)", o);
        Assert.False(Directory.Exists(P(t.Path, "pub")));
    }

    [Theory]
    [InlineData("utf-8", "", "It grew out of the Secret\nProject build")]
    [InlineData("utf-8", "", "It grew out of the secret\r\n  project build")]
    [InlineData("utf-8", "", "the Secret  Project, the Secret\u00A0Project")]
    [InlineData("utf-16", "\u0001", "the Secret\r\nProject build")]
    public void AWordOfTwoWordsIsFoundAcrossALineEnd(string encoding, string before, string text)
    {
        using var t = new TempDir();
        MakeMod(t);
        t.File("mod/private-words.txt", "Secret Project\n");
        File.WriteAllBytes(P(t.Path, "mod", "README.md"), Encoding.GetEncoding(encoding).GetBytes(before + text));
        Assert.Equal(1, Copy(out var o, t, "--write"));
        Assert.Contains("has \"Secret Project\" (publicCopy.words)", o);
        Assert.Empty(Files(t));
    }

    [Theory]
    [InlineData("SecretProject # the next mod\n", "SecretProject")]
    [InlineData("  SecretProject\t#the next mod\n", "SecretProject")]
    [InlineData("  # SecretProject is the next mod\nDoors#2\n", "Doors#2")]   // a # inside a word is part of it
    public void ACommentAfterAWordIsNotPartOfTheWord(string words, string found)
    {
        using var t = new TempDir();
        MakeMod(t);
        t.File("mod/private-words.txt", words);
        t.File("mod/README.md", "It grew out of SecretProject and Doors#2");
        Assert.Equal(1, Copy(out var o, t, "--write"));
        Assert.Contains($"README.md:1 has \"{found}\" (publicCopy.words). Fix", o);
        Assert.Contains("RESULT: NOT COPIED (1 problem; nothing written)", o);
        Assert.Empty(Files(t));
    }

    [Fact]
    public void WordsAreFoundInNamesOwnFilesAndBinaryFiles()
    {
        using var t = new TempDir();
        MakeMod(t);
        t.File("mod/Scripts/Source/MYM/SecretModDoor.psc");
        t.File("pub/AGENTS.md", "see SecretMod");
        File.WriteAllBytes(P(t.Path, "mod", "Scripts", "Source", "utf8.bin"), Encoding.UTF8.GetBytes("\0\0secretMod"));
        File.WriteAllBytes(P(t.Path, "mod", "Scripts", "Source", "utf16.bin"), new byte[] { 0, 1 }.Concat(Encoding.Unicode.GetBytes("C:/mods/Mine")).ToArray());
        File.WriteAllBytes(P(t.Path, "mod", "Scripts", "Source", "marked.txt"), Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("a\nSecretMod")).ToArray());
        Assert.Equal(1, Copy(out var o, t));
        Assert.Contains("SecretModDoor.psc has \"SecretMod\" (publicCopy.words) in its name", o);
        Assert.Contains("the public folder's own AGENTS.md:1 has \"SecretMod\"", o);
        Assert.Contains("utf8.bin has \"SecretMod\"", o);
        Assert.Contains("utf16.bin has \"C:\\Mods\\Mine\"", o);
        Assert.Contains("marked.txt:2 has \"SecretMod\"", o);
        Assert.Contains("(5 problems", o);
        Assert.Contains("2 files (such as pictures and archives) searched only for words stored as plain text", o);
    }

    [Fact]
    public void AWordIsFoundInAFileOfMixedEncodings()
    {
        // UTF-8 with one pasted Windows-1252 dash
        using var t = new TempDir();
        MakeMod(t);
        t.File("mod/private-words.txt", "M\u00FCller\n");
        File.WriteAllBytes(P(t.Path, "mod", "README.md"), Encoding.UTF8.GetBytes("Doors ").Append((byte)0x96).Concat(Encoding.UTF8.GetBytes(" by\nM\u00FCller")).ToArray());
        Assert.Equal(1, Copy(out var o, t, "--write"));
        Assert.Contains("README.md:2 has \"M\u00FCller\"", o);
        Assert.Empty(Files(t));
    }

    [Fact]
    public void AWordIsFoundInAWindows1252File()
    {
        // 0x9A is an s with a caron there, and a control character in Latin-1
        using var t = new TempDir();
        MakeMod(t);
        t.File("mod/private-words.txt", "Milo\u0161\n");
        File.WriteAllBytes(P(t.Path, "mod", "README.md"), Encoding.Latin1.GetBytes("Doors\nby Milo\u009A"));
        Assert.Equal(1, Copy(out var o, t, "--write"));
        Assert.Contains("README.md:2 has \"Milo\u0161\"", o);
        Assert.Empty(Files(t));
    }

    [Theory]
    [InlineData("utf-8", "\u0001\u0002")]
    [InlineData("utf-8", "\0")]
    [InlineData("utf-16", "\0")]
    [InlineData("windows-1252", "")]
    [InlineData("windows-1252", "\0")]
    public void AnAccentedWordIsFoundWhateverItsLetterCaseAndEncoding(string encoding, string before)
    {
        using var t = new TempDir();
        MakeMod(t);
        t.File("mod/private-words.txt", "Mil\u00F6\u0161 x\n");
        // the stray 0x96 (a Windows-1252 dash) keeps the file from being UTF-8
        byte[] Bytes(string s) => encoding == "windows-1252" ? Encoding.Latin1.GetBytes(s.Replace('\u0160', '\u008A').Replace('\u0161', '\u009A'))
            : (encoding == "utf-8" ? Encoding.UTF8 : Encoding.Unicode).GetBytes(s);
        foreach (var name in new[] { "Mil\u00F6\u0161 x", "MIL\u00D6\u0160 X", "mIL\u00D6\u0161 x" })
        {
            File.WriteAllBytes(P(t.Path, "mod", "README.md"), Encoding.Latin1.GetBytes(before).Append((byte)0x96).Concat(Bytes(name)).ToArray());
            Assert.Equal(1, Copy(out var o, t, "--write"));
            Assert.Contains("has \"Mil\u00F6\u0161 x\"", o);
            Assert.Empty(Files(t));
        }
    }

    [Fact]
    public void AWordWithALetterWindows1252LacksIsFoundOnlyWhole()
    {
        // the capital of the micro sign isn't in Windows-1252, and neither is the letter zhe
        using var t = new TempDir();
        MakeMod(t);
        t.File("mod/private-words.txt", "\u00B5Mod\nZ\u0436mod\n");
        File.WriteAllBytes(P(t.Path, "mod", "README.md"), Encoding.Latin1.GetBytes("\0 \u00B5MOD Zmod"));
        Assert.Equal(1, Copy(out var o, t, "--write"));
        Assert.Contains("has \"\u00B5Mod\"", o);
        Assert.Contains("(1 problem;", o);
    }

    [Fact]
    public void AWordsFileThatIsNotUtf8OrUtf16StopsIt()
    {
        using var t = new TempDir();
        MakeMod(t);
        t.File("mod/README.md", "by M\u00FCller");
        File.WriteAllBytes(P(t.Path, "mod", "private-words.txt"), Encoding.Latin1.GetBytes("M\u00FCller\n"));
        Assert.Equal(2, Copy(out var o, t, "--write"));
        Assert.Contains("private-words.txt (publicCopy.words) isn't UTF-8 text", o);
        Assert.Empty(Files(t));
        File.WriteAllBytes(P(t.Path, "mod", "private-words.txt"), Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("M\u00FCller\n")).ToArray());
        Assert.Equal(1, Copy(out o, t, "--write"));
        Assert.Contains("README.md:1 has \"M\u00FCller\"", o);
        // UTF-16 without its mark is valid UTF-8 with a NUL after each letter, so no word of it would ever be found
        File.WriteAllBytes(P(t.Path, "mod", "private-words.txt"), Encoding.Unicode.GetBytes("Miller\n"));
        Assert.Equal(2, Copy(out o, t, "--write"));
        Assert.Contains("private-words.txt (publicCopy.words) isn't UTF-8 text", o);
    }

    [Fact]
    public void AFileNamedInFilesThatAnotherListCoversIsSaid()
    {
        using var t = new TempDir();
        MakeMod(t, "\"files\": [\"README.md\", \"build.sh\", \"Scripts/Source/MYM/Draft.psc\"], \"leaveOut\": [\"Scripts/Source\"], \"own\": [\"build.sh\"]");
        Assert.Equal(0, Copy(out var o, t));
        Assert.Contains("new      README.md", o);
        Assert.Contains("left out build.sh (publicCopy.own covers it)", o);
        Assert.Contains("left out Scripts/Source/MYM/Draft.psc (publicCopy.leaveOut covers it)", o);
    }

    [Fact]
    public void ALeaveOutNameThatIsNotThereStopsIt()
    {
        // a wrong name would let the file it means go public
        using var t = new TempDir();
        MakeMod(t, "\"files\": [\"README.md\", \"Scripts/Source\"], \"leaveOut\": [\"Scripts/Source/MYM/Darft.psc\"]");
        Assert.Equal(1, Copy(out var o, t, "--write"));
        Assert.Contains("PROBLEM  Scripts/Source/MYM/Darft.psc (publicCopy.leaveOut) isn't there", o);
        Assert.Empty(Files(t));
    }

    [Fact]
    public void AFileNamedInFilesIsNotCalledLeftOut()
    {
        using var t = new TempDir();
        MakeMod(t, "\"files\": [\"Scripts/Source\", \"Scripts/Source/MYM/.cache\"], \"leaveOut\": [\"Scripts/Source/MYM/Draft.psc\"]");
        Assert.Equal(0, Copy(out var o, t));
        Assert.Contains("new      Scripts/Source/MYM/.cache", o);
        Assert.DoesNotContain("left out Scripts/Source/MYM/.cache", o);
        Assert.Contains("left out Scripts/Source/obj", o);
    }

    [Fact]
    public void TheWordsFileIsNeverShared()
    {
        using var t = new TempDir();
        MakeMod(t, "\"files\": [\"private-words.txt\"], \"words\": \"private-words.txt\"");
        Assert.Equal(1, Copy(out var o, t, "--write"));
        Assert.Contains("private-words.txt is the words file itself", o);
        Assert.Empty(Files(t));
    }

    [Fact]
    public void AMissingOrEmptyWordsFileStopsItAndNoneIsSaid()
    {
        using var t = new TempDir();
        MakeMod(t);
        t.File("mod/private-words.txt", "# nothing yet\n\n");
        Assert.Equal(2, Copy(out var o, t, "--write"));
        Assert.Contains("holds no word", o);
        File.Delete(P(t.Path, "mod", "private-words.txt"));
        Assert.Equal(2, Copy(out o, t, "--write"));
        Assert.Contains("there is no words file", o);
        Assert.Empty(Files(t));

        MakeMod(t, "\"files\": [\"README.md\"]");
        Assert.Equal(0, Copy(out o, t, "--write"));
        Assert.Contains("no file is searched for private words", o);
        Assert.Equal(new[] { "README.md" }, Files(t));
    }

    [Fact]
    public void AWriteThatFailsPutsEverythingBack()
    {
        using var t = new TempDir();
        MakeMod(t);
        t.File("pub/README.md", "old text");
        t.Dir("pub/sfmod.json");   // a folder where the last file goes
        Assert.Equal(2, Copy(out var o, t, "--write"));
        Assert.Contains("sfmod.json couldn't be written", o);
        Assert.Contains("The public folder is as it was", o);
        Assert.Equal(new[] { "README.md" }, Files(t));
        Assert.Equal("old text", File.ReadAllText(P(t.Path, "pub", "README.md")));
        Assert.False(Directory.Exists(P(t.Path, "pub", "Scripts")));
    }

    /// <summary>A junction on Windows (any account may make one), a symbolic link elsewhere.</summary>
    static void LinkFolder(string link, string to)
    {
        if (!OperatingSystem.IsWindows()) { Directory.CreateSymbolicLink(link, to); return; }
        using var mk = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{to}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        mk.StandardOutput.ReadToEnd();
        mk.WaitForExit();
        Assert.True(new DirectoryInfo(link).LinkTarget != null, "mklink /J failed");
    }

    [Fact]
    public void ALinkIsNeverFollowed()
    {
        using var t = new TempDir();
        MakeMod(t);
        t.File("elsewhere/private.txt", "mine");
        t.Dir("pub");
        LinkFolder(P(t.Path, "mod", "Scripts", "Source", "Linked"), P(t.Path, "elsewhere"));
        LinkFolder(P(t.Path, "pub", "Scripts"), P(t.Path, "elsewhere"));
        Assert.Equal(1, Copy(out var o, t, "--write"));
        Assert.Contains("Scripts/Source/Linked is a link to", o);
        Assert.Contains("Scripts in the public folder is a link to", o);
        Assert.Equal(new[] { "private.txt" }, Directory.GetFiles(P(t.Path, "elsewhere")).Select(Path.GetFileName));
    }

    [Fact]
    public void ALongPathIsNamed()
    {
        using var t = new TempDir();
        MakeMod(t);
        var name = new string('n', 150) + ".txt";
        t.File("mod/Scripts/Source/" + name);
        Assert.Equal(0, Copy(out var o, t));
        Assert.Contains("WARNING  the longest path has 169 characters", o);
        Assert.Contains("own path has at most 89", o);
    }

    [Theory]
    [InlineData("mod")]
    [InlineData("mod/public")]
    [InlineData(".")]
    [InlineData("mod/README.md")]
    public void AFolderThatIsNotApartFromTheProjectIsRefused(string to)
    {
        using var t = new TempDir();
        MakeMod(t);
        Assert.Equal(2, RunApp(out var o, "public-copy", P(t.Path, "mod"), "--to", P(t.Path, to), "--write"));
        Assert.Contains("RESULT: CANNOT COPY (--to", o);
        Assert.False(Directory.Exists(P(t.Path, "mod", "public")));
    }

    [Fact]
    public void WhatIsMissingIsSaid()
    {
        using var t = new TempDir();
        MakeMod(t, "\"files\": [\"README.md\", \"LICENCE\"]");
        Assert.Equal(1, Copy(out var o, t, "--write"));
        Assert.Contains("LICENCE (publicCopy.files) isn't there", o);
        Assert.Equal(2, RunApp(out o, "public-copy", P(t.Path, "mod")));
        Assert.Contains("the public folder is missing", o);
        t.File("mod/sfmod.json", "{ \"plugin\": \"MyMod.esm\", \"version\": \"1.1.0\", \"builder\": { \"command\": [\"python\"], \"args\": [\"{dist}\"] } }");
        Assert.Equal(2, Copy(out o, t));
        Assert.Contains("has no \"publicCopy\" section", o);
    }

    [Theory]
    [InlineData("", "publicCopy.files")]
    [InlineData("\"files\": \"README.md\"", "publicCopy.files")]
    [InlineData("\"files\": [\"../Other/README.md\"]", "isn't a file or folder inside the mod's folder")]
    [InlineData("\"files\": [\".\"]", "isn't a file or folder inside the mod's folder")]
    [InlineData("\"files\": [\"*.md\"]", "wildcard")]
    [InlineData("\"files\": [\"README.md\"], \"leaveout\": []", "publicCopy.leaveout")]
    public void AWrongSectionIsNamed(string share, string says)
    {
        using var t = new TempDir();
        MakeMod(t, share);
        var code = Copy(out var o, t);
        // an unknown field is a warning, which validate shows
        if (share.Contains("leaveout")) RunApp(out o, "validate", P(t.Path, "mod"));
        else Assert.Equal(2, code);
        Assert.Contains(says, o);
    }

    /// <summary>git's own folder holds the whole private history, so it is never shared, not even by name.</summary>
    [Theory]
    [InlineData("", "")]
    [InlineData("", "/config")]
    [InlineData("Scripts/", "/config")]
    public void GitsOwnFolderIsNeverShared(string before, string after)
    {
        using var t = new TempDir();
        var git = before + "." + "git";
        MakeMod(t, $"\"files\": [\"README.md\", \"{git}{after}\"]");
        t.File($"mod/{git}/config", "made-up settings");
        Assert.Equal(2, Copy(out var o, t, "--write"));
        Assert.Contains("publicCopy.files: ", o);
        Assert.Contains($"\"{git}{after}\" is git's own folder or in it", o);
        Assert.Empty(Files(t));
    }

    [Fact]
    public void FilesWithNamesLikeGitsAreShared()
    {
        using var t = new TempDir();
        var git = "." + "git";
        MakeMod(t, $"\"files\": [\"{git}ignore\", \"{git}hub\"]");
        t.File($"mod/{git}ignore", "bin/\n");
        t.File($"mod/{git}hub/workflows/ci.yml", "on: push\n");
        Assert.True(Copy(out var o, t, "--write") == 0, o);
        Assert.Equal(new[] { $"{git}hub/workflows/ci.yml", $"{git}ignore" }, Files(t));
    }
}
