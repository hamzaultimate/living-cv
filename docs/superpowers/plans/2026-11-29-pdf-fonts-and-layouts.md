# PDF fonts and per-archetype CV layouts (Phase 6c) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `/cv.pdf` and `/og.png` render on every host with bundled fonts, and the four layout archetypes print visibly different single-column CV PDFs.

**Architecture:** Three font files (Inter Regular and Bold, plus a 13 KB renamed symbol subset holding "▸") ship as content under `Assets/Fonts`. QuestPDF 2026.x finds fonts in the application folder by itself, so no registration code is needed; a small `PdfFonts` class names the families, checks the files exist at start-up and sets the QuestPDF strictness flags. A `CvPdfStyle` record, chosen from the template's archetype and carried on `CvData`, drives the one shared `CvDocument`.

**Tech Stack:** .NET 10, QuestPDF 2026.9.2, SkiaSharp (already referenced, used by tests to read font coverage), xUnit. Spec: `docs/superpowers/specs/2026-11-29-pdf-fonts-and-layouts-design.md`.

## Global Constraints

- Work in the worktree `E:\Repos\living-cv\.claude\worktrees\pdf-fonts`, branch `feature/phase-6c-pdf-fonts-layouts`. Never switch branches in `E:\Repos\living-cv`.
- No assistant or tool names in commit messages, code comments or PR text (repo working agreement). No `Co-Authored-By` lines. Never push, merge or open a PR unless asked.
- Only OFL or equivalent-licence fonts, with the licence text shipped beside them.
- Every preset is one column of real text: no text in images, no tables or text boxes for layout, reading order equals visual order, headings are real text.
- Section order and accent stay as Phase 6a made them (`CvData.SectionOrder`, `CvData.Accent`).
- Out of scope: `/og.png` taking the template's look (only its font changes), multi-column or sidebar layouts, any change to `/cv` HTML (`Cv.cshtml`), the ATS services or the admin. The unmerged branch `feature/phase-6b-cv-check` edits those files; this plan must not.
- Build and test commands run from the worktree root. `dotnet build` and `dotnet test` regenerate `src/Portfolio.Web/wwwroot/css/app.css` with Windows-only differences. This plan adds no Tailwind classes, so after every build or test run restore it with `git checkout -- src/Portfolio.Web/wwwroot/css/app.css` and never stage it. Stage files by explicit path, never `git add -A`.
- The full suite cannot finish on this machine (`ImageProcessorTests` crashes the host). Use `--filter "FullyQualifiedName!~ImageProcessorTests"` and say the totals are not the whole suite. `SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots` and `OnboardingAccessibilityAccentTests.WithNoAccentPicked_ThePublicPageHasNoAccentOverride` fail on a CRLF working tree for reasons unrelated to this work.

## File Structure

| File | Responsibility |
|---|---|
| `src/Portfolio.Web/Assets/Fonts/*` (new) | The font files, licences and a provenance README. |
| `tools/fonts/make-cv-symbols.py` (new) | Reproducible recipe that builds `CvSymbols-Regular.ttf`. |
| `src/Portfolio.Web/Services/PdfFonts.cs` (new) | Family names, file list, start-up check, QuestPDF strictness flags. |
| `src/Portfolio.Web/Services/CvPdfStyle.cs` (new) | The style record, the four presets, `For(archetype)`. |
| `src/Portfolio.Web/Services/CvDocument.cs` | `CvData` gains `Style`; `CvDocument` draws from it and from the bundled fonts. |
| `src/Portfolio.Web/Services/OgImage.cs` | Uses the bundled font. |
| `src/Portfolio.Web/Services/PortfolioContentService.cs` | `BuildCvDataAsync` sets `Style` from the archetype. |
| `src/Portfolio.Web/Program.cs`, `Portfolio.Web.csproj` | Calls `PdfFonts.Configure()`; copies `Assets/Fonts` to output and publish. |
| `tests/Portfolio.Web.Tests/Services/PdfFontsTests.cs` (new) | Font files, names and coverage. |
| `tests/Portfolio.Web.Tests/Templates/CvPdfStyleTests.cs` (new) | Presets. |
| `tests/Portfolio.Web.Tests/Templates/CvOutputTests.cs`, `CvDataTests.cs` | Strict renders, style per archetype, PDFs differ. |
| `tests/Portfolio.Web.Tests/Templates/CvPdfPreviewTests.cs` (new) | Opt-in PNG dump for a manual look. |

---

### Task 1: Bundle the fonts and `PdfFonts`

**Files:**
- Create: `src/Portfolio.Web/Assets/Fonts/Inter-Regular.ttf`, `Inter-Bold.ttf`, `CvSymbols-Regular.ttf`, `Inter-OFL.txt`, `CvSymbols-LICENSE.txt`, `README.md`
- Create: `tools/fonts/make-cv-symbols.py`
- Create: `src/Portfolio.Web/Services/PdfFonts.cs`
- Modify: `src/Portfolio.Web/Portfolio.Web.csproj` (the `<ItemGroup>` holding the `Templates` content, around line 12-16)
- Modify: `src/Portfolio.Web/Program.cs:73` (after the `QuestPDF.Settings.License` line)
- Test: `tests/Portfolio.Web.Tests/Services/PdfFontsTests.cs`

**Interfaces:**
- Produces: `PdfFonts.Body` = `"Inter"`, `PdfFonts.Symbols` = `"Cv Symbols"` (family names as stored in the files); `PdfFonts.Directory` (`string`, `<BaseDirectory>/Assets/Fonts`); `PdfFonts.Files` (`IReadOnlyList<string>`); `PdfFonts.Configure(string? directory = null)` (throws `InvalidOperationException` naming the missing path; sets `ThrowOnMissingFontFamilies = true` and `ThrowOnMissingTextGlyphs = false`). Test helper `PdfFontsTests.HasEveryGlyph(string file, string text)` (`internal static bool`) used by Task 3.

Why `ThrowOnMissingTextGlyphs = false` in the running app: the flag is on by default and an owner may type a name or summary in a script Inter lacks (CJK, Arabic). A missing glyph must draw a replacement character, not return HTTP 500. The glyphs the code itself prints are guarded by the Skia coverage tests instead.

- [ ] **Step 1: Write the failing tests**

Create `tests/Portfolio.Web.Tests/Services/PdfFontsTests.cs`:

