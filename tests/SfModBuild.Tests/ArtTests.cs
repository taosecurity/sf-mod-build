using System.Diagnostics;
using SkiaSharp;
using Xunit;

namespace SfModBuild.Tests;

/// <summary>0.12.0: sf-mod-build art makes a made-up mod's store pictures from drawn shapes. The font is one the system
/// has, so nothing here depends on exact text sizes.</summary>
public class ArtTests
{
    static readonly SKColor Red = new(200, 30, 30), Green = new(30, 160, 60), Blue = new(40, 70, 200), Yellow = new(220, 200, 40);

    static int RunApp(out string output, params string[] args)
    {
        var sw = new StringWriter();
        var code = App.Run(args, new FakeHostEnv(), sw);
        output = sw.ToString();
        return code;
    }

    static string P(params string[] parts) => Path.Combine(parts);

    /// <summary>A plain sans-serif font: Arial on Windows, else Liberation Sans (Google Chrome's package needs it) or DejaVu Sans.</summary>
    static readonly string FontFile = (OperatingSystem.IsWindows()
            ? new[] { P(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf") }
            : Directory.EnumerateFiles("/usr/share/fonts", "*.ttf", SearchOption.AllDirectories)
                .Where(f => Path.GetFileName(f) is "LiberationSans-Regular.ttf" or "DejaVuSans.ttf").ToArray())
        .FirstOrDefault(File.Exists) ?? throw new InvalidOperationException("these tests need Arial (Windows), Liberation Sans or DejaVu Sans (Linux). Fix: install fonts-liberation");

    /// <summary>A made-up snapshot, 1600x900: four quarters, red and green above blue and yellow.</summary>
    static void Shot(TempDir t, string name = "shots/a.png", int width = 1600, int height = 900)
    {
        using var b = new SKBitmap(width, height);
        using (var c = new SKCanvas(b))
            foreach (var (x, y, color) in new[] { (0, 0, Red), (1, 0, Green), (0, 1, Blue), (1, 1, Yellow) })
            {
                using var paint = new SKPaint { Color = color };
                c.DrawRect(x * width / 2, y * height / 2, width / 2, height / 2, paint);
            }
        using var data = b.Encode(SKEncodedImageFormat.Png, 100);
        t.File("mod/" + name);
        File.WriteAllBytes(P(t.Path, "mod", name), data.ToArray());
    }

    static void Mod(TempDir t, string art) =>
        t.File("mod/sfmod.json", "{ \"plugin\": \"MyMod.esm\", \"version\": \"1.0.0\", \"builder\": { \"command\": [\"python\"], \"args\": [\"{dist}\"] }, \"art\": { \"font\": \""
            + FontFile.Replace('\\', '/') + "\", " + art + " } }");

    static string Picture(string size, string file, string more = "", string source = "shots/a.png") =>
        $"{{ \"size\": \"{size}\", \"file\": \"{file}\", \"source\": \"{source}\"{(more == "" ? "" : ", " + more)} }}";

    static void Pictures(TempDir t, params string[] pictures) => Mod(t, $"\"pictures\": [{string.Join(", ", pictures)}]");

    static int Art(out string output, TempDir t, params string[] more) => RunApp(out output, new[] { "art", P(t.Path, "mod") }.Concat(more).ToArray());

    static string Out(TempDir t, params string[] parts) => P(new[] { t.Path, "mod", "store", "pictures" }.Concat(parts).ToArray());

    static SKBitmap Load(TempDir t, params string[] parts) => SKBitmap.Decode(Out(t, parts)) ?? throw new Exception("not a picture");

    static void Near(SKColor want, SKColor got, int by = 6) =>
        Assert.True(Math.Abs(want.Red - got.Red) <= by && Math.Abs(want.Green - got.Green) <= by && Math.Abs(want.Blue - got.Blue) <= by, $"wanted {want}, got {got}");

    /// <summary>What the pixels a test picks cover.</summary>
    static SKRectI Where(SKBitmap b, Func<SKColor, bool> pick)
    {
        var (l, t, r, m) = (b.Width, b.Height, -1, -1);
        for (var y = 0; y < b.Height; y++)
            for (var x = 0; x < b.Width; x++)
                if (pick(b.GetPixel(x, y))) (l, t, r, m) = (Math.Min(l, x), Math.Min(t, y), Math.Max(r, x), Math.Max(m, y));
        return new(l, t, r + 1, m + 1);
    }

    static bool White(SKColor c) => c.Red > 235 && c.Green > 235 && c.Blue > 235;

    const string Title = "\"title\": { \"lines\": [\"MY MOD\"], \"subtitle\": \"OPENS DOORS\", \"height\": 60, \"bar\": \"right\" }";

    [Fact]
    public void EverySizeIsMadeAndADryRunWritesNothing()
    {
        using var t = new TempDir();
        Shot(t);
        Pictures(t, SfModBuild.Art.Sizes.Select(s => Picture(s.Name, s.Name + ".png")).Append(Picture("nexus-gallery", "small.jpg")).ToArray());
        Assert.Equal(0, Art(out var o, t));
        Assert.Contains("RESULT: OK, dry run: would write 8 pictures (8 new, 0 replaced)", o);
        Assert.False(Directory.Exists(Out(t)));

        Assert.Equal(0, Art(out o, t, "--write"));
        Assert.Contains("RESULT: OK, wrote 8 pictures", o);
        foreach (var s in SfModBuild.Art.Sizes)
        {
            using var b = Load(t, s.Site, s.Name + ".png");
            Assert.Equal((s.Width, s.Height), (b.Width, b.Height));
            Assert.True(s.Left >= 0 && s.Top >= 0 && s.Left < s.Right && s.Top < s.Bottom && s.Right <= s.Width && s.Bottom <= s.Height, s.Name);
        }
        Assert.Equal(new byte[] { 0xFF, 0xD8 }, File.ReadAllBytes(Out(t, "nexus", "small.jpg"))[..2]);

        Assert.Equal(0, Art(out o, t, "--write"));
        Assert.Contains("RESULT: OK, nothing to write: 8 pictures already the same", o);
    }

    [Fact]
    public void TheCropIsScaledToTheSizeAndNotStretched()
    {
        using var t = new TempDir();
        Shot(t);
        // the middle 800x450 of the snapshot: its quarters meet in the middle of the picture
        Pictures(t, Picture("nexus-main", "main.png", "\"crop\": [400, 225, 800]"), Picture("creations-preview", "all.png"), Picture("nexus-square", "square.png"));
        Assert.Equal(0, Art(out var o, t, "--write"));
        using var b = Load(t, "nexus", "main.png");
        Near(Red, b.GetPixel(950, 530));
        Near(Green, b.GetPixel(970, 530));
        Near(Blue, b.GetPixel(950, 550));
        Near(Yellow, b.GetPixel(970, 550));
        using var small = Load(t, "creations", "all.png");
        Near(Red, small.GetPixel(445, 245));
        Near(Yellow, small.GetPixel(455, 260));
        // no crop: as much of the middle as fits, so the square shows both sides
        using var square = Load(t, "nexus", "square.png");
        Near(Red, square.GetPixel(530, 530));
        Near(Yellow, square.GetPixel(550, 550));
        Assert.DoesNotContain("past the snapshot", o);
    }

    [Fact]
    public void ABigReductionKeepsFineDetailEven()
    {
        using var t = new TempDir();
        // every fourth row is white, so a quarter-size picture is dark gray; a scaler that skips rows misses the white ones
        using (var b = new SKBitmap(3600, 2024))
        {
            using (var c = new SKCanvas(b))
            {
                c.Clear(SKColors.Black);
                using var paint = new SKPaint { Color = SKColors.White };
                for (var y = 0; y < b.Height; y += 4) c.DrawRect(0, y, b.Width, 1, paint);
            }
            using var data = b.Encode(SKEncodedImageFormat.Png, 100);
            t.File("mod/shots/a.png");
            File.WriteAllBytes(P(t.Path, "mod", "shots", "a.png"), data.ToArray());
        }
        Pictures(t, Picture("creations-preview", "p.png"));
        Assert.Equal(0, Art(out _, t, "--write"));
        using var p = Load(t, "creations", "p.png");
        for (var y = 50; y < 450; y++) Near(new SKColor(64, 64, 64), p.GetPixel(450, y), 12);
    }

    [Fact]
    public void PastTheEdgeIsFilledFromTheSnapshot()
    {
        using var t = new TempDir();
        Shot(t);
        Pictures(t, Picture("creations-header", "h.png", "\"crop\": [-600, 0, 2800]"));
        Assert.Equal(0, Art(out var o, t, "--write"));
        Assert.Contains("the crop goes 600 pixels past the snapshot (filled with a blurred mirror image)", o);
        using var b = Load(t, "creations", "h.png");
        Near(Red, b.GetPixel(5, 5));
        Near(Green, b.GetPixel(3630, 5));
        Near(Red, b.GetPixel(1400, 200));
        Assert.True(Where(b, c => c.Red < 25 && c.Green < 25).Width <= 0);   // no dark gap where the two meet
    }

    [Fact]
    public void ACropPastOneEdgeStaysSharpAtAnEdgeItEndsOn()
    {
        // past the top only; the right edge comes out as 1299.9999 of 1300
        using var t = new TempDir();
        using (var b = new SKBitmap(2560, 1440))
        {
            using (var c = new SKCanvas(b))
            {
                c.Clear(SKColors.Black);
                using var paint = new SKPaint { Color = SKColors.White };
                for (var x = 40; x < b.Width; x += 80) c.DrawRect(x, 0, 40, b.Height, paint);   // the last stripe is white
            }
            using var data = b.Encode(SKEncodedImageFormat.Png, 100);
            t.File("mod/shots/a.png");
            File.WriteAllBytes(P(t.Path, "mod", "shots", "a.png"), data.ToArray());
        }
        Pictures(t, Picture("nexus-banner", "b.png", "\"crop\": [100, -50, 2460]"));
        Assert.Equal(0, Art(out var o, t, "--write"));
        Assert.Contains("the crop goes 50 pixels past the snapshot", o);
        using var p = Load(t, "nexus", "b.png");
        Near(SKColors.White, p.GetPixel(1297, 200));
        Near(SKColors.Black, p.GetPixel(1268, 200));
    }

    [Fact]
    public void ACoveredRectangleShowsNothingOfTheSnapshot()
    {
        using var t = new TempDir();
        Shot(t);
        Pictures(t, Picture("nexus-main", "main.png", "\"cover\": [[0, 0, 160, 90, \"#ffffff\"], [1500, 800, 500, 500]]"));
        Assert.Equal(0, Art(out var o, t, "--write"));
        using var b = Load(t, "nexus", "main.png");
        var white = Where(b, White);
        Assert.Equal((0, 0), (white.Left, white.Top));
        Assert.InRange(white.Right, 191, 193);
        Assert.InRange(white.Bottom, 107, 109);
        Near(new SKColor(8, 12, 16), b.GetPixel(1900, 1070));

        Pictures(t, Picture("nexus-main", "main.png", "\"cover\": [[1700, 0, 160, 90]]"));
        Assert.Equal(1, Art(out o, t));
        Assert.Contains("the \"cover\" rectangle [1700, 0, 160, 90] is outside the snapshot, which is 1600x900", o);
    }

    [Theory]
    [InlineData("nexus-banner")]
    [InlineData("nexus-square")]
    [InlineData("creations-preview")]
    [InlineData("creations-header")]
    public void ATitleInTheVisibleAreaIsDrawnThere(string name)
    {
        using var t = new TempDir();
        Shot(t);
        Pictures(t, Picture(name, "x.png", Title));
        Assert.Equal(0, Art(out var o, t, "--write"));
        var s = SfModBuild.Art.Sizes.Single(x => x.Name == name);
        using var b = Load(t, s.Site, "x.png");
        var ink = Where(b, White);
        Assert.True(ink.Left >= s.Left && ink.Top >= s.Top && ink.Right <= s.Right && ink.Bottom <= s.Bottom, $"{ink}");
        Assert.InRange(ink.Height, 55, 70);   // "height" is a capital letter's
        Assert.InRange(ink.MidX, (s.Left + s.Right) / 2 - 4, (s.Left + s.Right) / 2 + 4);
        Assert.Contains("; title x ", o);
        // the bar darkens the title's side and leaves the other alone
        Near(new SKColor(20, 30, 25), b.GetPixel(b.Width - 3, 3), 25);
        Near(Red, b.GetPixel(3, 3));
    }

    [Fact]
    public void ATitleOutsideTheVisibleAreaStopsEveryPicture()
    {
        using var t = new TempDir();
        Shot(t);
        // under the page's own title at the banner's left, and too big for the header's middle
        Pictures(t, Picture("nexus-main", "fine.png"),
            Picture("nexus-banner", "banner.png", "\"title\": { \"lines\": [\"MY MOD\"], \"height\": 60, \"center\": [650, 140] }"),
            Picture("creations-header", "header.png", "\"title\": { \"lines\": [\"MY MOD\", \"RELOADED\"], \"height\": 300 }"));
        Assert.Equal(1, Art(out var o, t, "--write"));
        Assert.Matches(@"PROBLEM  nexus/banner\.png: the title covers x \d+ to \d+, y \d+ to \d+, and in a nexus-banner picture it must stay in x 690 to 1290, y 8 to 285", o);
        Assert.Contains("Fix: move title.center, or make title.height smaller", o);
        Assert.Contains("PROBLEM  creations/header.png: the title covers", o);
        Assert.Contains("RESULT: NO PICTURES (2 problems; nothing written)", o);
        Assert.False(Directory.Exists(Out(t)));
    }

    [Fact]
    public void ACaptionBarIsUnderTheSceneAndALongCaptionIsRefused()
    {
        using var t = new TempDir();
        Shot(t);
        string With(string caption, string size = "nexus-gallery") => $"\"tag\": \"MY MOD\", \"accent\": \"#00ff00\", \"pictures\": [{Picture(size, "g.png", $"\"crop\": [0, 0, 1600], \"caption\": \"{caption}\"")}]";
        Mod(t, With("The new door"));
        Assert.Equal(0, Art(out var o, t, "--write"));
        using (var b = Load(t, "nexus", "g.png"))
        {
            Near(Blue, b.GetPixel(10, 950));
            Near(new SKColor(0, 255, 0), b.GetPixel(10, 961));
            Near(new SKColor(8, 12, 16), b.GetPixel(10, 1070));
            var ink = Where(b, c => c.Red > 200 && c.Green > 200 && c.Blue > 200);
            Assert.InRange(ink.Left, 55, 70);
            Assert.True(ink.Top > 970 && ink.Bottom < 1070 && ink.Right < 960, $"{ink}");
            // the tag ends at the right margin
            Assert.InRange(Where(b, c => c.Green > 200 && c.Red < 60 && c.Blue < 60).Width, 1900, 1920);
            var tag = 0;
            for (var y = 970; y < 1075; y++) for (var x = 1500; x < 1870; x++) if (b.GetPixel(x, y).Green > 200) tag++;
            Assert.True(tag > 200, $"{tag} pixels of the tag");
        }

