// sf-mod-build art [sfmod.json] [--write]: makes the store pictures sfmod.json's "art" section declares from your own
// snapshots: a crop scaled to the site's size (never stretched), rectangles painted over, a title and a caption bar. A
// title or caption outside the area the site keeps visible is a PROBLEM, and then no picture is written. A dry run
// unless --write; the write is all or nothing, and never over a snapshot.
// Exit 0 made (or would make, or nothing changed), 1 a problem stopped it, 2 it can't run.
using System.Globalization;
using SkiaSharp;

namespace SfModBuild;

/// <summary>A site's picture: its size, and the area (left, top, right, bottom) where the site shows it whole and puts
/// nothing over it, and why.</summary>
internal sealed record ArtSize(string Name, int Width, int Height, int Left, int Top, int Right, int Bottom, string Why)
{
    public string Site => Name[..Name.IndexOf('-')];
}

internal static class Art
{
    const string Edge = "a small edge is kept free";

    /// <summary>What each site shows. The banner was measured on a live Nexus page on 2026-12-12, the Creations ones on
    /// 2026-12-02; when a site changes its page, change its line here.</summary>
    public static readonly ArtSize[] Sizes =
    {
        new("nexus-banner", 1300, 372, 690, 8, 1290, 285, "the page's own title and buttons cover the rest"),
        new("nexus-main", 1920, 1080, 24, 24, 1896, 1056, Edge),
        new("nexus-square", 1080, 1080, 24, 24, 1056, 1056, Edge),
        new("nexus-gallery", 1920, 1080, 24, 24, 1896, 1056, Edge),
        new("creations-preview", 900, 506, 16, 100, 884, 406, "the game cuts off the top and bottom"),
        new("creations-header", 3640, 900, 1150, 110, 2650, 540, "the page shows only its middle"),
        new("creations-gallery", 1920, 1080, 24, 24, 1896, 1056, Edge),
    };

    /// <summary>The file types art writes.</summary>
    public static readonly string[] Types = { ".png", ".jpg" };

    public static readonly string Usage =
        "usage: sf-mod-build art [<sfmod.json or its folder>] [--write] [--verbose] [--log <file>]\n" +
        "  makes your store pictures from your own snapshots, as sfmod.json's \"art\" section says:\n" +
        "    \"art\": {\n" +
        "      \"font\": \"store/fonts/Title.ttf\",\n" +
        "      \"pictures\": [\n" +
        "        { \"size\": \"nexus-banner\", \"file\": \"banner.png\", \"source\": \"store/shots/ship.png\", \"crop\": [0, 300, 2560],\n" +
        "          \"title\": { \"lines\": [\"MY MOD\"], \"subtitle\": \"OPENS DOORS\", \"height\": 72, \"center\": [990, 140], \"bar\": \"right\" } },\n" +
        "        { \"size\": \"nexus-gallery\", \"file\": \"door.png\", \"source\": \"store/shots/door.png\",\n" +
        "          \"cover\": [[0, 0, 900, 26]], \"caption\": \"The new door\" }\n" +
        "      ]\n" +
        "    }\n" +
        "  size       the site's size, below; the picture goes in a folder for its site in art.out (store/pictures)\n" +
        "  file       its file name, ending in .png or .jpg\n" +
        "  crop       left, top and width in the snapshot; the height follows from the size, so nothing is stretched. Past\n" +
        "             the snapshot's edge it is filled with a blurred mirror image. Default: as much of the middle as fits\n" +
        "  cover      rectangles to paint over in the snapshot: left, top, width, height and, if you like, a \"#rrggbb\" color\n" +
        "  title      its lines, a subtitle, the height of a capital letter, its middle in the picture (default: the middle\n" +
        "             of the area below), and a bar that darkens one side behind it (left, right, top, bottom or none)\n" +
        "  caption    a caption in a dark bar along the bottom, with art.tag, if given, at its right\n" +
        "  font       your own font file (.ttf or .otf); art.textFont is one for the subtitle and the captions.\n" +
        "             art.accent is the color of the rule and the subtitle\n" +
        "  sizes, and the area each site keeps visible; a title or caption outside it stops art:\n" +
        string.Concat(Sizes.Select(s => $"    {s.Name,-18} {s.Width}x{s.Height}, {Area(s)} ({s.Why})\n")) +
        "  without --write nothing is written: it makes the pictures, checks them and lists them\n" +
        "  with --write a picture of the same name in art.out is replaced, but never a snapshot\n" +
        "  exit codes: 0 made (or would make, or nothing changed), 1 a problem stopped it (nothing written), 2 it couldn't run";