```csharp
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
        return text.EnumerateRunes().All(r => face.ContainsGlyph(r.Value));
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
        Assert.True(HasEveryGlyph(file, "ABCxyz 0123456789 .,:;()/%$€£&@+#'\"–—·•éÉłñ"), $"{file} lacks a character the CV prints.");
    }

    [Fact]
    public void TheSymbolFont_HasTheImpactMarker()
    {
        Assert.True(HasEveryGlyph("CvSymbols-Regular.ttf", "▸"));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~PdfFontsTests"`
Expected: build error `The name 'PdfFonts' does not exist in the current context`.

- [ ] **Step 3: Fetch and build the font files**

Create `tools/fonts/make-cv-symbols.py`:

```python
"""Builds src/Portfolio.Web/Assets/Fonts/CvSymbols-Regular.ttf: DejaVu Sans reduced to the one glyph the CV prints
(U+25B8) and renamed "Cv Symbols", because the DejaVu licence requires a modified font to drop the original name.

Usage: python tools/fonts/make-cv-symbols.py <path to DejaVuSans.ttf> <output .ttf>
Needs: pip install fonttools
"""
import sys
from fontTools import subset
from fontTools.ttLib import TTFont

source, target = sys.argv[1], sys.argv[2]
options = subset.Options()
options.layout_features = []
options.name_IDs = [0, 1, 2, 3, 4, 5, 6, 13, 14]
options.notdef_outline = True

font = TTFont(source)
subsetter = subset.Subsetter(options)
subsetter.populate(unicodes=[0x25B8])
subsetter.subset(font)

for record in font["name"].names:
    if record.nameID in (1, 16, 4):
        record.string = "Cv Symbols"
    elif record.nameID in (2, 17):
        record.string = "Regular"
    elif record.nameID == 6:
        record.string = "CvSymbols-Regular"
    elif record.nameID == 3:
        record.string = "CvSymbols-Regular-1"
font.save(target)
```

Run (bash, from the worktree root; `mkdir` and `curl` write to a scratch folder outside the repo):

```bash
mkdir -p src/Portfolio.Web/Assets/Fonts && S=$(mktemp -d) && cd "$S"
curl -sL -o inter.zip https://github.com/rsms/inter/releases/download/v4.1/Inter-4.1.zip
curl -sL -o dejavu.tar.bz2 https://github.com/dejavu-fonts/dejavu-fonts/releases/download/version_2_37/dejavu-fonts-ttf-2.37.tar.bz2
unzip -q inter.zip -d inter && tar xjf dejavu.tar.bz2
cd - >/dev/null
cp "$S/inter/extras/ttf/Inter-Regular.ttf" "$S/inter/extras/ttf/Inter-Bold.ttf" src/Portfolio.Web/Assets/Fonts/
cp "$S/inter/LICENSE.txt" src/Portfolio.Web/Assets/Fonts/Inter-OFL.txt
cp "$S/dejavu-fonts-ttf-2.37/LICENSE" src/Portfolio.Web/Assets/Fonts/CvSymbols-LICENSE.txt
pip install -q fonttools
python tools/fonts/make-cv-symbols.py "$S/dejavu-fonts-ttf-2.37/ttf/DejaVuSans.ttf" src/Portfolio.Web/Assets/Fonts/CvSymbols-Regular.ttf
ls -la src/Portfolio.Web/Assets/Fonts
```

Expected: Inter-Regular.ttf about 401 KB, Inter-Bold.ttf about 410 KB, CvSymbols-Regular.ttf under 20 KB, two licence files. Open `Inter-OFL.txt` and confirm it says "SIL Open Font License, Version 1.1"; open `CvSymbols-LICENSE.txt` and confirm it is the Bitstream Vera / DejaVu licence. If either download fails or the licence text differs, stop and report.

Create `src/Portfolio.Web/Assets/Fonts/README.md`:

```markdown
# Fonts for the PDF CV and the share image

QuestPDF 2026.x reads no system fonts, so these ship with the app and are found by scanning the application folder.

| File | Source | Licence |
|---|---|---|
| `Inter-Regular.ttf`, `Inter-Bold.ttf` | Inter 4.1, `extras/ttf` of https://github.com/rsms/inter/releases/tag/v4.1 | SIL Open Font License 1.1 (`Inter-OFL.txt`) |
| `CvSymbols-Regular.ttf` | DejaVu Sans 2.37 reduced to U+25B8 and renamed "Cv Symbols" by `tools/fonts/make-cv-symbols.py` | Bitstream Vera / DejaVu licence (`CvSymbols-LICENSE.txt`) |

Inter has no "▸" glyph; the symbol font supplies it as a fallback. To change a font, replace the file, keep the family
names in `Services/PdfFonts.cs` in step with the names stored in the files, and run `PdfFontsTests`.
```

- [ ] **Step 4: Write `PdfFonts`**

Create `src/Portfolio.Web/Services/PdfFonts.cs`:

```csharp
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

    /// <summary>Fails fast, naming the file, when a bundled font is missing, then sets how QuestPDF reports problems.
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
        }

        QuestPDF.Settings.ThrowOnMissingFontFamilies = true;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;
    }
}
```

- [ ] **Step 5: Copy the fonts to output and call `Configure` at start-up**

In `src/Portfolio.Web/Portfolio.Web.csproj`, after the `preview.png` line in the first content `<ItemGroup>`, add:

```xml
    <!-- Fonts for the PDF CV and the share image. QuestPDF reads only fonts it is given (no system fonts) and scans the application folder for them. -->
    <Content Include="Assets\Fonts\**\*" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
```

In `src/Portfolio.Web/Program.cs`, directly after `QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;` add:

```csharp
PdfFonts.Configure();
```

(`Portfolio.Web.Services` is already imported in `Program.cs`; if the build says otherwise, add `using Portfolio.Web.Services;`.)

- [ ] **Step 6: Run the tests to verify they pass**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~PdfFontsTests"`
Expected: 7 passed (the theory counts twice), 0 failed. If `ContainsGlyph` does not compile in this SkiaSharp version, replace the lambda body with `face.GetGlyph(r.Value) != 0`. If `TheBodyFont_HasTheTextCharactersTheCvPrints` names a missing character, the font choice is wrong: report it, do not delete the character from the test.

Then restore the generated stylesheet: `git checkout -- src/Portfolio.Web/wwwroot/css/app.css`

- [ ] **Step 7: Commit**

