using System.Globalization;
using System.Text;
using SkiaSharp;

namespace Portfolio.Web.Services;

/// <summary>The fonts the PDF CV and the share image use. They ship under <c>Assets/Fonts</c> and QuestPDF finds them by scanning the
/// application folder; it reads no system fonts, so output is the same on every host.</summary>
public static class PdfFonts
{
    /// <summary>Family name stored in <c>Inter-Regular.ttf</c> and <c>Inter-Bold.ttf</c>.</summary>
    public const string Body = "Inter";

    /// <summary>Family name stored in <c>CvSymbols-Regular.ttf</c>; the fallback for characters Inter lacks ("▸").</summary>
    public const string Symbols = "Cv Symbols";

    /// <summary>Family name stored in <c>NotoSansCJK-Subset.otf</c>: a subset of Noto Sans CJK SC (everyday simplified hanzi, kana and CJK punctuation,
    /// about 850 KB). The fallback for characters Inter lacks; see <c>Assets/Fonts/README.md</c> for what it does not cover.</summary>
    public const string Cjk = "Noto Sans CJK SC";

    /// <summary>The families every text style in the PDF and the share image names, in order. QuestPDF draws each character with the first family
    /// that has it, so Latin, Greek and Cyrillic stay in Inter and only what Inter lacks falls through to the others.</summary>
    public static readonly string[] Stack = [Body, Symbols, Cjk];

    public static readonly IReadOnlyList<string> Files = ["Inter-Regular.ttf", "Inter-Bold.ttf", "CvSymbols-Regular.ttf", "NotoSansCJK-Subset.otf"];

    public static string Directory => Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts");

    private static readonly Lazy<SKTypeface[]> Faces = new(() => Files
        .Select(f => SKTypeface.FromFile(Path.Combine(Directory, f)) ?? throw new InvalidOperationException($"PDF font file cannot be read: {f}."))
        .ToArray());

    /// <summary>The distinct characters of <paramref name="text"/>, in order of first appearance, that none of the bundled fonts can draw: what prints as a
    /// box or a blank in <c>/cv.pdf</c> and <c>/og.png</c>. Control and invisible format characters (a zero-width joiner) and variation selectors are not
    /// counted, and neither is whitespace. Characters are whole code points, so an emoji outside the BMP is one entry.</summary>
    public static IReadOnlyList<string> Undrawable(string? text)
    {
        if (string.IsNullOrEmpty(text)) return [];
        var found = new List<string>();
        var seen = new HashSet<int>();
        foreach (var rune in text.EnumerateRunes())
        {
            if (!seen.Add(rune.Value) || IsInvisible(rune)) continue;
            var character = rune.ToString();
            if (!Faces.Value.Any(face => face.GetGlyphs(character).All(glyph => glyph != 0)))
                found.Add(character);
        }
        return found;
    }

    private static bool IsInvisible(Rune rune) =>
        Rune.IsWhiteSpace(rune)
        || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.OtherNotAssigned
        || rune.Value is >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF; // variation selectors: marks that change the look of the character before them and draw nothing

    /// <summary>Fails fast, naming the file, when a bundled font is missing or empty, then sets how QuestPDF reports problems.
    /// A missing family is an error (it would return HTTP 500 on every PDF). A missing glyph is not: owner text in a script
    /// the fonts lack must draw a replacement character, not fail the request (the CV check, <see cref="CvScriptCheck"/>, tells the owner). The characters the code prints itself are
    /// checked against the font files in <c>PdfFontsTests</c>.</summary>
    public static void Configure(string? directory = null)
    {
        var dir = directory ?? Directory;
        foreach (var file in Files)
        {
            var path = Path.Combine(dir, file);
            if (!File.Exists(path))
                throw new InvalidOperationException($"PDF font file missing: {path}. The Assets/Fonts folder must be deployed with the app.");
            if (new FileInfo(path).Length == 0)
                throw new InvalidOperationException($"PDF font file is empty: {path}. The deploy may have been cut short; redeploy the Assets/Fonts folder.");
        }

        QuestPDF.Settings.ThrowOnMissingFontFamilies = true;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;
    }
}
