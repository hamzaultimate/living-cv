namespace Portfolio.Web.Services;

/// <summary>The fonts the PDF CV and the share image use. They ship under <c>Assets/Fonts</c> and QuestPDF finds them by scanning the
/// application folder; it reads no system fonts, so output is the same on every host.</summary>
public static class PdfFonts
{
    /// <summary>Family name stored in <c>Inter-Regular.ttf</c> and <c>Inter-Bold.ttf</c>.</summary>
    public const string Body = "Inter";

    /// <summary>Family name stored in <c>CvSymbols-Regular.ttf</c>; the fallback for characters Inter lacks ("▸").</summary>
    public const string Symbols = "Cv Symbols";

    public static readonly IReadOnlyList<string> Files = ["Inter-Regular.ttf", "Inter-Bold.ttf", "CvSymbols-Regular.ttf"];

    public static string Directory => Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts");

    /// <summary>Fails fast, naming the file, when a bundled font is missing or empty, then sets how QuestPDF reports problems.
    /// A missing family is an error (it would return HTTP 500 on every PDF). A missing glyph is not: owner text in a script
    /// the fonts lack must draw a replacement character, not fail the request. The characters the code prints itself are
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