```bash
git add src/Portfolio.Web/Assets/Fonts src/Portfolio.Web/Services/PdfFonts.cs src/Portfolio.Web/Portfolio.Web.csproj src/Portfolio.Web/Program.cs tools/fonts/make-cv-symbols.py tests/Portfolio.Web.Tests/Services/PdfFontsTests.cs
git commit -m "feat: bundle the PDF fonts and check them at start-up"
```

---

### Task 2: Use the bundled fonts in the PDF and the share image

**Files:**
- Modify: `src/Portfolio.Web/Services/CvDocument.cs:62`
- Modify: `src/Portfolio.Web/Services/OgImage.cs:20-24`
- Modify (remove the font-check workaround): `tests/Portfolio.Web.Tests/Support/AdminApp.cs:125`, `tests/Portfolio.Web.Tests/Routes/PublicRouteSmokeTests.cs:15-17`, `tests/Portfolio.Web.Tests/Routes/DatabaseBackedProfileTests.cs:25`, `tests/Portfolio.Web.Tests/Templates/CvOutputTests.cs:22`
- Test: `tests/Portfolio.Web.Tests/Templates/CvOutputTests.cs`

**Interfaces:**
- Consumes: `PdfFonts.Body`, `PdfFonts.Symbols`, `PdfFonts.Configure()` (Task 1).
- Produces: `CvOutputTests.FullData(CvPdfStyle? style = null, string? accent = null)` is added in Task 5; here only `FullData()` (no parameters) is defined, as `internal static CvData FullData()`, full content with highlight and impact lines.

- [ ] **Step 1: Write the failing tests and stop the tests hiding the problem**

In `tests/Portfolio.Web.Tests/Templates/CvOutputTests.cs`, replace the static constructor body line `QuestPDF.Settings.ThrowOnMissingFontFamilies = false; // as AdminApp does` with `PdfFonts.Configure();`.

In the other three files, delete the lines that set `QuestPDF.Settings.ThrowOnMissingFontFamilies = false;` (in `PublicRouteSmokeTests` also the three comment lines above it, which describe Arial). Leave the surrounding braces and `_connection.Open();` etc. intact.

Add to `CvOutputTests`, after `Pdf(...)`:

```csharp
    /// <summary>Full content: highlight lines and impact lines, which print the "▸" marker that a host without the right fonts cannot draw.</summary>
    internal static CvData FullData() => Data() with
    {
        Experience = new List<Experience>
        {
            new() { Company = "Example Co", Title = "Lead", Start = "2020", End = "2024", Summary = "Ran the place.", Highlights = new List<string> { "Cut costs by 20% in a year" } },
        },
        Projects = new List<Project>
        {
            new() { Title = "Rota", Slug = "rota", Summary = "A rota.", Impact = new List<string> { "9 sites", "40% faster" } },
        },
    };

    [Fact]
    public void ThePdf_RendersWithTheBundledFonts_IncludingTheImpactMarker()
    {
        var previous = QuestPDF.Settings.ThrowOnMissingTextGlyphs;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = true; // here a missing glyph must fail
        try
        {
            var bytes = new CvDocument(FullData()).GeneratePdf();
            Assert.Equal("%PDF", Encoding.Latin1.GetString(bytes, 0, 4));
        }
        finally { QuestPDF.Settings.ThrowOnMissingTextGlyphs = previous; }
    }

    [Fact]
    public void TheShareImage_RendersWithTheBundledFont()
    {
        var png = OgImage.Generate("Casey Morgan", "Specialist", "OWNER.EXAMPLE", "A short tagline");

        Assert.True(png.Length > 1000);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png[..4]);
    }

    [Theory]
    [MemberData(nameof(TemplateOnboardingManifestTests.ShippedKeys), MemberType = typeof(TemplateOnboardingManifestTests))]
    public async Task TheServedPdf_RendersForEveryTemplate_WithItsSampleContent(string key)
    {
        using var app = new AdminApp();
        await ApplyContentAsync(app, key);

        var response = await app.NewClient().GetAsync("/cv.pdf");
        var bytes = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("%PDF", Encoding.Latin1.GetString(bytes, 0, 4));
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~CvOutputTests"`
Expected: the three new test groups FAIL with a `DocumentDrawingException` that names the font family `Arial` as unavailable (the host now reports it, because the flag is no longer switched off). The older `CvOutputTests` also fail for the same reason, which proves they never rendered a real PDF with the checks on.

- [ ] **Step 3: Swap the font family**

In `CvDocument.cs` line 62 replace `.FontFamily("Arial")` with `.FontFamily(PdfFonts.Body, PdfFonts.Symbols)`:

```csharp
            page.DefaultTextStyle(x => x.FontSize(10).FontColor(Ink).FontFamily(PdfFonts.Body, PdfFonts.Symbols));
```

In `OgImage.cs` replace each of the four `.FontFamily("Arial")` with `.FontFamily(PdfFonts.Body)`.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~CvOutputTests|FullyQualifiedName~PublicRouteSmokeTests|FullyQualifiedName~DatabaseBackedProfileTests|FullyQualifiedName~PdfFontsTests"`
Expected: all pass. If `ThePdf_RendersWithTheBundledFonts_IncludingTheImpactMarker` fails naming "▸", the fallback chain does not work: stop and report (do not set the glyph flag false to make it pass).

Restore the stylesheet: `git checkout -- src/Portfolio.Web/wwwroot/css/app.css`

- [ ] **Step 5: Commit**

```bash
git add src/Portfolio.Web/Services/CvDocument.cs src/Portfolio.Web/Services/OgImage.cs tests/Portfolio.Web.Tests
git commit -m "fix: render the CV PDF and share image with the bundled fonts"
```

---

### Task 3: `CvPdfStyle` and its presets

**Files:**
- Create: `src/Portfolio.Web/Services/CvPdfStyle.cs`
- Test: `tests/Portfolio.Web.Tests/Templates/CvPdfStyleTests.cs`

**Interfaces:**
- Consumes: `Archetypes.Known`, `Archetypes.Showcase/Credentials/Gallery/Results` (`TemplateDefinition.cs`); `PdfFontsTests.HasEveryGlyph` (Task 1).
- Produces: enums `CvHeader { Stacked, Banded }`, `CvScale { Compact, Regular, Airy }`, `CvHeading { Ruled, Plain, Block }`, `CvContacts { Line, Stacked }`; `record CvPdfStyle(CvHeader Header, CvScale Scale, CvHeading Heading, string Marker, CvContacts Contacts)` with `static readonly CvPdfStyle Showcase, Credentials, Gallery, Results`, `static CvPdfStyle For(string? archetype)`, `float Size(float points)`, `float SectionGap`, `static readonly IReadOnlyList<string> Markers`.

