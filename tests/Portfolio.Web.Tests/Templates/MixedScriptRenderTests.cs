using System.Text;
using Portfolio.Data.Entities;
using Portfolio.Web.Services;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using UglyToad.PdfPig;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>Mixed-script owner text in the real outputs. Runs in the collection that has QuestPDF's glyph checking to itself (it is a process-wide setting),
/// because the point is to turn it on: a character the rule calls drawable must render without a missing-glyph error, and one it calls undrawable must not.</summary>
[Collection("QuestPdfGlobals")]
public class MixedScriptRenderTests
{
    static MixedScriptRenderTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        PdfFonts.Configure();
    }

    private static CvData Chinese() => CvOutputTests.FullData() with
    {
        Name = "张伟 Wei Zhang",
        Title = "软件工程师 · Staff Engineer",
        Summary = "负责支付平台的可靠性。こんにちは、世界。Ships calm, observable systems.",
        Experience = new List<Experience>
        {
            new() { Company = "腾讯", Title = "高级工程师", Start = "2020", End = "2024", Summary = "领导团队。", Highlights = new List<string> { "把成本降低了 20%" } },
        },
    };

    private static T WithGlyphChecking<T>(Func<T> render)
    {
        var previous = QuestPDF.Settings.ThrowOnMissingTextGlyphs;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = true;
        try { return render(); }
        finally { QuestPDF.Settings.ThrowOnMissingTextGlyphs = previous; }
    }

    [Fact]
    public void ThePdf_DrawsChineseAndKana_WithGlyphCheckingOn_AndAReaderCanExtractThem()
    {
        var pdf = WithGlyphChecking(() => new CvDocument(Chinese()).GeneratePdf());

        using var doc = PdfDocument.Open(pdf);
        var text = string.Concat(doc.GetPages().Select(p => p.Text)).Replace(" ", "");
        Assert.Contains("张伟", text);
        Assert.Contains("软件工程师", text);
        Assert.Contains("こんにちは", text);
        Assert.Contains("腾讯", text);
        Assert.Contains("把成本降低了", text);
        Assert.Contains("WeiZhang", text);
    }

    [Fact]
    public void TheShareImage_DrawsChineseAndKana_WithGlyphCheckingOn_OnOnePage()
    {
        var pages = WithGlyphChecking(() => OgImage.Pages("张伟 Wei Zhang", "软件工程师", "WEI.EXAMPLE", "构建可靠的系统、こんにちは", OgStyle.Showcase, "#60A5FA"));

        Assert.Single(pages);
        Assert.Equal(0x89, pages[0][0]); // a PNG
    }

    [Theory]
    [InlineData("م")]   // Arabic
    [InlineData("ח")]   // Hebrew
    [InlineData("ว")]   // Thai
    [InlineData("अ")]   // Devanagari
    [InlineData("한")]   // Hangul, outside the subset
    [InlineData("龘")]   // a rare hanzi outside the subset
    [InlineData("🚀")]   // emoji
    public void WhatTheRuleCallsUndrawable_IsWhatQuestPdfCannotDraw(string character)
    {
        Assert.Equal([character], PdfFonts.Undrawable("a" + character));

        var ex = Record.Exception(() => WithGlyphChecking(() => new CvDocument(CvOutputTests.FullData() with { Summary = "a" + character }).GeneratePdf()));
        Assert.NotNull(ex);
        Assert.Contains("glyph", ex!.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("é")]
    [InlineData("Ω")]
    [InlineData("Ж")]
    [InlineData("▸")]
    [InlineData("张")]
    [InlineData("の")]
    [InlineData("。")]
    public void WhatTheRuleCallsDrawable_RendersWithGlyphCheckingOn(string character)
    {
        Assert.Empty(PdfFonts.Undrawable("a" + character));

        var pdf = WithGlyphChecking(() => new CvDocument(CvOutputTests.FullData() with { Summary = "a" + character }).GeneratePdf());

        Assert.Equal("%PDF", Encoding.Latin1.GetString(pdf, 0, 4));
    }

    [Fact]
    public void WritesMixedScriptSamples_WhenAskedTo()
    {
        var dir = Environment.GetEnvironmentVariable("MIXED_SCRIPT_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(dir)) return; // a tool, not a check: set the variable to a folder to get a PDF and two PNGs to look at
        Directory.CreateDirectory(dir);

        var mixed = Chinese() with
        {
            Title = "软件工程师 · محمد · מהנדס · วิศวกร · 🚀",
            Summary = "Covered: 负责支付平台的可靠性、こんにちは。Not covered: العربية עברית ไทย हिन्दी 한국어 龘 🚀. Plain Latin ends the line.",
        };
        File.WriteAllBytes(Path.Combine(dir, "cv-mixed.pdf"), new CvDocument(mixed).GeneratePdf());
        File.WriteAllBytes(Path.Combine(dir, "cv-mixed-page1.png"),
            new CvDocument(mixed).GenerateImages(new ImageGenerationSettings { ImageFormat = ImageFormat.Png, RasterDpi = 110 }).First());
        File.WriteAllBytes(Path.Combine(dir, "og-chinese.png"),
            OgImage.Generate("张伟 Wei Zhang", "软件工程师 · Staff Engineer", "WEI.EXAMPLE", "构建可靠的系统 · こんにちは · Ships calm systems", OgStyle.Showcase, "#60A5FA"));
        File.WriteAllBytes(Path.Combine(dir, "og-uncovered.png"),
            OgImage.Generate("محمد Ali", "מהנדס · วิศวกร · 한국어 · 🚀", "ALI.EXAMPLE", "Latin tagline stays readable", OgStyle.Showcase, "#60A5FA"));
    }
}
