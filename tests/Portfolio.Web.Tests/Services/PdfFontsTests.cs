using Portfolio.Web.Services;
using SkiaSharp;
using Xunit;

namespace Portfolio.Web.Tests.Services;

/// <summary>The bundled PDF fonts: present, named as the code asks for them, and covering every character the code prints.</summary>
public class PdfFontsTests
{
    /// <summary>True when the font file has a glyph for every character of <paramref name="text"/>.</summary>
    internal static bool HasEveryGlyph(string file, string text)
    {
        using var face = SKTypeface.FromFile(Path.Combine(PdfFonts.Directory, file));
        Assert.NotNull(face);
        using var font = new SKFont(face);
        return font.ContainsGlyphs(text);
    }

    [Fact]
    public void EveryFontFileTheCodeNames_IsInTheOutputFolder()
    {
        foreach (var file in PdfFonts.Files)
            Assert.True(File.Exists(Path.Combine(PdfFonts.Directory, file)), $"{file} is missing from {PdfFonts.Directory}.");
    }

    [Fact]
    public void Configure_NamesTheMissingFile_InTheMessage()
    {
        var empty = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var ex = Assert.Throws<InvalidOperationException>(() => PdfFonts.Configure(empty));
            Assert.Contains(Path.Combine(empty, "Inter-Regular.ttf"), ex.Message);
        }
        finally { Directory.Delete(empty, true); }
    }

    [Fact]
    public void Configure_NamesAnEmptyFile_InTheMessage()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            foreach (var file in PdfFonts.Files)
                File.Copy(Path.Combine(PdfFonts.Directory, file), Path.Combine(dir, file));
            File.WriteAllBytes(Path.Combine(dir, "Inter-Bold.ttf"), []); // a truncated deploy

            var ex = Assert.Throws<InvalidOperationException>(() => PdfFonts.Configure(dir));
            Assert.Contains(Path.Combine(dir, "Inter-Bold.ttf"), ex.Message);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void TheFontFiles_AreNamedAsTheCodeAsksForThem()
    {
        foreach (var (file, family) in new[] { ("Inter-Regular.ttf", PdfFonts.Body), ("Inter-Bold.ttf", PdfFonts.Body), ("CvSymbols-Regular.ttf", PdfFonts.Symbols), ("NotoSansCJK-Subset.otf", PdfFonts.Cjk) })
        {
            using var face = SKTypeface.FromFile(Path.Combine(PdfFonts.Directory, file));
            Assert.Equal(family, face.FamilyName);
        }
    }

    [Theory]
    [InlineData("Inter-Regular.ttf")]
    [InlineData("Inter-Bold.ttf")]
    public void TheBodyFont_HasTheTextCharactersTheCvPrints(string file)
    {
        Assert.True(HasEveryGlyph(file, "ABCxyz 0123456789 .,:;()/%$€£&@+#'\"–—·•éÉłñ…"), $"{file} lacks a character the CV prints.");
    }

    [Fact]
    public void TheSymbolFont_HasTheImpactMarker()
    {
        Assert.True(HasEveryGlyph("CvSymbols-Regular.ttf", "▸"));
    }

    [Fact]
    public void TheCjkFallback_DrawsEverydayChineseKanaAndTheirPunctuation()
    {
        Assert.True(HasEveryGlyph("NotoSansCJK-Subset.otf", "张伟你好，软件工程师。こんにちはカタカナ「引用」！"));
    }

    [Fact]
    public void TheCjkFallback_DoesNotPretendToCoverHangulOrRareHanzi()
    {
        // The README and the CV check both say so; if the subset ever grows, update them with it.
        Assert.False(HasEveryGlyph("NotoSansCJK-Subset.otf", "한"));
        Assert.False(HasEveryGlyph("NotoSansCJK-Subset.otf", "龘"));
    }

    [Fact]
    public void EveryBundledFont_HasItsLicenceFileBesideIt()
    {
        var licences = new Dictionary<string, string>
        {
            ["Inter-Regular.ttf"] = "Inter-OFL.txt", ["Inter-Bold.ttf"] = "Inter-OFL.txt",
            ["CvSymbols-Regular.ttf"] = "CvSymbols-LICENSE.txt", ["NotoSansCJK-Subset.otf"] = "NotoSansCJK-OFL.txt",
        };
        foreach (var file in PdfFonts.Files)
        {
            Assert.True(licences.TryGetValue(file, out var licence), $"{file} has no licence file named in this test: add it before adding a font.");
            Assert.True(new FileInfo(Path.Combine(PdfFonts.Directory, licence!)).Length > 1000, $"{licence} is missing or empty.");
        }
        // And no font file sits in the folder without being one the code names and has a licence for.
        var onDisk = Directory.GetFiles(PdfFonts.Directory).Select(Path.GetFileName).Where(n => n!.EndsWith(".ttf") || n.EndsWith(".otf") || n.EndsWith(".ttc"));
        Assert.Equivalent(PdfFonts.Files, onDisk.ToList());
    }

    [Fact]
    public void TheBundledFonts_StayUnderTheRepositorySizeBudget()
    {
        // Budget: 2 MB of font files in the repository (1.7 MB today). Raising it is a decision for the maintainer, not a side effect.
        var total = PdfFonts.Files.Sum(f => new FileInfo(Path.Combine(PdfFonts.Directory, f)).Length);
        Assert.InRange(total, 1, 2_000_000);
    }

    [Theory]
    [InlineData("Plain Latin, accents éÉłñ, Greek Ελλάδα, Cyrillic Русский, € £ ▸ “” … – —")]
    [InlineData("张伟 こんにちは，世界。")]
    [InlineData("line one\nline two\t\u200B\u200D\uFE0F")]
    [InlineData("")]
    public void Undrawable_ReturnsNothing_ForTextTheBundledFontsCover(string text)
    {
        Assert.Empty(PdfFonts.Undrawable(text));
    }

    [Fact]
    public void Undrawable_ReturnsEachCharacterOnce_InOrder_AndWholeCodePoints()
    {
        Assert.Equal(["م", "ח", "🚀", "한"], PdfFonts.Undrawable("م ח مח 🚀🚀 한 plain"));
        Assert.Empty(PdfFonts.Undrawable(null));
    }
}