- [ ] **Step 1: Write the failing tests**

Create `tests/Portfolio.Web.Tests/Templates/CvPdfStyleTests.cs`:

```csharp
using Portfolio.Web.Services;
using Portfolio.Web.Tests.Services;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>The four CV PDF presets, one per layout archetype.</summary>
public class CvPdfStyleTests
{
    private static readonly CvPdfStyle[] All = [CvPdfStyle.Showcase, CvPdfStyle.Credentials, CvPdfStyle.Gallery, CvPdfStyle.Results];

    private static int Differences(CvPdfStyle a, CvPdfStyle b) =>
        new[] { a.Header != b.Header, a.Scale != b.Scale, a.Heading != b.Heading, a.Marker != b.Marker, a.Contacts != b.Contacts }.Count(x => x);

    [Fact]
    public void For_GivesEachKnownArchetypeItsOwnPreset()
    {
        Assert.Equal(CvPdfStyle.Showcase, CvPdfStyle.For(Archetypes.Showcase));
        Assert.Equal(CvPdfStyle.Credentials, CvPdfStyle.For(Archetypes.Credentials));
        Assert.Equal(CvPdfStyle.Gallery, CvPdfStyle.For(Archetypes.Gallery));
        Assert.Equal(CvPdfStyle.Results, CvPdfStyle.For(Archetypes.Results));
        Assert.Equal(Archetypes.Known.Count, All.Length); // a new archetype needs a preset and a line above
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-archetype")]
    public void For_FallsBackToShowcase_ForAnythingElse(string? archetype)
    {
        Assert.Equal(CvPdfStyle.Showcase, CvPdfStyle.For(archetype));
    }

    [Fact]
    public void Showcase_IsTodaysLook()
    {
        Assert.Equal(new CvPdfStyle(CvHeader.Stacked, CvScale.Regular, CvHeading.Ruled, "▸", CvContacts.Line), CvPdfStyle.Showcase);
        Assert.Equal(10f, CvPdfStyle.Showcase.Size(10f));
        Assert.Equal(12f, CvPdfStyle.Showcase.SectionGap);
    }

    [Fact]
    public void TheFourPresets_AreAllDifferent()
    {
        Assert.Equal(4, All.Distinct().Count());
    }

    [Fact]
    public void EveryOtherPreset_DiffersFromShowcase_InAtLeastTwoParameters()
    {
        foreach (var style in All.Skip(1))
            Assert.True(Differences(style, CvPdfStyle.Showcase) >= 2, $"{style} is too close to Showcase.");
    }

    [Fact]
    public void EveryPresetMarker_IsOneOfTheListedMarkers_AndIsInAFontTheDocumentUses()
    {
        foreach (var style in All)
        {
            Assert.Contains(style.Marker, CvPdfStyle.Markers);
            var inBody = PdfFontsTests.HasEveryGlyph("Inter-Regular.ttf", style.Marker);
            var inSymbols = PdfFontsTests.HasEveryGlyph("CvSymbols-Regular.ttf", style.Marker);
            Assert.True(inBody || inSymbols, $"No bundled font has the marker '{style.Marker}'.");
        }
    }

    [Fact]
    public void TheScale_ChangesSizeAndSpacing_AndRegularChangesNothing()
    {
        var compact = CvPdfStyle.Showcase with { Scale = CvScale.Compact };
        var airy = CvPdfStyle.Showcase with { Scale = CvScale.Airy };

        Assert.True(compact.Size(10f) < 10f && compact.SectionGap < 12f);
        Assert.True(airy.Size(10f) > 10f && airy.SectionGap > 12f);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~CvPdfStyleTests"`
Expected: build error, `CvPdfStyle` does not exist.

- [ ] **Step 3: Write the style**

Create `src/Portfolio.Web/Services/CvPdfStyle.cs`:

```csharp
namespace Portfolio.Web.Services;

/// <summary>How the name block opens the page: as plain lines, or under a solid accent bar with a heavier rule.</summary>
public enum CvHeader { Stacked, Banded }

/// <summary>Type size and the gap between sections.</summary>
public enum CvScale { Compact, Regular, Airy }

/// <summary>How a section title is drawn: accent text over a grey rule, accent text alone, or white text on an accent block.</summary>
public enum CvHeading { Ruled, Plain, Block }

/// <summary>Contacts as one line with separators, or one per line.</summary>
public enum CvContacts { Line, Stacked }

/// <summary>The look of the CV PDF, chosen from the template's layout archetype. Every preset is one column of real text,
/// so ATS parsers read it in order; only these parameters change between archetypes.</summary>
public sealed record CvPdfStyle(CvHeader Header, CvScale Scale, CvHeading Heading, string Marker, CvContacts Contacts)
{
    /// <summary>The characters a preset may use as the bullet before an impact or highlight line. Each must be in a bundled font (checked by a test).</summary>
    public static readonly IReadOnlyList<string> Markers = ["▸", "•", "–"];

    /// <summary>Today's look; also the fallback for an archetype with no preset.</summary>
    public static readonly CvPdfStyle Showcase = new(CvHeader.Stacked, CvScale.Regular, CvHeading.Ruled, "▸", CvContacts.Line);
    public static readonly CvPdfStyle Credentials = new(CvHeader.Banded, CvScale.Compact, CvHeading.Block, "•", CvContacts.Stacked);
    public static readonly CvPdfStyle Gallery = new(CvHeader.Stacked, CvScale.Airy, CvHeading.Plain, "–", CvContacts.Line);
    public static readonly CvPdfStyle Results = new(CvHeader.Banded, CvScale.Regular, CvHeading.Ruled, "•", CvContacts.Line);

    public static CvPdfStyle For(string? archetype) => archetype switch
    {
        Archetypes.Credentials => Credentials,
        Archetypes.Gallery => Gallery,
        Archetypes.Results => Results,
        _ => Showcase,
    };

    /// <summary>A type size in points, scaled for this preset. <see cref="CvScale.Regular"/> returns it unchanged.</summary>
    public float Size(float points) => points * Scale switch
    {
        CvScale.Compact => 0.95f,
        CvScale.Airy => 1.05f,
        _ => 1f,
    };

    /// <summary>Space between sections in points.</summary>
    public float SectionGap => Scale switch
    {
        CvScale.Compact => 9f,
        CvScale.Airy => 16f,
        _ => 12f,
    };
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~CvPdfStyleTests"`
Expected: 8 passed. Restore the stylesheet: `git checkout -- src/Portfolio.Web/wwwroot/css/app.css`

