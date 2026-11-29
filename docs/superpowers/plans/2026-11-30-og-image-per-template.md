# Share image per template (Phase 6d) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `/og.png` draws the saved template's accent colour and one of four archetype compositions, instead of one dark blue card for everyone.

**Architecture:** A new immutable `OgStyle` record (one preset per layout archetype, chosen by `OgStyle.For(archetype)`, the same pattern as `CvPdfStyle`) holds the card colours, decoration and type sizes, and works out a contrast-safe accent. `OgImage.Generate` takes the style and the accent and draws them. The `/og.png` endpoint resolves the **saved** template through `TemplateResolver` and passes both in.

**Tech Stack:** C# / .NET 10, ASP.NET Core minimal API, QuestPDF 2026.9.2 (`GenerateImages`, `Layers`, `ClampLines`), xUnit. Spec: `docs/superpowers/specs/2026-11-30-og-image-per-template-design.md`.

## Global Constraints

- Branch `feature/phase-6d-og-per-template`, worktree `e:\Repos\living-cv\.claude\worktrees\og-image`, based on the Phase 6c branch (PR #63, unmerged). Do not switch branches in `e:\Repos\living-cv`.
- No migration, no CSP change, no new package, no new script (spec "Out of scope").
- Image stays 1200×630, one page, text only from the profile, no images, bundled fonts only (`PdfFonts.Body`).
- Contrast of the drawn accent, the name colour and the role colour against the card background is at least 4.5:1 for every shipped template, with no accent picked and with each offered accent picked.
- `/og.png` uses the saved template, never an owner preview (the response is cached for everyone).
- Showcase keeps today's layout; Software with no accent picked changes from `#60A5FA` to the lightened `#1D4ED8` (accepted in the spec).
- No tool or assistant names in commit messages, code comments or PR text, except the commit trailer the session requires.
- Windows build rules (from earlier phases): `dotnet build` and `dotnet test` regenerate the tracked `src/Portfolio.Web/wwwroot/css/app.css` with Windows-only differences. Do not commit it: after every build or test run, `git checkout -- src/Portfolio.Web/wwwroot/css/app.css`. Never run `ImageProcessorTests` (it crashes the test host here); filter it out and say the totals are not the whole suite.
- Run commands from the worktree root `e:\Repos\living-cv\.claude\worktrees\og-image` (Git Bash).

## File Structure

| File | Responsibility |
|---|---|
| `src/Portfolio.Web/Services/OgStyle.cs` (create) | The four presets, `For(archetype)`, the contrast maths and `AccentFor`. No drawing. |
| `src/Portfolio.Web/Services/OgImage.cs` (modify) | Draws one card from a style and an accent; `Pages` for tests, `Generate` for the route. |
| `src/Portfolio.Web/Program.cs` (modify, the `/og.png` endpoint at ~line 222) | Resolves the saved template and passes style and accent. |
| `tests/Portfolio.Web.Tests/Templates/OgStyleTests.cs` (create) | Presets, accent and contrast over every shipped template. |
| `tests/Portfolio.Web.Tests/Templates/OgImageTests.cs` (create) | Drawing: size, one page, long text, presets differ. |
| `tests/Portfolio.Web.Tests/Templates/OgImageRouteTests.cs` (create) | The served image follows template, accent and ignores preview. |
| `tests/Portfolio.Web.Tests/Templates/OgImagePreviewTests.cs` (create) | Opt-in tool that writes preview PNGs. |
| `tests/Portfolio.Web.Tests/Templates/CvOutputTests.cs` (modify, ~line 177) | Update the one existing `OgImage.Generate` call. |
| `tests/Portfolio.Web.Tests/Services/PdfFontsTests.cs` (modify, ~line 69) | Add the ellipsis to the glyph check. |
| `docs/templates-and-onboarding-plan.md` (modify) | Phase 6d record. |

---

### Task 1: `OgStyle` presets, accent and contrast

**Files:**
- Create: `src/Portfolio.Web/Services/OgStyle.cs`
- Test: `tests/Portfolio.Web.Tests/Templates/OgStyleTests.cs`

**Interfaces:**
- Consumes: `Archetypes` (`Showcase`, `Credentials`, `Gallery`, `Results`, `Known`), `CvSections.DefaultAccent` (`"#1D4ED8"`), `TemplateView.CvAccent`, `TemplateView.Accent?.Dark.Accent`.
- Produces (Tasks 2 and 3 rely on these exact names):
  - `enum OgDecoration { None, TopBar, UnderRule, LeftBand }`
  - `sealed record OgStyle(bool Dark, string Background, string Ink, string Muted, OgDecoration Decoration, float NameSize, float NameTop, float TaglineSize)`
  - `OgStyle.Showcase`, `.Credentials`, `.Gallery`, `.Results` (static readonly); `static OgStyle For(string? archetype)`
  - `string AccentFor(string cvAccent, string? pickedDarkAccent)`
  - `static double Contrast(string hexA, string hexB)`

- [ ] **Step 1: Write the failing tests**

Create `tests/Portfolio.Web.Tests/Templates/OgStyleTests.cs`:

```csharp
using Portfolio.Web.Configuration;
using Portfolio.Web.Services;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>The four share-image presets, one per layout archetype, and the accent each one draws.</summary>
public class OgStyleTests
{
    private static string TemplatesDir => Path.Combine(AppContext.BaseDirectory, "Templates");
    private static readonly OgStyle[] All = [OgStyle.Showcase, OgStyle.Credentials, OgStyle.Gallery, OgStyle.Results];

    [Fact]
    public void For_GivesEachKnownArchetypeItsOwnPreset()
    {
        Assert.Equal(OgStyle.Showcase, OgStyle.For(Archetypes.Showcase));
        Assert.Equal(OgStyle.Credentials, OgStyle.For(Archetypes.Credentials));
        Assert.Equal(OgStyle.Gallery, OgStyle.For(Archetypes.Gallery));
        Assert.Equal(OgStyle.Results, OgStyle.For(Archetypes.Results));
        Assert.Equal(Archetypes.Known.Count, All.Length); // a new archetype needs a preset and a line above
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-archetype")]
    public void For_FallsBackToShowcase_ForAnythingElse(string? archetype)
    {
        Assert.Equal(OgStyle.Showcase, OgStyle.For(archetype));
    }

    [Fact]
    public void TheFourPresets_AreAllDifferent()
    {
        Assert.Equal(4, All.Distinct().Count());
    }

    [Fact]
    public void Showcase_IsTheDarkCard_AndTheOthersAreLight()
    {
        Assert.True(OgStyle.Showcase.Dark);
        Assert.Equal("#0B0F14", OgStyle.Showcase.Background);
        Assert.Equal(OgDecoration.None, OgStyle.Showcase.Decoration);
        Assert.All(All.Skip(1), s => Assert.False(s.Dark));
    }

    [Fact]
    public void Contrast_MatchesTheKnownExtremes()
    {
        Assert.Equal(21.0, OgStyle.Contrast("#000000", "#FFFFFF"), 1);
        Assert.Equal(1.0, OgStyle.Contrast("#336699", "#336699"), 3);
        Assert.Equal(OgStyle.Contrast("#0B0F14", "#FFFFFF"), OgStyle.Contrast("#FFFFFF", "#0B0F14")); // order does not matter
    }

    [Fact]
    public void AccentFor_ALightCard_KeepsTheCvAccentExactly_WhenItAlreadyReads()
    {
        Assert.Equal("#115e59", OgStyle.Credentials.AccentFor("#115e59", null));
        Assert.Equal("#115e59", OgStyle.Credentials.AccentFor("#115e59", "#2dd4bf")); // the dark tone is for the dark card only
    }

    [Fact]
    public void AccentFor_ALightCard_DarkensAnAccentThatIsTooPale()
    {
        var drawn = OgStyle.Results.AccentFor("#fde68a", null);

        Assert.NotEqual("#fde68a", drawn);
        Assert.True(OgStyle.Contrast(drawn, OgStyle.Results.Background) >= 4.5);
    }

    [Fact]
    public void AccentFor_TheDarkCard_LightensThePrintAccent()
    {
        var drawn = OgStyle.Showcase.AccentFor("#1D4ED8", null);

        Assert.NotEqual("#1D4ED8", drawn);
        Assert.True(OgStyle.Contrast(drawn, OgStyle.Showcase.Background) >= 4.5);
        Assert.Equal(drawn, OgStyle.Showcase.AccentFor("#1D4ED8", null)); // deterministic
    }

    [Fact]
    public void AccentFor_TheDarkCard_UsesThePickedDarkTone_WhenItReads()
    {
        Assert.Equal("#a78bfa", OgStyle.Showcase.AccentFor("#5b21b6", "#a78bfa"));
    }

    [Theory]
    [InlineData("not a colour")]
    [InlineData("")]
    [InlineData("#12345")]
    public void AccentFor_NeverDrawsJunk(string junk)
    {
        foreach (var style in All)
        {
            var drawn = style.AccentFor(junk, junk);
            Assert.Matches("^#[0-9a-fA-F]{6}$", drawn);
            Assert.True(OgStyle.Contrast(drawn, style.Background) >= 4.5);
        }
    }

    [Fact]
    public void EveryPreset_HasReadableNameAndRoleColours()
    {
        foreach (var style in All)
        {
            Assert.True(OgStyle.Contrast(style.Ink, style.Background) >= 4.5, $"{style.Background}: name colour");
            Assert.True(OgStyle.Contrast(style.Muted, style.Background) >= 4.5, $"{style.Background}: role colour");
        }
    }

    public static TheoryData<string> ShippedKeys => TemplateOnboardingManifestTests.ShippedKeys;

    [Theory]
    [MemberData(nameof(ShippedKeys))]
    public void EveryShippedTemplate_DrawsAReadableAccent_WithNoneAndWithEachOfferedAccentPicked(string key)
    {
        var resolver = new TemplateResolver(new TemplateCatalog(TemplatesDir));
        var offered = resolver.Resolve(new SiteOptions { TemplateKey = key }).Definition.Theme.Accents.Select(a => a.Key).Prepend(null).ToList();

        foreach (var pick in offered)
        {
            var view = resolver.Resolve(new SiteOptions { TemplateKey = key, AccentColor = pick });
            var style = OgStyle.For(view.Archetype);
            var drawn = style.AccentFor(view.CvAccent, view.Accent?.Dark.Accent);

            Assert.True(OgStyle.Contrast(drawn, style.Background) >= 4.5, $"{key} / {pick ?? "no pick"}: {drawn} on {style.Background}");
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~OgStyleTests" 2>&1 | tail -15; git checkout -- src/Portfolio.Web/wwwroot/css/app.css`
Expected: build FAIL, `The type or namespace name 'OgStyle' could not be found`.

- [ ] **Step 3: Write the implementation**

Create `src/Portfolio.Web/Services/OgStyle.cs`:

```csharp
using System.Globalization;
using System.Text.RegularExpressions;

namespace Portfolio.Web.Services;

/// <summary>What sits on the card besides the text: nothing, a bar across the top, a short rule under the name, or a band down the left edge.</summary>
public enum OgDecoration { None, TopBar, UnderRule, LeftBand }

/// <summary>The look of the 1200×630 share image, chosen from the template's layout archetype (the way <see cref="CvPdfStyle"/> is for the PDF).
/// Only these values change between archetypes; the text is always the owner's name, role, domain and tagline.</summary>
public sealed record OgStyle(
    bool Dark, string Background, string Ink, string Muted, OgDecoration Decoration, float NameSize, float NameTop, float TaglineSize)
{
    /// <summary>Smallest contrast, against the card, that the drawn accent may have (WCAG AA for normal text).</summary>
    public const double MinContrast = 4.5;

    /// <summary>Today's card, so Showcase keeps its layout.</summary>
    public static readonly OgStyle Showcase = new(true, "#0B0F14", "#E6EDF3", "#8896A5", OgDecoration.None, 66f, 150f, 22f);
    public static readonly OgStyle Credentials = new(false, "#F8FAFC", "#0F172A", "#475569", OgDecoration.TopBar, 60f, 90f, 22f);
    public static readonly OgStyle Gallery = new(false, "#FAF7F2", "#1C1917", "#57534E", OgDecoration.UnderRule, 72f, 120f, 22f);
    public static readonly OgStyle Results = new(false, "#FFFFFF", "#0F172A", "#475569", OgDecoration.LeftBand, 64f, 120f, 30f);

    public static OgStyle For(string? archetype) => archetype switch
    {
        Archetypes.Credentials => Credentials,
        Archetypes.Gallery => Gallery,
        Archetypes.Results => Results,
        _ => Showcase,
    };

    /// <summary>The colour the card draws its accents in (domain line, tagline, bar, rule or band).
    /// Starts from the owner's picked dark tone on a dark card, otherwise from <paramref name="cvAccent"/> (the CV's print colour),
    /// and only when that does not reach <see cref="MinContrast"/> against the background is it mixed toward white (dark card)
    /// or black (light card) in 5% steps. A colour that already reads is returned unchanged, so a light card matches the CV exactly.
    /// A value that is not six-digit hex is never drawn: it falls back to <see cref="CvSections.DefaultAccent"/>.</summary>
    public string AccentFor(string cvAccent, string? pickedDarkAccent)
    {
        var start = Dark && IsHex(pickedDarkAccent) ? pickedDarkAccent!
                  : IsHex(cvAccent) ? cvAccent
                  : CvSections.DefaultAccent;
        var toward = Dark ? "#FFFFFF" : "#000000";
        var color = start;
        for (var step = 1; Contrast(color, Background) < MinContrast && step <= 20; step++)
            color = Mix(start, toward, step * 0.05);
        return color;
    }

    /// <summary>WCAG contrast ratio between two #rrggbb colours (1 to 21), the same whichever is first.</summary>
    public static double Contrast(string hexA, string hexB)
    {
        var a = Luminance(hexA);
        var b = Luminance(hexB);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static bool IsHex(string? value) => value is not null && Regex.IsMatch(value, "^#[0-9a-fA-F]{6}$");

    private static int Channel(string hex, int index) => int.Parse(hex.AsSpan(1 + index * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private static double Luminance(string hex)
    {
        static double Linear(int c)
        {
            var s = c / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(Channel(hex, 0)) + 0.7152 * Linear(Channel(hex, 1)) + 0.0722 * Linear(Channel(hex, 2));
    }

    private static string Mix(string from, string toward, double amount)
    {
        string One(int i) => ((int)Math.Round(Channel(from, i) + (Channel(toward, i) - Channel(from, i)) * amount)).ToString("X2", CultureInfo.InvariantCulture);
        return $"#{One(0)}{One(1)}{One(2)}";
    }
}
```

Note: `Contrast` is called with the accent and the background; every colour in `OgStyle` and `CvSections.DefaultAccent` is six-digit hex, so `Channel` never sees a bad value. `AccentFor` only calls it on values that passed `IsHex`.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~OgStyleTests" 2>&1 | tail -15; git checkout -- src/Portfolio.Web/wwwroot/css/app.css`
Expected: all `OgStyleTests` pass (the per-template theory has one case per shipped template, ten).

If a light-card case fails the contrast check, do not weaken the test: `AccentFor` already darkens, so a failure means a bug in `Mix` or `Luminance`. Check `Contrast("#000000", "#FFFFFF")` first.

- [ ] **Step 5: Commit**

```bash
git add src/Portfolio.Web/Services/OgStyle.cs tests/Portfolio.Web.Tests/Templates/OgStyleTests.cs
git commit -m "feat: OgStyle, a share-image preset for each layout archetype

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 2: Draw the card from a style and an accent

**Files:**
- Modify: `src/Portfolio.Web/Services/OgImage.cs` (whole file)
- Modify: `tests/Portfolio.Web.Tests/Templates/CvOutputTests.cs:177-184` (the existing share-image test)
- Modify: `tests/Portfolio.Web.Tests/Services/PdfFontsTests.cs:69` (glyph string)
- Test: `tests/Portfolio.Web.Tests/Templates/OgImageTests.cs` (create)

**Interfaces:**
- Consumes: `OgStyle` and `OgDecoration` from Task 1; `PdfFonts.Body`.
- Produces: `OgImage.Pages(string name, string title, string? domainLabel, string? tagline, OgStyle style, string accent) : IReadOnlyList<byte[]>` (one PNG per rendered page) and `OgImage.Generate(...)` with the same parameters returning the first page. The old four-argument `Generate` is removed.

- [ ] **Step 1: Write the failing tests**

Create `tests/Portfolio.Web.Tests/Templates/OgImageTests.cs`:

```csharp
using System.Buffers.Binary;
using Portfolio.Web.Services;
using QuestPDF.Infrastructure;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>The share image: one 1200×630 page per card, however long the text, and a different card for each preset and accent.</summary>
public class OgImageTests
{
    static OgImageTests()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        PdfFonts.Configure();
    }

    private static readonly OgStyle[] All = [OgStyle.Showcase, OgStyle.Credentials, OgStyle.Gallery, OgStyle.Results];

    private static IReadOnlyList<byte[]> Render(OgStyle style, string accent = "#1D4ED8", string name = "Casey Morgan", string role = "Specialist",
        string? domain = "OWNER.EXAMPLE", string? tagline = "A short tagline") =>
        OgImage.Pages(name, role, domain, tagline, style, accent);

    private static (int Width, int Height) SizeOf(byte[] png) =>
        (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));

    [Fact]
    public void EveryPreset_DrawsOneValidPng_OfTheShareImageSize()
    {
        foreach (var style in All)
        {
            var pages = Render(style);

            var png = Assert.Single(pages);
            Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png[..4]);
            Assert.Equal((1200, 630), SizeOf(png));
        }
    }

    [Fact]
    public void Generate_ReturnsThePageThatPagesDraws()
    {
        Assert.Equal(Render(OgStyle.Gallery)[0], OgImage.Generate("Casey Morgan", "Specialist", "OWNER.EXAMPLE", "A short tagline", OgStyle.Gallery, "#1D4ED8"));
    }

    [Fact]
    public void ThePresets_DrawDifferentCards_ForTheSameText()
    {
        var cards = All.Select(s => Convert.ToBase64String(Render(s)[0])).ToList();

        Assert.Equal(4, cards.Distinct().Count());
    }

    [Fact]
    public void TheAccent_ChangesTheCard_OnEveryPreset()
    {
        foreach (var style in All)
            Assert.NotEqual(Render(style, "#1D4ED8")[0], Render(style, "#be123c")[0]);
    }

    [Fact]
    public void WithNoDomainAndNoTagline_ItStillDrawsOnePage()
    {
        foreach (var style in All)
            Assert.Single(Render(style, domain: null, tagline: null));
    }

    [Fact]
    public void VeryLongText_StaysOnOneCard_OnEveryPreset()
    {
        var name = string.Join(' ', Enumerable.Repeat("Bartholomew-Alexandrovich", 6));
        var role = string.Join(' ', Enumerable.Repeat("Principal Distinguished Engineer", 8));
        var tagline = string.Join(' ', Enumerable.Repeat("Turning very long taglines into something that must still fit", 10));
        var domain = new string('W', 120) + ".EXAMPLE";

        foreach (var style in All)
            Assert.Single(Render(style, name: name, role: role, domain: domain, tagline: tagline));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~OgImageTests" 2>&1 | tail -15; git checkout -- src/Portfolio.Web/wwwroot/css/app.css`
Expected: build FAIL, `'OgImage' does not contain a definition for 'Pages'`.

- [ ] **Step 3: Rewrite `OgImage.cs`**

Replace the whole of `src/Portfolio.Web/Services/OgImage.cs`:

```csharp
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Portfolio.Web.Services;

/// <summary>Generates the 1200×630 Open Graph share image (name, role, domain, tagline) in the look of <see cref="OgStyle"/>.
/// The card is one page: every text line is capped with an ellipsis so long owner text cannot spill onto a second page.</summary>
public static class OgImage
{
    private const float Width = 1200f;
    private const float Height = 630f;
    private const float Band = 28f;

    public static byte[] Generate(string name, string title, string? domainLabel, string? tagline, OgStyle style, string accent) =>
        Pages(name, title, domainLabel, tagline, style, accent)[0];

    /// <summary>One PNG per rendered page. A correct card is always exactly one; tests assert that, so an overflow is caught
    /// rather than silently dropped by <see cref="Generate"/>.</summary>
    public static IReadOnlyList<byte[]> Pages(string name, string title, string? domainLabel, string? tagline, OgStyle style, string accent)
    {
        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(Width, Height, Unit.Point); // at RasterDpi 72, points map 1:1 to pixels
                page.Content().Background(style.Background).Layers(layers =>
                {
                    switch (style.Decoration)
                    {
                        case OgDecoration.TopBar:
                            layers.Layer().AlignTop().LineHorizontal(Band).LineColor(accent);
                            break;
                        case OgDecoration.LeftBand:
                            layers.Layer().AlignLeft().LineVertical(Band).LineColor(accent);
                            break;
                    }

                    layers.PrimaryLayer().PaddingHorizontal(80).PaddingVertical(70).Column(col =>
                    {
                        if (!string.IsNullOrWhiteSpace(domainLabel))
                            col.Item().Text(domainLabel).FontFamily(PdfFonts.Body).FontSize(20).FontColor(accent).ClampLines(1);
                        col.Item().PaddingTop(style.NameTop).Text(name).FontFamily(PdfFonts.Body).FontSize(style.NameSize).Bold().FontColor(style.Ink).ClampLines(2);
                        if (style.Decoration == OgDecoration.UnderRule)
                            col.Item().PaddingTop(18).Width(96).LineHorizontal(5).LineColor(accent);
                        col.Item().PaddingTop(14).Text(title).FontFamily(PdfFonts.Body).FontSize(30).FontColor(style.Muted).ClampLines(1);
                        if (!string.IsNullOrWhiteSpace(tagline))
                            col.Item().PaddingTop(40).Text(tagline).FontFamily(PdfFonts.Body).FontSize(style.TaglineSize).FontColor(accent).ClampLines(2);
                    });
                });
            });
        });

        return document.GenerateImages(new ImageGenerationSettings { ImageFormat = ImageFormat.Png, RasterDpi = 72 }).ToList();
    }
}
```

Compile notes: if the compiler reports CS1061 on `.ClampLines(...)` after `.FontColor(...)` (the span-style calls return a different type), move `.ClampLines(n)` to directly after `.Text(...)` on that line and keep the rest. `Colors` from `QuestPDF.Helpers` is no longer used; remove that `using` if a warning appears (the build must be warning-free).

- [ ] **Step 4: Update the two existing tests that this change touches**

In `tests/Portfolio.Web.Tests/Templates/CvOutputTests.cs`, replace the call in `TheShareImage_RendersWithTheBundledFont`:

```csharp
        var png = OgImage.Generate("Casey Morgan", "Specialist", "OWNER.EXAMPLE", "A short tagline", OgStyle.Showcase, "#60A5FA");
```

In `tests/Portfolio.Web.Tests/Services/PdfFontsTests.cs`, add the ellipsis the card can now print to the string checked in `TheBodyFont_HasTheTextCharactersTheCvPrints` (the last character before the closing quote):

```csharp
        Assert.True(HasEveryGlyph(file, "ABCxyz 0123456789 .,:;()/%$€£&@+#'\"–—·•éÉłñ…"), $"{file} lacks a character the CV prints.");
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~OgImageTests|FullyQualifiedName~PdfFontsTests|FullyQualifiedName~CvOutputTests" 2>&1 | tail -15; git checkout -- src/Portfolio.Web/wwwroot/css/app.css`
Expected: all pass. (Program.cs still calls the old four-argument `Generate`, so the whole solution does not build yet; building only the test project builds `Portfolio.Web` too. If the build stops on `Program.cs`, do Task 3 Step 3 first and come back; commit Tasks 2 and 3 together in that case.)

If `VeryLongText_StaysOnOneCard_OnEveryPreset` fails (more than one page), lower `NameTop` of the failing preset in `OgStyle` (Showcase first: 150 to 110) rather than loosening the clamps, then re-run `OgStyleTests` too. If `PdfFontsTests` reports the ellipsis missing from a font, replace `"…"` in `ClampLines`'s default by passing `ClampLines(n, "...")` and remove the added character from the glyph string.

- [ ] **Step 6: Commit**

```bash
git add src/Portfolio.Web/Services/OgImage.cs tests/Portfolio.Web.Tests/Templates/OgImageTests.cs tests/Portfolio.Web.Tests/Templates/CvOutputTests.cs tests/Portfolio.Web.Tests/Services/PdfFontsTests.cs
git commit -m "feat: the share image draws from an OgStyle and an accent, on one capped page

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 3: `/og.png` follows the saved template

**Files:**
- Modify: `src/Portfolio.Web/Program.cs:221-228` (the `/og.png` endpoint)
- Test: `tests/Portfolio.Web.Tests/Templates/OgImageRouteTests.cs` (create)

**Interfaces:**
- Consumes: `TemplateResolver.Resolve(SiteOptions)`, `TemplateView.Archetype`, `.CvAccent`, `.Accent`, `OgStyle.For`, `OgStyle.AccentFor`, `OgImage.Generate(name, title, domain, tagline, style, accent)`.
- Produces: the served image the route tests read.

- [ ] **Step 1: Write the failing tests**

Create `tests/Portfolio.Web.Tests/Templates/OgImageRouteTests.cs`:

```csharp
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Portfolio.Web.Services;
using Portfolio.Web.Tests.Support;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>What visitors get on /og.png: the saved template's look, never a preview, and fresh after a change.</summary>
public class OgImageRouteTests
{
    [Fact]
    public async Task TheServedImage_DiffersByArchetype_ForTheSameOwner()
    {
        var served = new Dictionary<string, byte[]>();
        foreach (var key in new[] { "software", "healthcare", "design-ux", "sales-bd" }) // showcase, credentials, gallery, results
        {
            using var app = new AdminApp();
            await ContentFlow.BlankSiteAsync(app, key);
            var response = await app.NewClient().GetAsync("/og.png");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
            served[key] = await response.Content.ReadAsByteArrayAsync();
        }

        Assert.Equal(4, served.Values.Select(Convert.ToBase64String).Distinct().Count());
    }

    [Fact]
    public async Task TheServedImage_FollowsASwitchOfTemplate_AtOnce()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app);
        var visitor = app.NewClient();
        var before = await visitor.GetByteArrayAsync("/og.png");
        Assert.Equal(before, await visitor.GetByteArrayAsync("/og.png")); // unchanged profile: the same image

        Assert.Equal(HttpStatusCode.Redirect, (await DemoSite.SwitchTemplateAsync(owner, "healthcare")).StatusCode);

        Assert.NotEqual(before, await visitor.GetByteArrayAsync("/og.png"));
    }

    [Fact]
    public async Task TheServedImage_FollowsTheOwnersAccentPick_OnceTheProfileIsSaved()
    {
        using var app = new AdminApp();
        await ContentFlow.BlankSiteAsync(app);
        var visitor = app.NewClient();
        var before = await visitor.GetByteArrayAsync("/og.png");

        using (var db = app.CreateDbContext())
        {
            db.SiteProfiles.Single().AccentColor = "rose";
            await db.SaveChangesAsync();
        }
        app.Services.GetRequiredService<ISiteProfileProvider>().Invalidate();

        Assert.NotEqual(before, await visitor.GetByteArrayAsync("/og.png"));
    }

    [Fact]
    public async Task APreview_NeverChangesTheImage_ForTheOwnerOrForAnyoneElse()
    {
        using var app = new AdminApp();
        var owner = await ContentFlow.BlankSiteAsync(app);
        var visitor = app.NewClient();
        var normal = await visitor.GetByteArrayAsync("/og.png");

        Assert.Equal(normal, await owner.GetByteArrayAsync("/og.png?preview=healthcare"));
        Assert.Equal(normal, await visitor.GetByteArrayAsync("/og.png?preview=healthcare"));
        Assert.Equal(normal, await visitor.GetByteArrayAsync("/og.png"));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~OgImageRouteTests" 2>&1 | tail -15; git checkout -- src/Portfolio.Web/wwwroot/css/app.css`
Expected: build FAIL on `Program.cs` (`No overload for method 'Generate' takes 4 arguments`) after Task 2. If you committed Task 2 on its own, the compile error is this step's failure; the behaviour test below fails once it compiles.

- [ ] **Step 3: Wire the endpoint**

In `src/Portfolio.Web/Program.cs`, replace the `/og.png` endpoint (currently lines 221 to 228):

```csharp
// Generate the Open Graph image from the current site identity, in the look of the saved template's layout archetype.
// Always the saved template, never an owner preview, because this response is cached for everyone.
app.MapGet("/og.png", async (ISiteProfileProvider profile, TemplateResolver templates) =>
{
    var s = await profile.GetAsync();
    var template = templates.Resolve(s);
    var style = OgStyle.For(template.Archetype);
    var accent = style.AccentFor(template.CvAccent, template.Accent?.Dark.Accent);
    var domainLabel = (s.Url ?? "").Replace("https://", "").Replace("http://", "").TrimEnd('/').ToUpperInvariant();
    var tagline = string.Join(" ", new[] { s.Hero.Headline, s.Hero.HeadlineAccent }.Where(x => !string.IsNullOrWhiteSpace(x)));
    return Results.File(OgImage.Generate(s.OwnerName, s.Role, domainLabel, tagline, style, accent), "image/png");
}).CacheOutput("Generated");
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~OgImageRouteTests|FullyQualifiedName~OgImageTests|FullyQualifiedName~OgStyleTests" 2>&1 | tail -15; git checkout -- src/Portfolio.Web/wwwroot/css/app.css`
Expected: all pass.

Then run the older tests that read `/og.png`, which must still pass unchanged:

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~ProfileEndToEndTests|FullyQualifiedName~ProfilePartEditorTests|FullyQualifiedName~SectionAccessibilityEndToEndTests|FullyQualifiedName~OnboardingFlowTests|FullyQualifiedName~PublicRouteSmokeTests|FullyQualifiedName~ArchetypeTemplateFlowTests" 2>&1 | tail -15; git checkout -- src/Portfolio.Web/wwwroot/css/app.css`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Portfolio.Web/Program.cs tests/Portfolio.Web.Tests/Templates/OgImageRouteTests.cs
git commit -m "feat: /og.png takes the saved template's accent and archetype look

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 4: Look at the cards (preview tool and visual check)

**Files:**
- Create: `tests/Portfolio.Web.Tests/Templates/OgImagePreviewTests.cs`
- Modify (only if the cards show a problem): `src/Portfolio.Web/Services/OgStyle.cs`, `src/Portfolio.Web/Services/OgImage.cs`

**Interfaces:**
- Consumes: `OgImage.Pages`, `OgStyle` presets, `OgStyle.AccentFor`.
- Produces: eight PNGs in the folder named by `OG_PREVIEW_DIR`.

- [ ] **Step 1: Write the preview tool**

Create `tests/Portfolio.Web.Tests/Templates/OgImagePreviewTests.cs`:

```csharp
using Portfolio.Web.Services;
using QuestPDF.Infrastructure;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>A tool, not a check: set OG_PREVIEW_DIR to a folder and this writes, for each archetype preset, a normal card and a long-text card so they
/// can be looked at. With the variable unset it does nothing (and so passes without exercising anything).</summary>
public class OgImagePreviewTests
{
    [Fact]
    public void WritesTwoCardsPerArchetype_WhenAskedTo()
    {
        var dir = Environment.GetEnvironmentVariable("OG_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(dir)) return;
        QuestPDF.Settings.License = LicenseType.Community;
        PdfFonts.Configure();
        Directory.CreateDirectory(dir);

        // The print accent each archetype's first template ships with.
        var presets = new (string Name, OgStyle Style, string CvAccent)[]
        {
            ("showcase", OgStyle.Showcase, "#1D4ED8"),
            ("credentials", OgStyle.Credentials, "#115e59"),
            ("gallery", OgStyle.Gallery, "#92320e"),
            ("results", OgStyle.Results, "#15375c"),
        };
        foreach (var (name, style, cvAccent) in presets)
        {
            var accent = style.AccentFor(cvAccent, null);
            File.WriteAllBytes(Path.Combine(dir, $"og-{name}.png"),
                OgImage.Generate("Casey Morgan", "Staff Engineer", "CASEY.EXAMPLE", "Ships calm, observable systems", style, accent));
            File.WriteAllBytes(Path.Combine(dir, $"og-{name}-long.png"),
                OgImage.Generate(
                    "Bartholomew Alexandrovich-Montgomery the Third of Lower Marlborough",
                    "Principal Distinguished Engineer and Head of Platform Reliability Engineering",
                    "A-VERY-LONG-PORTFOLIO-DOMAIN-NAME-FOR-TESTING.EXAMPLE",
                    "Turning very long taglines into something that has to be cut off at two lines or the card breaks apart at the bottom edge",
                    style, accent));
        }
    }
}
```

- [ ] **Step 2: Write the cards to the scratchpad and look at them**

Run:
```bash
export OG_PREVIEW_DIR="C:/Users/Hamza/AppData/Local/Temp/claude/004a69c27db82fd3/dc6cbec1-86bd-4ad6-9f7b-27d19de55aa0/scratchpad/og-preview"
dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~OgImagePreviewTests" 2>&1 | tail -8
git checkout -- src/Portfolio.Web/wwwroot/css/app.css
ls "$OG_PREVIEW_DIR"
```
Expected: 8 files, `og-showcase.png`, `og-showcase-long.png`, and the same for `credentials`, `gallery`, `results`.

Open all eight with the Read tool (it shows images) and check each, writing down what you saw:
- the text is inside the card, nothing is cut at the left, right or bottom edge;
- the decoration is present and reads as intended: nothing on Showcase, a solid bar across the top (Credentials), a short rule under the name (Gallery), a band down the left edge (Results);
- the domain line and tagline are legible in the accent colour;
- on the long cards, the name and tagline end in an ellipsis after two lines and the role after one.

If an element is missing or in the wrong place (for example a decoration does not draw, or the band is not full height), fix `OgImage.cs` or the preset values and re-run this step. Do not claim a card was looked at unless it was opened.

- [ ] **Step 3: Re-run the focused tests after any fix**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~OgStyleTests|FullyQualifiedName~OgImageTests|FullyQualifiedName~OgImageRouteTests" 2>&1 | tail -8; git checkout -- src/Portfolio.Web/wwwroot/css/app.css`
Expected: all pass.

- [ ] **Step 4: Commit**

```bash
git add tests/Portfolio.Web.Tests/Templates/OgImagePreviewTests.cs src/Portfolio.Web/Services
git commit -m "test: an opt-in tool that writes the share-image cards for a visual check

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

---

### Task 5: Verify, record, and hand over

**Files:**
- Modify: `docs/templates-and-onboarding-plan.md` (the "Phase 6c" block near line 842 and the "Phase 6: CV output per template" list near line 873)

**Interfaces:**
- Consumes: the results of Tasks 1 to 4.
- Produces: the Phase 6d record that a reviewer reads.

- [ ] **Step 1: Run the real build and the wider test run**

Run:
```bash
dotnet build Portfolio.slnx -p:TailwindRequired=true 2>&1 | tail -6
dotnet test Portfolio.slnx --filter "FullyQualifiedName!~ImageProcessorTests" --no-build 2>&1 | tail -15
git status --short
```
Expected: build 0 warnings, 0 errors. Tests: the two known CRLF-only failures (`SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots`, `OnboardingAccessibilityAccentTests.WithNoAccentPicked_ThePublicPageHasNoAccentOverride`) and nothing else. Record the real totals and elapsed time. If `app.css` shows as modified, `git checkout -- src/Portfolio.Web/wwwroot/css/app.css`. A failure that is not one of those two is a real failure: fix it before continuing.

- [ ] **Step 2: Review the diff**

Run `git diff feature/phase-6c-pdf-fonts-layouts...HEAD --stat` and give the `quality-reviewer` agent that range, the spec path and the list of tests. Fix every finding it reports, then re-run the focused tests from Task 3 Step 4.

- [ ] **Step 3: Write the Phase 6d record**

Add a block after "Phase 6c" in `docs/templates-and-onboarding-plan.md`, in the same shape as the 6c block (heading `#### Phase 6d: the share image per template (done, pending independent review)`, spec and plan paths, branch, then **Run**, **Looked at**, **Not looked at**, **Known gaps**, **Deviations from the spec**). Fill each with the real facts: the exact build and test counts from Step 1, which of the eight preview PNGs were opened (from Task 4), and what was not looked at (a real owner's long data, a social platform's own preview rendering, `/og.png` in a running browser). Known gaps to state: scripts the bundled fonts lack print as boxes (the 6c gap, unchanged); platforms cache link previews for days; Software's unpicked accent is a lighter blue than before. List any deviation from the spec honestly; if there is none, write "None".

Also change the line in the "Phase 6: CV output per template" list that says `Still open: /og.png taking the template's look.` to say it is done in Phase 6d.

- [ ] **Step 4: Commit**

```bash
git add docs/templates-and-onboarding-plan.md
git commit -m "docs: record Phase 6d and its verification

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>"
```

- [ ] **Step 5: Stop and hand over**

Do not push, open a PR or merge. Report to the owner: the branch, that it is based on the unmerged 6c branch (PR #63), the test totals with the excluded `ImageProcessorTests` stated, which preview cards were seen, and that an independent Opus review is still owed before merge (plan doc, section 7).

---

## Self-review

**Spec coverage.**
- Style by archetype, four presets, Showcase unchanged: Task 1 (presets, tests), Task 2 (drawing), Task 4 (looked at).
- Accent rules (light uses CV accent exactly; dark uses picked dark tone, else lightened; junk hex falls back): Task 1 `AccentFor` and its tests.
- Saved template, never preview: Task 3 endpoint and `APreview_NeverChangesTheImage_ForTheOwnerOrForAnyoneElse`.
- Fitting text, one page, glyph check: Task 2 (`Pages`, clamps, long-text test, ellipsis in the glyph test).
- Tests listed in the spec: presets total/fallback/distinct (Task 1), contrast over every template and accent (Task 1), valid 1200×630 PNG per archetype (Task 2), different bytes per archetype and per accent (Tasks 2 and 3), template and accent switch refresh and preview (Task 3), older `/og.png` tests unchanged (Task 3 Step 4), preview PNGs including long text (Task 4).
- Plan-doc record, Software colour change, platform caching note, dependency on PR #63: Task 5 and Global Constraints.
- Out of scope items are untouched: no change to `Cv.cshtml`, blog and project cover overrides, fonts, migration, CSP or packages.

**Placeholder scan.** No TBD or "similar to" steps; every code step has code. Task 5 Step 3 asks for facts that only exist after the run (counts, which PNGs were opened); that is a record of results, not unwritten design.

**Type consistency.** `OgStyle(bool Dark, string Background, string Ink, string Muted, OgDecoration Decoration, float NameSize, float NameTop, float TaglineSize)`, `OgStyle.For`, `AccentFor(string, string?)`, `Contrast(string, string)`, `OgImage.Pages` and `OgImage.Generate(name, title, domainLabel, tagline, style, accent)` are spelled the same in every task and test. The existing test `CvOutputTests.TheShareImage_RendersWithTheBundledFont` is updated in the same task that changes the signature.

**Known risks the executor should watch.** QuestPDF API behaviour was checked only against the package's XML docs, not run: `ClampLines` placement, `LineHorizontal`/`LineVertical` inside a layer, and `AlignLeft().LineVertical(...)` filling the full height. Task 2's notes and Task 4's visual check exist to catch each of these.