    public static readonly ArgSpec Spec = new(Array.Empty<string>(), new[] { "--write" }, MaxPositionals: 1);

    static string Area(ArtSize s) => $"x {s.Left} to {s.Right}, y {s.Top} to {s.Bottom}";

    public static int Run(ParsedArgs p, TextWriter stdout)
    {
        var project = Common.LoadProject(p, stdout, "CANNOT MAKE PICTURES");
        if (project == null) return ExitCodes.BadInput;
        if (project.Art is not { } art)
            return Cannot(stdout, $"{project.File} has no \"art\" section. Fix: add \"art\": {{ \"pictures\": [{{ \"size\": \"nexus-main\", \"file\": \"main.png\", \"source\": \"store/shots/ship.png\" }}] }} (sf-mod-build art --help shows a full one)");
        if (LibraryProblem() is { } library) return Cannot(stdout, library);
        try { return Make(project, art, p.Has("--write"), stdout); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"art: {e}");
            return Cannot(stdout, $"{e.Message.TrimEnd('.')}; nothing was written. Fix: close any program that holds the file, or check that you may read it, then run again");
        }
    }

    static int Cannot(TextWriter stdout, string why)
    {
        stdout.WriteLine($"RESULT: CANNOT MAKE PICTURES ({Common.OneLine(why)})");
        return ExitCodes.BadInput;
    }

    /// <summary>Why SkiaSharp's own library can't be used here (missing, another version, another processor), else null.</summary>
    static string? LibraryProblem()
    {
        try
        {
            SkiaSharpVersion.CheckNativeLibraryCompatible(true);
            return null;
        }
        catch (Exception e) when (e is TypeInitializationException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or InvalidOperationException)
        {
            Log.Write($"art: {e}");
            return "art draws with the file libSkiaSharp, and the right one isn't beside this program. Fix: keep all the files of the sf-mod-build zip together in one folder, or install the tool again; "
                + "art runs only on 64-bit Windows and Linux with an Intel or AMD processor (x64), and the other commands don't need it";
        }
    }

    static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";

    static int Make(SfModProject project, SfModProject.ArtSection art, bool write, TextWriter stdout)
    {
        var folder = Common.Full(project.Folder);
        string Shown(string path) => Common.OneLine((Common.Under(path, folder) ? Path.GetRelativePath(folder, path) : path).Replace('\\', '/'));
        stdout.WriteLine($"art: {Common.OneLine(art.Out)}");
        if (!write) stdout.WriteLine("  dry run: nothing is written (add --write to write the pictures)");

        var problems = new List<string>();
        SKTypeface? title = null, text = null;
        if (art.Pictures.Any(p => p.Title != null)) title = Face(art.Font, "art.font", 700, problems);
        // the same font isn't read again when it had a problem, so that is said once
        if ((problems.Count == 0 || art.TextFont != art.Font) && art.Pictures.Any(p => p.Title?.Subtitle != null || p.Caption != null)) text = Face(art.TextFont, art.TextFont == art.Font ? "art.font" : "art.textFont", 700, problems);
        var (changes, same) = (new List<PublicCopy.Change>(), 0);
        if (problems.Count == 0)
            foreach (var p in art.Pictures)
            {
                var relative = $"{p.Size.Site}/{p.File}";
                var to = Path.Combine(art.Out, p.Size.Site, p.File);
                void Problem(string why) => problems.Add($"{Common.OneLine(relative)}: {why}");
                if (art.Pictures.FirstOrDefault(x => Common.Same(x.Source, to)) is { } input)
                {
                    Problem($"it would be written over {Shown(input.Source)}, which is a snapshot art reads. Fix: give the picture another name, or keep the snapshots outside art.out");
                    continue;
                }
                if (Common.LinkOnTheWay(folder, to) is { } link) { Problem($"its path {link}. Fix: make art.out a real folder in the mod's folder"); continue; }
                if (!File.Exists(p.Source)) { Problem($"there is no snapshot {Shown(p.Source)}. Fix: put it there, or correct \"source\""); continue; }
                var before = problems.Count;
                using var picture = new Drawing(p, art, title, text, Problem);
                if (picture.Draw(out var about) is not { } data || problems.Count > before) continue;
                var old = File.Exists(to) ? File.ReadAllBytes(to) : null;
                var unchanged = old != null && old.AsSpan().SequenceEqual(data);
                if (unchanged) same++;
                else changes.Add(new(relative, null, to, old, data));
                stdout.WriteLine($"{(unchanged ? "same    " : old == null ? "new     " : "replaces")} {Common.OneLine(relative)}  {p.Size.Width}x{p.Size.Height} from {Shown(p.Source)}{about}");
            }
        title?.Dispose();
        text?.Dispose();

        foreach (var x in problems) stdout.WriteLine($"PROBLEM  {x}");
        if (problems.Count > 0)
        {
            stdout.WriteLine($"RESULT: NO PICTURES ({Count(problems.Count, "problem")}; nothing written). Fix each PROBLEM line, then run again");
            return ExitCodes.Failed;
        }
        var made = $"{Count(changes.Count, "picture")} ({changes.Count(c => c.Old == null)} new, {changes.Count(c => c.Old != null)} replaced); {same} already the same";
        if (changes.Count == 0) stdout.WriteLine($"RESULT: OK, nothing to write: {Count(same, "picture")} already the same");
        else if (!write) stdout.WriteLine($"RESULT: OK, dry run: would write {made}. Run again with --write to write them");
        else if (PublicCopy.WriteAll(changes, "The picture folder") is { } failed) return Cannot(stdout, failed);
        else stdout.WriteLine($"RESULT: OK, wrote {made}. Next: look at each picture in {Common.OneLine(art.Out)} before you upload it");
        return ExitCodes.Ok;
    }

    /// <summary>A font file as a typeface, at this weight when the font has one to choose; null with a problem.</summary>
    static SKTypeface? Face(string? file, string field, float weight, List<string> problems)
    {
        if (file == null) { problems.Add("sfmod.json has a title or a caption but no art.font. Fix: add \"font\" with your font file, for example \"store/fonts/Title.ttf\""); return null; }
        if (!File.Exists(file)) { problems.Add($"there is no font file {Common.OneLine(file)} ({field}). Fix: put it there, or correct the path"); return null; }
        using var data = SKData.CreateCopy(File.ReadAllBytes(file));
        var face = SKTypeface.FromData(data);
        if (face == null) { problems.Add($"{Common.OneLine(file)} ({field}) isn't a font art can read. Fix: give a .ttf or .otf file"); return null; }
        foreach (var axis in face.VariationDesignParameters ?? Array.Empty<SKFontVariationAxis>())
            if (axis.Tag == SKFourByteTag.Parse("wght") && axis.Max > axis.Default)
            {
                using (face) return face.Clone(new[] { new SKFontVariationPositionCoordinate { Axis = axis.Tag, Value = Math.Min(weight, axis.Max) } });
            }
        return face;
    }

    /// <summary>A line of text in its place: X and Y are where its first letter's baseline starts.</summary>
    sealed record Line(string Text, SKFont Font, float Track, float X, float Y, SKColor Color);

    /// <summary>One picture while it is made.</summary>
    sealed class Drawing(SfModProject.ArtPicture p, SfModProject.ArtSection art, SKTypeface? titleFace, SKTypeface? textFace, Action<string> problem) : IDisposable
    {
        static readonly SKColor Dark = new(8, 12, 16), Light = new(240, 240, 240);
        readonly int width = p.Size.Width, height = p.Size.Height;
        readonly int bar = p.Caption == null ? 0 : p.Size.Height / 9;
        readonly SKColor accent = SKColor.Parse(art.Accent);
        readonly List<SKFont> fonts = new();

        public void Dispose() { foreach (var f in fonts) f.Dispose(); }

        /// <summary>The finished picture's bytes, or null with a problem; <paramref name="about"/> says what else to know.</summary>
        public byte[]? Draw(out string about)
        {
            about = "";
            using var source = Read();
            if (source == null) return null;
            // left, top and width of the crop; its height keeps the shape of the part of the picture it fills
            var scene = height - bar;
            var shape = (double)scene / width;
            var w = p.Crop?[2] ?? Math.Min(source.Width, source.Height / shape);
            var h = w * shape;
            var (x, y) = p.Crop is { } c ? (c[0], c[1]) : ((source.Width - w) / 2, (source.Height - h) / 2);
            if (x >= source.Width || y >= source.Height || x + w <= 0 || y + h <= 0)
            {
                problem($"its crop is outside the snapshot, which is {source.Width}x{source.Height}. Fix: give left, top and width inside it");
                return null;
            }
            // half a pixel of rounding in the height isn't past the edge
            var past = Math.Round(new[] { -x, -y, x + w - source.Width, y + h - source.Height }.Max());
            if (past >= 1) about = $"; the crop goes {past} pixels past the snapshot (filled with a blurred mirror image)";

            using var picture = SKSurface.Create(new SKImageInfo(width, height, SKImageInfo.PlatformColorType, SKAlphaType.Opaque, SKColorSpace.CreateSrgb()));
            var canvas = picture.Canvas;
            canvas.Clear(Dark);
            canvas.Save();
            canvas.ClipRect(new SKRect(0, 0, width, scene));
            Scene(canvas, source, x, y, width / w, past >= 1);
            if (p.Title != null && Title(canvas, p.Title, scene) is { } box) about += $"; title x {box.Left} to {box.Right}, y {box.Top} to {box.Bottom}";
            canvas.Restore();
            if (p.Caption != null) Caption(canvas, p.Caption, scene);

            using var image = picture.Snapshot();
            var jpeg = !p.File.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
            using var data = image.Encode(jpeg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, jpeg ? 92 : 100);
            return data.ToArray();
        }

        /// <summary>The snapshot with the covered rectangles painted over; null with a problem.</summary>
        SKBitmap? Read()
        {
            using var data = SKData.CreateCopy(File.ReadAllBytes(p.Source));
            using var codec = SKCodec.Create(data);
            if (codec == null) { problem($"{Common.OneLine(p.Source)} isn't a picture art can read. Fix: save the snapshot as .png or .jpg"); return null; }
            // its pixels are stored another way up than a viewer shows them, so crop and cover would miss
            if (codec.EncodedOrigin != SKEncodedOrigin.TopLeft) { problem($"{Common.OneLine(p.Source)} is marked as turned (EXIF), so crop and cover would land elsewhere than you see. Fix: open it in a paint program and save it as .png"); return null; }
            var bitmap = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKImageInfo.PlatformColorType, SKAlphaType.Premul, SKColorSpace.CreateSrgb()));
            if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) is var result and not SKCodecResult.Success)
            {
                Log.Write($"art: {p.Source}: {result}");
                problem($"{Common.OneLine(p.Source)} is damaged or cut short. Fix: save the snapshot again");
                bitmap.Dispose();
                return null;
            }
            using var canvas = new SKCanvas(bitmap);
            foreach (var (box, color) in p.Cover)
            {
                if (box[0] >= bitmap.Width || box[1] >= bitmap.Height || box[0] + box[2] <= 0 || box[1] + box[3] <= 0)
                {
                    problem($"the \"cover\" rectangle [{string.Join(", ", box)}] is outside the snapshot, which is {bitmap.Width}x{bitmap.Height}, so it would cover nothing. Fix: give left, top, width and height inside it");
                    continue;
                }
                using var paint = new SKPaint { Color = SKColor.Parse(color) };
                canvas.DrawRect(box[0], box[1], box[2], box[3], paint);
            }
            return bitmap;
        }

        /// <summary>Draws the crop at (x, y), scaled. A big reduction goes by halves first, so no detail is skipped.</summary>
        void Scene(SKCanvas canvas, SKBitmap source, double x, double y, double scale, bool past)
        {
            var image = SKImage.FromBitmap(source);
            for (; scale < 0.5; scale *= 2, x /= 2, y /= 2)
            {
                using var half = SKSurface.Create(new SKImageInfo((image.Width + 1) / 2, (image.Height + 1) / 2, SKImageInfo.PlatformColorType, SKAlphaType.Premul, SKColorSpace.CreateSrgb()));
                Fill(half.Canvas, image, SKMatrix.CreateScale(0.5f, 0.5f), SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear));
                image.Dispose();
                image = half.Snapshot();
            }
            var place = SKMatrix.CreateScaleTranslation((float)scale, (float)scale, (float)(-x * scale), (float)(-y * scale));
            var fine = new SKSamplingOptions(SKCubicResampler.CatmullRom);
            if (!past) Fill(canvas, image, place, SKShaderTileMode.Clamp, fine);
            else
            {
                using var blur = SKImageFilter.CreateBlur(width / 60f, width / 60f);
                Fill(canvas, image, place, SKShaderTileMode.Mirror, new SKSamplingOptions(SKFilterMode.Linear), blur);
                // the snapshot itself, with a soft edge on each side where it ends inside the picture
                var soft = width / 120f;
                var real = place.MapRect(new SKRect(0, 0, image.Width, image.Height));
                // (within half a pixel it ends at the picture's edge: the numbers are rounded)
                float Near(float edge) => edge > 0.5f ? edge + 2 * soft : -4 * soft;
                float Far(float edge, int end) => edge < end - 0.5f ? edge - 2 * soft : end + 4 * soft;
                using var shader = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, fine, place);
                using var feather = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, soft);
                using var paint = new SKPaint { Shader = shader, MaskFilter = feather };
                canvas.DrawRect(new SKRect(Near(real.Left), Near(real.Top), Far(real.Right, width), Far(real.Bottom, height - bar)), paint);
            }
            image.Dispose();
        }

        /// <summary>Fills the canvas with the image in its place, and past its edges as <paramref name="outside"/> says.</summary>
        static void Fill(SKCanvas canvas, SKImage image, SKMatrix place, SKShaderTileMode outside, SKSamplingOptions sampling, SKImageFilter? filter = null)
        {
            using var shader = image.ToShader(outside, outside, sampling, place);
            using var paint = new SKPaint { Shader = shader, ImageFilter = filter };
            canvas.DrawPaint(paint);
        }

        /// <summary>A font whose capital letters are this many pixels high.</summary>
        SKFont Font(SKTypeface face, float capital)
        {
            var font = new SKFont(face, 100) { Subpixel = true, Edging = SKFontEdging.Antialias, Hinting = SKFontHinting.None };
            fonts.Add(font);
            var m = font.Metrics;
            font.Size = 100 * capital / (m.CapHeight > 0 ? m.CapHeight : -m.Ascent * 0.7f);
            return font;
        }

        /// <summary>False with a problem when the font lacks a character of the text, which would show as an empty box.</summary>
        bool Has(SKTypeface face, string text, string what)
        {
            using var font = new SKFont(face);
            var missing = StringInfo.GetTextElementEnumerator(text).Elements().FirstOrDefault(e => !font.ContainsGlyphs(e));
            if (missing != null) problem($"the font {Common.OneLine(face.FamilyName)} has no \"{Common.OneLine(missing)}\", which the {what} uses. Fix: change the text, or give a font that has it");
            return missing == null;
        }

        /// <summary>The width of a text whose letters stand <paramref name="track"/> apart, and what its ink covers,
        /// measured from its start on the baseline. With a canvas it is drawn there too.</summary>
        static (float Width, SKRect Ink) Text(Line l, SKCanvas? canvas = null)
        {
            using var paint = new SKPaint { Color = l.Color, IsAntialias = true };
            var parts = l.Track == 0 ? new[] { l.Text } : StringInfo.GetTextElementEnumerator(l.Text).Elements().ToArray();
            var (at, ink) = (0f, SKRect.Empty);
            foreach (var part in parts)
            {
                var wide = l.Font.MeasureText(part, out var b, paint);
                b.Offset(at, 0);
                if (!b.IsEmpty) ink = ink.IsEmpty ? b : SKRect.Union(ink, b);
                canvas?.DrawText(part, l.X + at, l.Y, SKTextAlign.Left, l.Font, paint);
                at += wide + l.Track;
            }
            return (at - l.Track, ink);
        }

        static Line Centered(Line l, float x)
        {
            var ink = Text(l).Ink;
            return l with { X = x - ink.MidX };
        }

        /// <summary>The title's lines, a rule and the subtitle, centered on the title's middle, on its darkened side.
        /// What its ink covers, in whole pixels; null with a problem.</summary>
        SKRectI? Title(SKCanvas canvas, SfModProject.ArtTitle t, int scene)
        {
            if (t.Lines.Any(l => !Has(titleFace!, l, "title")) || (t.Subtitle != null && !Has(textFace!, t.Subtitle, "subtitle"))) return null;
            var s = p.Size;
            float cap = t.Height, step = cap * 1.18f, sub = Math.Max(8, cap * 0.22f), rule = Math.Max(3, cap * 0.05f);
            var tall = cap + step * (t.Lines.Count - 1) + cap * 0.22f + rule + (t.Subtitle == null ? 0 : cap * 0.24f + sub);
            var (cx, cy) = t.Center is { } m ? (m[0], (float)m[1]) : ((s.Left + s.Right) / 2, (s.Top + Math.Min(s.Bottom, scene)) / 2f);
            var top = cy - tall / 2;
            var font = Font(titleFace!, cap);
            var lines = t.Lines.Select((l, i) => Centered(new(l, font, 0, 0, top + cap + step * i, SKColors.White), cx)).ToList();
            var widest = lines.Max(l => Text(l).Ink.Width);
            var ruleTop = top + cap + step * (t.Lines.Count - 1) + cap * 0.22f;
            var ruleBox = new SKRect(cx - widest * 0.35f, ruleTop, cx + widest * 0.35f, ruleTop + rule);
            if (t.Subtitle != null) lines.Add(Centered(new(t.Subtitle, Font(textFace!, sub), sub * 0.22f, 0, top + tall, accent), cx));
            var box = Bounds(lines.Select(Ink).Append(ruleBox));
            if (!Visible(box, Math.Min(s.Bottom, scene), "title", "move title.center, or make title.height smaller")) return null;

            Shade(canvas, t.Bar, box, cap * 2);
            using var shadow = SKImageFilter.CreateDropShadow(0, cap * 0.03f, cap * 0.06f, cap * 0.06f, SKColors.Black.WithAlpha(200));
            using var layer = new SKPaint { ImageFilter = shadow };
            using var ruler = new SKPaint { Color = accent, IsAntialias = true };
            canvas.SaveLayer(layer);
            foreach (var l in lines) Text(l, canvas);
            canvas.DrawRect(ruleBox, ruler);
            canvas.Restore();
            return box;
        }

        static SKRect Ink(Line l)
        {
            var ink = Text(l).Ink;
            ink.Offset(l.X, l.Y);
            return ink;
        }

        static SKRectI Bounds(IEnumerable<SKRect> boxes) => SKRectI.Ceiling(boxes.Aggregate(SKRect.Union), true);

        /// <summary>False with a problem when part of the box is outside the area the site keeps visible.</summary>
        bool Visible(SKRectI box, int bottom, string what, string fix)
        {
            var s = p.Size;
            if (box.Left >= s.Left && box.Top >= s.Top && box.Right <= s.Right && box.Bottom <= bottom) return true;
            problem($"the {what} covers x {box.Left} to {box.Right}, y {box.Top} to {box.Bottom}, and in a {s.Name} picture it must stay in x {s.Left} to {s.Right}, y {s.Top} to {bottom} ({(bottom < s.Bottom ? "the caption bar is below" : s.Why)}). Fix: {fix}");
            return false;
        }

        /// <summary>Darkens one side of the picture as far as the title's middle, then fades out <paramref name="room"/>
        /// past the title.</summary>
        static void Shade(SKCanvas canvas, string side, SKRectI box, float room)
        {
            if (side == "none") return;
            var (from, to) = side switch
            {
                "left" => (new SKPoint(box.MidX, 0), new SKPoint(box.Right + room, 0)),
                "right" => (new SKPoint(box.MidX, 0), new SKPoint(box.Left - room, 0)),
                "top" => (new SKPoint(0, box.MidY), new SKPoint(0, box.Bottom + room)),
                _ => (new SKPoint(0, box.MidY), new SKPoint(0, box.Top - room)),
            };
            using var shader = SKShader.CreateLinearGradient(from, to, new[] { Dark.WithAlpha(240), Dark.WithAlpha(0) }, SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = shader };
            canvas.DrawPaint(paint);
        }

        /// <summary>The caption bar: a rule, the caption at the left (a long one smaller, to 60%) and the tag at the right.</summary>
        void Caption(SKCanvas canvas, string text, int scene)
        {
            if (!Has(textFace!, text, "caption") || (art.Tag != null && !Has(textFace!, art.Tag, "tag"))) return;
            float side = width / 32f, rule = height / 270f, middle = (scene + rule + height) / 2;
            var lines = new List<Line>();
            var room = width - 2 * side;
            if (art.Tag != null)
            {
                var small = bar * 0.16f;
                var tag = new Line(art.Tag, Font(textFace!, small), small * 0.3f, 0, middle + small / 2, accent);
                var wide = Text(tag).Width;
                lines.Add(tag with { X = width - side - wide });
                room -= wide + side;
            }
            var cap = bar * 0.23f;
            var fit = room / Text(new(text, Font(textFace!, cap), 0, 0, 0, Light)).Width;
            if (fit < 0.6f && room < width / 2f)
            {
                problem("art.tag leaves too little room for the caption. Fix: shorten art.tag");
                return;
            }
            if (fit < 0.6f)
            {
                problem($"the caption is too long for its bar. Fix: cut it to about {Math.Max(1, (int)(text.Length * fit / 0.6f))} characters (it has {text.Length})");
                return;
            }
            cap *= Math.Min(1, fit);
            lines.Add(new(text, Font(textFace!, cap), 0, side, middle + cap / 2, Light));
            if (!Visible(Bounds(lines.Select(Ink)), p.Size.Bottom, "caption", "leave the caption out of this size, or write it as a title")) return;
            using var paint = new SKPaint { Color = accent };
            canvas.DrawRect(0, scene, width, rule, paint);
            foreach (var l in lines) Text(l, canvas);
        }
    }

    static IEnumerable<string> Elements(this TextElementEnumerator e)
    {
        while (e.MoveNext()) yield return e.GetTextElement();
    }
}