- [ ] **Step 5: Commit**

```bash
git add src/Portfolio.Web/Services/CvPdfStyle.cs tests/Portfolio.Web.Tests/Templates/CvPdfStyleTests.cs
git commit -m "feat: CvPdfStyle, a PDF preset for each layout archetype"
```

---

### Task 4: `CvData` carries the style

**Files:**
- Modify: `src/Portfolio.Web/Services/CvDocument.cs:9-21` (the `CvData` record)
- Modify: `src/Portfolio.Web/Services/PortfolioContentService.cs:117`
- Test: `tests/Portfolio.Web.Tests/Templates/CvDataTests.cs`

**Interfaces:**
- Consumes: `CvPdfStyle.For(string?)` (Task 3), `TemplateView.Archetype` (`string`).
- Produces: `CvData.Style` (`CvPdfStyle?`, last positional parameter, default `null` meaning Showcase); `BuildCvDataAsync` fills it.

- [ ] **Step 1: Write the failing tests**

Add to `CvDataTests` (after `TheOrder_IsTheTemplatesOwn`):

```csharp
    private static readonly Dictionary<string, CvPdfStyle> ExpectedStyle = new()
    {
        ["software"] = CvPdfStyle.Showcase,
        ["data-analytics"] = CvPdfStyle.Showcase,
        ["product-management"] = CvPdfStyle.Showcase,
        ["healthcare"] = CvPdfStyle.Credentials,
        ["education"] = CvPdfStyle.Credentials,
        ["design-ux"] = CvPdfStyle.Gallery,
        ["photography-film"] = CvPdfStyle.Gallery,
        ["marketing-content"] = CvPdfStyle.Results,
        ["sales-bd"] = CvPdfStyle.Results,
        ["finance-accounting"] = CvPdfStyle.Results,
    };

    [Theory]
    [MemberData(nameof(TemplateOnboardingManifestTests.ShippedKeys), MemberType = typeof(TemplateOnboardingManifestTests))]
    public async Task TheStyle_IsThePresetOfTheTemplatesArchetype(string key)
    {
        var (service, _) = Build();

        var data = await service.BuildCvDataAsync(Site(key));

        Assert.Equal(ExpectedStyle[key], data.Style);
    }

    [Fact]
    public void EveryShippedTemplate_HasAnExpectedStyle()
    {
        Assert.Equal(new TemplateCatalog(TemplatesDir).All.Select(t => t.Key).OrderBy(x => x), ExpectedStyle.Keys.OrderBy(x => x));
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~CvDataTests"`
Expected: build error, `CvData` has no `Style`.

- [ ] **Step 3: Add the field and fill it**

In `CvDocument.cs` change the `CvData` record's last two lines to:

```csharp
    IReadOnlyList<string>? SectionOrder = null,
    string? Accent = null,
    CvPdfStyle? Style = null);
```

In `PortfolioContentService.cs` change the return of `BuildCvDataAsync` to:

```csharp
        return new CvData(site.OwnerName, site.Role, site.Summary, contacts, roles, groups, projects, certs, site.Url, headings, order, template.CvAccent, CvPdfStyle.For(template.Archetype));
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~CvDataTests|FullyQualifiedName~CvOutputTests"`
Expected: all pass. Restore the stylesheet: `git checkout -- src/Portfolio.Web/wwwroot/css/app.css`

- [ ] **Step 5: Commit**

```bash
git add src/Portfolio.Web/Services/CvDocument.cs src/Portfolio.Web/Services/PortfolioContentService.cs tests/Portfolio.Web.Tests/Templates/CvDataTests.cs
git commit -m "feat: CvData carries the PDF style of the template's archetype"
```

---

### Task 5: `CvDocument` draws from the style

**Files:**
- Modify: `src/Portfolio.Web/Services/CvDocument.cs:37-174` (the `CvDocument` class; `CvData`, `CvHeadings` above it stay)
- Test: `tests/Portfolio.Web.Tests/Templates/CvOutputTests.cs`

**Interfaces:**
- Consumes: `CvData.Style`, `CvPdfStyle` members (`Header`, `Heading`, `Marker`, `Contacts`, `Size`, `SectionGap`), `PdfFonts.Body/Symbols`.
- Produces: `CvOutputTests.FullData(CvPdfStyle? style = null, string? accent = null)` (replaces the no-argument version from Task 2; used by Task 6 and 7).

- [ ] **Step 1: Write the failing tests**

In `CvOutputTests` replace `FullData()` from Task 2 with this version (same content, two optional parameters, two contacts):

```csharp
    internal static CvData FullData(CvPdfStyle? style = null, string? accent = null) => Data(accent: accent) with
    {
        Contacts = new[] { "casey@owner.example", "+44 20 7946 0000" },
        Experience = new List<Experience>
        {
            new() { Company = "Example Co", Title = "Lead", Start = "2020", End = "2024", Summary = "Ran the place.", Highlights = new List<string> { "Cut costs by 20% in a year" } },
        },
        Projects = new List<Project>
        {
            new() { Title = "Rota", Slug = "rota", Summary = "A rota.", Impact = new List<string> { "9 sites", "40% faster" } },
        },
        Style = style,
    };
```

Add these tests:

