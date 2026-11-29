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
        foreach (var (file, family) in new[] { ("Inter-Regular.ttf", PdfFonts.Body), ("Inter-Bold.ttf", PdfFonts.Body), ("CvSymbols-Regular.ttf", PdfFonts.Symbols) })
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
}