        Mod(t, With(string.Join(" ", Enumerable.Repeat("The new door opens", 20))));
        Assert.Equal(1, Art(out o, t));
        Assert.Contains("the caption is too long for its bar. Fix: cut it to about ", o);

        // the game cuts off the preview's bottom, where the bar would be
        Mod(t, With("The new door", "creations-preview"));
        Assert.Equal(1, Art(out o, t));
        Assert.Contains("the caption covers x ", o);
        Assert.Contains("Fix: leave the caption out of this size", o);
    }

    [Fact]
    public void ATagThatLeavesNoRoomForTheCaptionIsNamed()
    {
        using var t = new TempDir();
        Shot(t);
        Mod(t, $"\"tag\": \"{string.Join(" ", Enumerable.Repeat("MY MOD OPENS DOORS", 8))}\", \"pictures\": [{Picture("nexus-gallery", "g.png", "\"caption\": \"The new door\"")}]");
        Assert.Equal(1, Art(out var o, t));
        Assert.Contains("art.tag leaves too little room for the caption. Fix: shorten art.tag", o);
        Assert.DoesNotContain("the caption is too long", o);
    }

    [Fact]
    public void ASnapshotStoredTurnedIsRefused()
    {
        // a photo program may keep the pixels and only mark the picture as turned, so crop and cover would miss
        using var t = new TempDir();
        Shot(t);
        using var b = SKBitmap.Decode(P(t.Path, "mod", "shots", "a.png"));
        using var data = b.Encode(SKEncodedImageFormat.Jpeg, 95);
        var plain = data.ToArray();
        byte[] Marked(byte turn) => plain[..2]
            .Concat(new byte[] { 0xFF, 0xE1, 0, 34 }).Concat("Exif\0\0II*\0"u8.ToArray())
            .Concat(new byte[] { 8, 0, 0, 0, 1, 0, 0x12, 1, 3, 0, 1, 0, 0, 0, turn, 0, 0, 0, 0, 0, 0, 0 }).Concat(plain[2..]).ToArray();
        Pictures(t, Picture("nexus-banner", "banner.png", source: "shots/a.jpg"));
        File.WriteAllBytes(P(t.Path, "mod", "shots", "a.jpg"), Marked(6));
        Assert.Equal(1, Art(out var o, t, "--write"));
        Assert.Contains("a.jpg is marked as turned (EXIF)", o);
        Assert.False(File.Exists(Out(t, "nexus", "banner.png")));
        File.WriteAllBytes(P(t.Path, "mod", "shots", "a.jpg"), Marked(1));   // marked as the right way up
        Assert.Equal(0, Art(out o, t, "--write"));
    }

    [Fact]
    public void ASnapshotIsNeverWrittenOver()
    {
        using var t = new TempDir();
        Shot(t, "store/pictures/nexus/main.png");
        var before = File.ReadAllBytes(Out(t, "nexus", "main.png"));
        // the second picture reads what the first one would write
        Pictures(t, Picture("nexus-main", "MAIN.png", source: "store/pictures/nexus/main.png"));
        Assert.Equal(1, Art(out var o, t, "--write"));
        Assert.Contains("it would be written over store/pictures/nexus/main.png, which is a snapshot art reads", o);
        Assert.Equal(before, File.ReadAllBytes(Out(t, "nexus", "main.png")));
    }

    [Fact]
    public void AnOlderPictureIsReplacedOnlyWithWrite()
    {
        using var t = new TempDir();
        Shot(t);
        t.File("mod/store/pictures/nexus/main.png", "the last one");
        Pictures(t, Picture("nexus-main", "main.png"));
        Assert.Equal(0, Art(out var o, t));
        Assert.Contains("replaces nexus/main.png", o);
        Assert.Equal("the last one", File.ReadAllText(Out(t, "nexus", "main.png")));
        Assert.Equal(0, Art(out o, t, "--write"));
        Assert.Contains("wrote 1 picture (0 new, 1 replaced)", o);
        Assert.Equal(1920, Load(t, "nexus", "main.png").Width);
        Assert.Single(Directory.GetFiles(Out(t, "nexus")));
    }

    [Fact]
    public void ABadInputIsNamedWithAFix()
    {
        using var t = new TempDir();
        Shot(t);
        t.File("mod/shots/text.png", "not a picture");
        var whole = File.ReadAllBytes(P(t.Path, "mod", "shots", "a.png"));
        File.WriteAllBytes(P(t.Path, "mod", "shots", "cut.png"), whole[..(whole.Length / 2)]);
        Pictures(t, Picture("nexus-main", "1.png", source: "shots/none.png"), Picture("nexus-main", "2.png", source: "shots/text.png"),
            Picture("nexus-main", "3.png", source: "shots/cut.png"), Picture("nexus-main", "4.png", "\"crop\": [1600, 0, 800]"),
            Picture("nexus-main", "5.png", "\"title\": { \"lines\": [\"MY \\uE123 MOD\"], \"height\": 60 }"));
        Assert.Equal(1, Art(out var o, t, "--write"));
        Assert.Contains("nexus/1.png: there is no snapshot shots/none.png", o);
        Assert.Contains("text.png isn't a picture art can read", o);
        Assert.Contains("cut.png is damaged or cut short", o);
        Assert.Contains("nexus/4.png: its crop is outside the snapshot, which is 1600x900", o);
        Assert.Contains("nexus/5.png: the font ", o);
        Assert.Contains("which the title uses", o);
        Assert.False(Directory.Exists(Out(t)));

        t.File("mod/font.ttf", "not a font");
        var json = File.ReadAllText(P(t.Path, "mod", "sfmod.json"));
        t.File("mod/sfmod.json", json.Replace(FontFile.Replace('\\', '/'), "font.ttf"));
        Assert.Equal(1, Art(out o, t));
        Assert.Contains("font.ttf (art.font) isn't a font art can read", o);
        t.File("mod/sfmod.json", json.Replace(FontFile.Replace('\\', '/'), "none.ttf"));
        Assert.Equal(1, Art(out o, t));
        Assert.Contains("there is no font file", o);
    }

    [Theory]
    [InlineData("\"pictures\": []", "art.pictures: it isn't a list with at least one picture")]
    [InlineData("\"pictures\": [{ \"size\": \"nexus-baner\", \"file\": \"a.png\", \"source\": \"a.png\" }]", "\"nexus-baner\" isn't a size art knows")]
    [InlineData("\"pictures\": [{ \"size\": \"nexus-main\", \"file\": \"../a.png\", \"source\": \"a.png\" }]", "\"../a.png\" isn't a plain file name ending in .png or .jpg")]
    [InlineData("\"pictures\": [{ \"size\": \"nexus-main\", \"file\": \"a.gif\", \"source\": \"a.png\" }]", "\"a.gif\" isn't a plain file name ending in .png or .jpg")]
    [InlineData("\"pictures\": [{ \"size\": \"nexus-main\", \"file\": \"a.png\", \"source\": \"a.png\", \"crop\": [0, 0] }]", "art.pictures[0].crop: it isn't a list of 3 whole numbers")]
    [InlineData("\"pictures\": [{ \"size\": \"nexus-main\", \"file\": \"a.png\", \"source\": \"a.png\", \"crop\": [0, 0, 0] }]", "art.pictures[0].crop: its width is less than 1")]
    [InlineData("\"pictures\": [{ \"size\": \"nexus-main\", \"file\": \"a.png\", \"source\": \"a.png\", \"cover\": [[0, 0, 5]] }]", "art.pictures[0].cover[0]: it isn't a rectangle")]
    [InlineData("\"pictures\": [{ \"size\": \"nexus-main\", \"file\": \"a.png\", \"source\": \"a.png\", \"cover\": [[0, 0, 5, 5, \"red\"]] }]", "\"red\" isn't a color")]
    [InlineData("\"pictures\": [{ \"size\": \"nexus-main\", \"file\": \"a.png\", \"source\": \"a.png\", \"title\": { \"lines\": [\"A\"] } }]", "art.pictures[0].title.height: it isn't a whole number from 8")]
    [InlineData("\"pictures\": [{ \"size\": \"nexus-main\", \"file\": \"a.png\", \"source\": \"a.png\", \"title\": { \"lines\": [\"A\"], \"height\": 60, \"bar\": \"middle\" } }]", "\"middle\" isn't a side")]
    [InlineData("\"pictures\": [{ \"size\": \"nexus-main\", \"file\": \"a.png\", \"source\": \"a.png\" }, { \"size\": \"nexus-square\", \"file\": \"A.png\", \"source\": \"a.png\" }]", "2 pictures would be nexus/a.png")]
    [InlineData("\"out\": \"../pictures\", \"pictures\": [{ \"size\": \"nexus-main\", \"file\": \"a.png\", \"source\": \"a.png\" }]", "isn't a folder inside the mod's folder")]
    public void AMistakeInTheProjectFileIsNamed(string art, string message)
    {
        using var t = new TempDir();
        Mod(t, art);
        Assert.Equal(2, Art(out var o, t));
        Assert.Contains(message, o);
        Assert.Contains("RESULT: CANNOT MAKE PICTURES", o);
    }

    [Fact]
    public void WithoutAFontOnlyPicturesWithoutTextAreMade()
    {
        using var t = new TempDir();
        Shot(t);
        const string start = "{ \"plugin\": \"MyMod.esm\", \"version\": \"1.0.0\", \"builder\": { \"command\": [\"python\"], \"args\": [\"{dist}\"] }";
        t.File("mod/sfmod.json", start + " }");
        Assert.Equal(2, Art(out var o, t));
        Assert.Contains("has no \"art\" section", o);
        t.File("mod/sfmod.json", start + ", \"art\": { \"pictures\": [" + Picture("nexus-main", "a.png") + "] } }");
        Assert.Equal(0, Art(out _, t));
        t.File("mod/sfmod.json", start + ", \"art\": { \"pictures\": [" + Picture("nexus-main", "a.png", Title) + "] } }");
        Assert.Equal(1, Art(out o, t));
        Assert.Contains("a title or a caption but no art.font", o);
        // titles and captions that use one font: its problem is one problem
        t.File("mod/sfmod.json", start + ", \"art\": { \"pictures\": [" + Picture("nexus-main", "a.png", Title) + ", " + Picture("nexus-main", "b.png", "\"caption\": \"The new door\"") + "] } }");
        Assert.Equal(1, Art(out o, t));
        Assert.Contains("NO PICTURES (1 problem;", o);
        t.File("mod/sfmod.json", start + ", \"art\": { \"font\": \"gone.ttf\", \"pictures\": [" + Picture("nexus-main", "a.png", Title) + ", " + Picture("nexus-main", "b.png", "\"caption\": \"The new door\"") + "] } }");
        Assert.Equal(1, Art(out o, t));
        Assert.Contains("gone.ttf (art.font)", o);
        Assert.Contains("NO PICTURES (1 problem;", o);
    }

    [Fact]
    public void TheProgramWithoutItsLibraryExplainsItAndTheLicensesComeWithIt()
    {
        using var t = new TempDir();
        Shot(t);
        Pictures(t, Picture("nexus-main", "a.png"));
        foreach (var f in new[] { "sf-mod-build.dll", "sf-mod-build.runtimeconfig.json", "SkiaSharp.dll" })
            File.Copy(P(AppContext.BaseDirectory, f), P(t.Path, f));
        (int, string) Start(params string[] args)
        {
            var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, UseShellExecute = false };
            foreach (var a in args.Prepend(P(t.Path, "sf-mod-build.dll"))) info.ArgumentList.Add(a);
            using var p = Process.Start(info)!;
            var text = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            return (p.ExitCode, text);
        }
        var (code, o) = Start("art", P(t.Path, "mod"));
        Assert.Contains("RESULT: CANNOT MAKE PICTURES (art draws with the file libSkiaSharp, and the right one isn't beside this program", o);
        Assert.Equal(2, code);
        Assert.Equal(0, Start("validate", P(t.Path, "mod")).Item1);   // the other commands don't need it

        foreach (var f in new[] { "SkiaSharp-LICENSE.txt", "SkiaSharp-THIRD-PARTY-NOTICES.txt" }) Assert.True(File.Exists(P(AppContext.BaseDirectory, f)), f);
        // only the two systems art runs on, and no debug files (about 100 MB)
        Assert.Equal(new[] { "linux-x64/native/libSkiaSharp.so", "win-x64/native/libSkiaSharp.dll" },
            Directory.GetFiles(P(AppContext.BaseDirectory, "runtimes"), "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(P(AppContext.BaseDirectory, "runtimes"), f).Replace('\\', '/')).Order(StringComparer.Ordinal));
    }
}