```csharp
    [Fact]
    public void ThePdf_WithNoStyle_IsThePdfOfTheShowcasePreset()
    {
        Assert.Equal(Pdf(FullData(CvPdfStyle.Showcase)), Pdf(FullData()));
    }

    [Fact]
    public void ThePdfs_OfTheFourArchetypes_AreAllDifferent_ForTheSameContent()
    {
        var pdfs = new[] { CvPdfStyle.Showcase, CvPdfStyle.Credentials, CvPdfStyle.Gallery, CvPdfStyle.Results }
            .Select(s => Pdf(FullData(s))).ToList();

        Assert.Equal(4, pdfs.Distinct().Count());
    }

    [Fact]
    public void EveryParameterOfTheStyle_ChangesThePdf()
    {
        var baseline = Pdf(FullData(CvPdfStyle.Showcase));
        var variants = new Dictionary<string, CvPdfStyle>
        {
            ["header"] = CvPdfStyle.Showcase with { Header = CvHeader.Banded },
            ["scale compact"] = CvPdfStyle.Showcase with { Scale = CvScale.Compact },
            ["scale airy"] = CvPdfStyle.Showcase with { Scale = CvScale.Airy },
            ["heading plain"] = CvPdfStyle.Showcase with { Heading = CvHeading.Plain },
            ["heading block"] = CvPdfStyle.Showcase with { Heading = CvHeading.Block },
            ["marker dot"] = CvPdfStyle.Showcase with { Marker = "•" },
            ["marker dash"] = CvPdfStyle.Showcase with { Marker = "–" },
            ["contacts stacked"] = CvPdfStyle.Showcase with { Contacts = CvContacts.Stacked },
        };

        foreach (var (name, style) in variants)
            Assert.NotEqual(baseline, Pdf(FullData(style))); // a parameter the renderer ignores would pass here as equal
    }

    [Fact]
    public void EveryPreset_StillFollowsTheSectionOrder_AndTheAccent()
    {
        foreach (var style in new[] { CvPdfStyle.Showcase, CvPdfStyle.Credentials, CvPdfStyle.Gallery, CvPdfStyle.Results })
        {
            var a = FullData(style, "#115e59") with { SectionOrder = new[] { "experience", "projects" } };
            var b = a with { SectionOrder = new[] { "projects", "experience" } };
            Assert.NotEqual(Pdf(a), Pdf(b));
            Assert.NotEqual(Pdf(a), Pdf(a with { Accent = "#92400e" }));
        }
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~CvOutputTests"`
Expected: `ThePdfs_OfTheFourArchetypes_AreAllDifferent_ForTheSameContent` and `EveryParameterOfTheStyle_ChangesThePdf` FAIL (the renderer ignores the style); the rest pass.

- [ ] **Step 3: Draw from the style**

Replace the whole `CvDocument` class (from the `/// <summary>Print-friendly CV rendered with QuestPDF` comment to the end of the file) with:

```csharp
/// <summary>Print-friendly CV rendered with QuestPDF (light background). The accent and the order of the sections come from <see cref="CvData"/>;
/// the header, type scale, heading treatment, impact marker and contacts layout from its <see cref="CvPdfStyle"/>.</summary>
public class CvDocument : IDocument
{
    private const string Ink = "#1A1A1A";
    private const string Muted = "#555555";

    private readonly CvData _d;
    private readonly CvHeadings _h;
    public CvDocument(CvData d)
    {
        _d = d;
        _h = d.Headings ?? CvHeadings.Default;
    }

    /// <summary>Print colour of this CV; the blue it always had when the data names none.</summary>
    private string Accent => _d.Accent ?? CvSections.DefaultAccent;

    /// <summary>The look of this CV; today's when the data names none.</summary>
    private CvPdfStyle St => _d.Style ?? CvPdfStyle.Showcase;

    public DocumentMetadata GetMetadata() => new() { Title = $"{_d.Name} — CV" };

    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(1.4f, Unit.Centimetre);
            page.DefaultTextStyle(x => x.FontSize(St.Size(10)).FontColor(Ink).FontFamily(PdfFonts.Body, PdfFonts.Symbols));

            page.Header().Element(Header);
            page.Content().Element(Body);
            var footer = (_d.Website ?? "").Replace("https://", "").Replace("http://", "").TrimEnd('/');
            if (!string.IsNullOrWhiteSpace(footer))
                page.Footer().PaddingTop(6).AlignCenter()
                    .Text(footer).FontSize(St.Size(8)).FontColor(Accent);
        });
    }

    private void Header(IContainer c) => c.Column(col =>
    {
        var banded = St.Header == CvHeader.Banded;
        if (banded) col.Item().Height(6).Background(Accent);
        col.Item().PaddingTop(banded ? 8 : 0).Text(_d.Name).FontSize(St.Size(22)).Bold().FontColor(Ink);
        col.Item().Text(_d.Title).FontSize(St.Size(11)).FontColor(Accent);
        if (_d.Contacts.Count > 0)
        {
            if (St.Contacts == CvContacts.Line)
                col.Item().PaddingTop(3).Text(string.Join("   ·   ", _d.Contacts)).FontSize(St.Size(9)).FontColor(Muted);
            else
                foreach (var contact in _d.Contacts)
                    col.Item().PaddingTop(1).Text(contact).FontSize(St.Size(9)).FontColor(Muted);
        }
        col.Item().PaddingTop(8).LineHorizontal(banded ? 2 : 1).LineColor(Accent);
    });

    private void Body(IContainer c) => c.PaddingTop(10).Column(col =>
    {
        col.Spacing(St.SectionGap);

        col.Item().Text(_d.Summary).FontSize(St.Size(10.5f)).FontColor(Muted);

        foreach (var key in _d.SectionOrder ?? CvSections.Default)
        {
            switch (key)
            {
                case SectionRegistry.Experience: ExperienceSection(col); break;
                case SectionRegistry.Skills: SkillsSection(col); break;
                case SectionRegistry.Projects: ProjectsSection(col); break;
                case SectionRegistry.Certifications: CertificationsSection(col); break;
            }
        }
    });

    private void ExperienceSection(ColumnDescriptor col)
    {
        if (_d.Experience.Count == 0) return;
        col.Item().Element(x => SectionTitle(x, _h.Experience));
        foreach (var r in _d.Experience)
        {
            col.Item().Column(e =>
            {
                e.Item().Row(row =>
                {
                    row.RelativeItem().Text(t =>
                    {
                        t.Span(r.Company).Bold();
                        t.Span($"  —  {r.Title}").FontColor(Muted);
                    });
                    row.ConstantItem(130).AlignRight()
                        .Text($"{r.Start} – {(r.Current ? "present" : r.End)}").FontSize(St.Size(9)).FontColor("#888");
                });
                if (!string.IsNullOrWhiteSpace(r.Summary))
                    e.Item().PaddingTop(1).Text(r.Summary).FontSize(St.Size(9.5f)).FontColor(Muted);
                foreach (var h in r.Highlights)
                    e.Item().Text($"{St.Marker}  {h}").FontSize(St.Size(9.5f)).FontColor(Muted);
            });
        }
    }

    private void SkillsSection(ColumnDescriptor col)
    {
        if (_d.SkillGroups.Count == 0) return;
        col.Item().Element(x => SectionTitle(x, _h.Skills));
        foreach (var g in _d.SkillGroups)
        {
            col.Item().Text(t =>
            {
                t.Span($"{g.Key}:  ").Bold().FontColor(Accent);
                t.Span(string.Join(", ", g.Select(s => s.Name))).FontSize(St.Size(9.5f));
            });
        }
    }

    private void ProjectsSection(ColumnDescriptor col)
    {
        if (_d.Projects.Count == 0) return;
        col.Item().Element(x => SectionTitle(x, _h.Projects));
        foreach (var p in _d.Projects)
        {
            col.Item().Column(pc =>
            {
                pc.Item().Text(p.Title).Bold();
                pc.Item().Text(p.Summary).FontSize(St.Size(9.5f)).FontColor(Muted);
                if (p.Impact.Count > 0)
                    pc.Item().Text($"{St.Marker}  {string.Join("   ·   ", p.Impact)}").FontSize(St.Size(9)).FontColor(Accent);
            });
        }
    }

    private void CertificationsSection(ColumnDescriptor col)
    {
        if (_d.Certifications.Count == 0) return;
        col.Item().Element(x => SectionTitle(x, _h.Certifications));
        foreach (var cert in _d.Certifications)
        {
            col.Item().Text(t =>
            {
                t.Span(cert.Name).FontSize(St.Size(9.5f));
                t.Span($"  —  {cert.Issuer} ({_h.StatusWord(cert.Status)})").FontSize(St.Size(9)).FontColor("#888");
            });
        }
    }

    /// <summary>The heading as the template wrote it, so the PDF and the HTML agree, drawn the way the preset says.</summary>
    private void SectionTitle(IContainer c, string title)
    {
        switch (St.Heading)
        {
            case CvHeading.Block:
                c.PaddingTop(6).Background(Accent).PaddingVertical(2).PaddingHorizontal(5)
                    .Text(title).FontSize(St.Size(11)).Bold().FontColor(Colors.White);
                break;
            case CvHeading.Plain:
                c.PaddingTop(8).Text(title).FontSize(St.Size(12)).Bold().FontColor(Accent);
                break;
            default:
                c.PaddingTop(6).BorderBottom(1).BorderColor("#DDDDDD").PaddingBottom(2)
                    .Text(title).FontSize(St.Size(11)).Bold().FontColor(Accent);
                break;
        }
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~CvOutputTests|FullyQualifiedName~CvPdfStyleTests|FullyQualifiedName~CvDataTests|FullyQualifiedName~PdfFontsTests"`
Expected: all pass, including the 6a tests (`ThePdf_FollowsTheSectionOrder`, `ThePdf_UsesTheAccentOfTheData`, `ThePdf_DrawsEachSectionKeyAsItsOwnSection`) unchanged. If the empty `Height(6).Background(Accent)` bar throws a layout error, draw it as a line instead (`col.Item().LineHorizontal(6).LineColor(Accent)`); do not add a text node to it, because ATS parsers would read that. Restore the stylesheet: `git checkout -- src/Portfolio.Web/wwwroot/css/app.css`

- [ ] **Step 5: Commit**

```bash
git add src/Portfolio.Web/Services/CvDocument.cs tests/Portfolio.Web.Tests/Templates/CvOutputTests.cs
git commit -m "feat: the CV PDF draws its header, headings, marker and spacing from the archetype's style"
```

---

### Task 6: Prove the PDF text reads in order (adds a test-only package)

> **Needs the owner's OK before starting:** this adds the package `PdfPig` 0.1.11 (Apache-2.0) to the test project only. It is already in the local NuGet cache. If the owner declines, skip this task: Tasks 1 to 5 and 7 stand without it, and the spec's text-extraction check is then covered only by the visual check in Task 7.

**Files:**
- Modify: `tests/Portfolio.Web.Tests/Portfolio.Web.Tests.csproj`
- Test: `tests/Portfolio.Web.Tests/Templates/CvOutputTests.cs`

- [ ] **Step 1: Add the package**

In `Portfolio.Web.Tests.csproj`, inside the `PackageReference` item group, add:

```xml
    <PackageReference Include="PdfPig" Version="0.1.11" />
```

- [ ] **Step 2: Write the test**

Add to `CvOutputTests`:

```csharp
    private static string TextOf(byte[] pdf)
    {
        using var doc = UglyToad.PdfPig.PdfDocument.Open(pdf);
        return string.Join("\n", doc.GetPages().Select(p => p.Text));
    }

    /// <summary>One template per archetype: showcase, credentials, gallery, results.</summary>
    [Theory]
    [InlineData("software")]
    [InlineData("healthcare")]
    [InlineData("design-ux")]
    [InlineData("finance-accounting")]
    public async Task TheServedPdfText_ListsTheTemplatesHeadingsInOrder(string key)
    {
        using var app = new AdminApp();
        await ApplyContentAsync(app, key);
        var cv = new TemplateCatalog(TemplatesDir).Get(key).Copy.Cv;

        var text = TextOf(await app.NewClient().GetByteArrayAsync("/cv.pdf"));

        // Each heading must be found at or after the previous one: the sections come out in the template's order, as real text.
        var from = 0;
        foreach (var section in CvManifestTests.Expected[key].Order)
        {
            var heading = HeadingOf(cv, section);
            var at = text.IndexOf(heading, from, StringComparison.Ordinal);
            Assert.True(at >= 0, $"{key}: '{heading}' not found in the PDF text after position {from}.");
            from = at + heading.Length;
        }
    }

    [Fact]
    public void ThePdfText_HoldsTheImpactMarkerAsText_ForEveryPreset()
    {
        foreach (var style in new[] { CvPdfStyle.Showcase, CvPdfStyle.Credentials, CvPdfStyle.Gallery, CvPdfStyle.Results })
            Assert.Contains($"{style.Marker}  9 sites", TextOf(new CvDocument(FullData(style)).GeneratePdf()).Replace('\u00A0', ' '));
    }
```

- [ ] **Step 3: Run the tests**

Run: `dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~TheServedPdfText|FullyQualifiedName~ThePdfText"`
Expected: pass. If PdfPig collapses the two spaces after the marker, change the second test's expected string to the marker followed by one space and `9 sites` and note it. If a heading is not found because PdfPig splits a word oddly, report the extracted text; do not weaken the order check. Restore the stylesheet: `git checkout -- src/Portfolio.Web/wwwroot/css/app.css`

- [ ] **Step 4: Commit**

```bash
git add tests/Portfolio.Web.Tests/Portfolio.Web.Tests.csproj tests/Portfolio.Web.Tests/Templates/CvOutputTests.cs
git commit -m "test: the served PDF's text lists the template's headings in order"
```

---

### Task 7: Look at the four layouts, update the docs, run the suite

**Files:**
- Create: `tests/Portfolio.Web.Tests/Templates/CvPdfPreviewTests.cs`
- Modify: `docs/templates-and-onboarding-plan.md` (the "Phase 6" section near the end, and the known-gap sentences that mention the PDF fonts)

- [ ] **Step 1: Add the opt-in preview**

Create `tests/Portfolio.Web.Tests/Templates/CvPdfPreviewTests.cs`:

```csharp
using Portfolio.Web.Services;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Xunit;

namespace Portfolio.Web.Tests.Templates;

/// <summary>A tool, not a check: set CV_PDF_PREVIEW_DIR to a folder and this writes one PNG per archetype preset so the layouts can be looked at.
/// With the variable unset it does nothing (and so passes without exercising anything).</summary>
public class CvPdfPreviewTests
{
    [Fact]
    public void WritesOnePngPerArchetype_WhenAskedTo()
    {
        var dir = Environment.GetEnvironmentVariable("CV_PDF_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(dir)) return;
        QuestPDF.Settings.License = LicenseType.Community;
        PdfFonts.Configure();
        Directory.CreateDirectory(dir);

        var presets = new (string Name, CvPdfStyle Style, string Accent)[]
        {
            ("showcase", CvPdfStyle.Showcase, "#1D4ED8"),
            ("credentials", CvPdfStyle.Credentials, "#115e59"),
            ("gallery", CvPdfStyle.Gallery, "#92320e"),
            ("results", CvPdfStyle.Results, "#15375c"),
        };
        foreach (var (name, style, accent) in presets)
        {
            var pages = new CvDocument(CvOutputTests.FullData(style, accent)).GenerateImages(new ImageGenerationSettings { ImageFormat = ImageFormat.Png, RasterDpi = 110 });
            File.WriteAllBytes(Path.Combine(dir, $"cv-{name}.png"), pages.First());
        }
    }
}
```

- [ ] **Step 2: Write the PNGs and look at them**

Run (PowerShell; the folder is the session scratchpad, so nothing lands in the repo):

```powershell
$env:CV_PDF_PREVIEW_DIR = "C:\Users\Hamza\AppData\Local\Temp\claude\004a69c27db82fd3\b5664bcf-784f-44dd-b6bc-ea9625583d75\scratchpad\cv-preview"
dotnet test tests/Portfolio.Web.Tests --filter "FullyQualifiedName~CvPdfPreviewTests"
Remove-Item Env:CV_PDF_PREVIEW_DIR
```

Open each of the four `cv-*.png` files with the Read tool. Check: the "▸" shows in the Showcase PNG (not a box or a gap); the Credentials and Results header bar is a solid accent bar above the name; the Credentials headings are white on an accent block with readable text; Gallery headings are accent text without a rule; the contacts of Credentials are on separate lines; nothing overlaps or clips at the page edges. If anything looks wrong, fix `CvDocument.cs` (add a failing test first when the cause is a parameter, not a taste choice), re-run and look again. Report what you saw for each of the four, including anything you did not look at.

- [ ] **Step 3: Update the plan document**

In `docs/templates-and-onboarding-plan.md`, replace the first bullet of "### Phase 6: CV output per template" (the one starting `- Done in Phase 6a:` and ending `and the PDF font gap.`) with:

```markdown
- Done in Phase 6a: `/cv` and `/cv.pdf` follow the template's section order, headings, status words and accent (see above).
- Done in Phase 6c: the PDF font gap is closed (Inter and a small symbol font ship under `Assets/Fonts`; QuestPDF reads no system fonts, so
  `/cv.pdf` and `/og.png` no longer fail on a host without Arial) and `/cv.pdf` has one preset per layout archetype (`CvPdfStyle`:
  header, type scale, heading treatment, impact marker, contacts). Spec: `docs/superpowers/specs/2026-11-29-pdf-fonts-and-layouts-design.md`.
  Software's PDF changed only by its font. Still open: `/og.png` taking the template's look.
```

Then add after the Phase 6a block (before `### Phase 6: CV output per template`) a short block:

```markdown
#### Phase 6c: PDF fonts and per-archetype CV layouts (done, pending independent review)

Spec: `docs/superpowers/specs/2026-11-29-pdf-fonts-and-layouts-design.md`. Plan: `docs/superpowers/plans/2026-11-29-pdf-fonts-and-layouts.md`.
Branch `feature/phase-6c-pdf-fonts-layouts`. Record here, before review: what was run (the exact test filters and totals, with the
`ImageProcessorTests` exclusion stated), what was looked at (the four preview PNGs) and what was not.
```

Fill the last sentence's placeholders with the real results from Steps 2 and 5 before committing (no placeholder text may be committed). Also search the file for the sentences "needs the glyph fonts", "Phase 4a known gap" and "cannot be produced on a host without the fonts" (about six places in earlier phases' notes) and append `(closed in Phase 6c)` to each; do not rewrite them.

- [ ] **Step 4: Build clean and run the suite**

Run: `dotnet build Portfolio.slnx -p:TailwindRequired=true 2>&1 | tail -5` (expect `0 Warning(s)`, `0 Error(s)`; if Tailwind cannot download, rerun without the flag and say so).
Run: `dotnet test Portfolio.slnx --filter "FullyQualifiedName!~ImageProcessorTests" --no-build`
Expected: all pass except possibly the two CRLF-only tests named in Global Constraints. Report the real totals and which tests failed, if any; a failure that is not one of those two is a real failure.
Then `git checkout -- src/Portfolio.Web/wwwroot/css/app.css` and `git status --short` (expect only the files this task changed).

- [ ] **Step 5: Commit**

```bash
git add tests/Portfolio.Web.Tests/Templates/CvPdfPreviewTests.cs docs/templates-and-onboarding-plan.md
git commit -m "docs: record Phase 6c and add the opt-in PDF preview"
```

- [ ] **Step 6: Final review**

Use the `quality-reviewer` agent on `git diff develop...HEAD` with the spec path and the Global Constraints, then the `qa-verifier` agent to re-run the build and tests. Fix real findings (test first), re-run, and report both verdicts verbatim. Do not push or open a PR.
