using Portfolio.Web.Configuration;

namespace Portfolio.Web.Services;

/// <summary>One stored field whose text has characters none of the bundled fonts can draw. <paramref name="Field"/> is worded for the owner (the template's
/// own name for the section); <paramref name="Fix"/> is the editor that changes it.</summary>
public sealed record UnsupportedText(string Field, CvCheckFix Fix, IReadOnlyList<string> Characters);

/// <summary>
/// The "Characters" rule of the owner's CV check. <c>/cv.pdf</c> and <c>/og.png</c> are drawn with the fonts under <c>Assets/Fonts</c> only, and a character
/// they lack prints as a box or a blank (QuestPDF is set not to fail on it, see <see cref="PdfFonts.Configure"/>), and a text reader such as an
/// applicant tracking system may get nothing for it (checked: PdfPig drops those characters, Poppler's pdftotext recovers them). This lists, field by field, what is affected, so the owner is told instead of finding out from the file.
/// It reads what those two outputs print: the profile basics, the headline on the share image, and the rows of the sections that are on the CV.
/// </summary>
public static class CvScriptCheck
{
    public const string Category = "Characters";

    private const string ProfileBasics = "/admin/profile";

    /// <summary>How many characters a row names per field before it says "and more".</summary>
    private const int ShownPerField = 6;

    public static IReadOnlyList<UnsupportedText> Find(CvData data, SiteOptions site, TemplateView template)
    {
        var found = new List<UnsupportedText>();
        var profile = new CvCheckFix("Profile basics", ProfileBasics);
        var hero = new CvCheckFix(new EditorView(template, ProfileParts.Hero).Heading, "/admin/profile/" + ProfileParts.Hero);

        void Scan(string field, CvCheckFix fix, params IEnumerable<string?>[] values)
        {
            var characters = PdfFonts.Undrawable(string.Join('\n', values.SelectMany(v => v).Where(v => !string.IsNullOrEmpty(v))));
            if (characters.Count > 0) found.Add(new UnsupportedText(field, fix, characters));
        }

        Scan("Full name", profile, [data.Name]);
        Scan("Role line", profile, [data.Title]);
        Scan("Summary", profile, [data.Summary]);
        Scan("Contact details", profile, data.Contacts);
        Scan(hero.Label, hero, [site.Hero.Headline, site.Hero.HeadlineAccent]);

        bool OnCv(string section) => data.SectionOrder is null || data.SectionOrder.Contains(section);
        (string Name, CvCheckFix Fix) Section(string key)
        {
            var view = new EditorView(template, key);
            return (view.SectionLabel, new CvCheckFix(view.SectionLabel, "/admin/content/" + key));
        }

        if (OnCv(SectionRegistry.Experience))
        {
            var (name, fix) = Section(SectionRegistry.Experience);
            Scan($"{name}: company", fix, data.Experience.Select(e => e.Company));
            Scan($"{name}: title", fix, data.Experience.Select(e => e.Title));
            Scan($"{name}: dates", fix, data.Experience.SelectMany(e => new[] { e.Start, e.Current ? null : e.End }));
            Scan($"{name}: summary", fix, data.Experience.Select(e => e.Summary));
            Scan($"{name}: highlights", fix, data.Experience.SelectMany(e => e.Highlights));
        }

        if (OnCv(SectionRegistry.Skills))
        {
            var (name, fix) = Section(SectionRegistry.Skills);
            Scan($"{name}: group", fix, data.SkillGroups.Select(g => g.Key));
            Scan($"{name}: name", fix, data.SkillGroups.SelectMany(g => g).Select(s => s.Name));
        }

        if (OnCv(SectionRegistry.Projects))
        {
            var (name, fix) = Section(SectionRegistry.Projects);
            Scan($"{name}: title", fix, data.Projects.Select(p => p.Title));
            Scan($"{name}: summary", fix, data.Projects.Select(p => p.Summary));
            Scan($"{name}: impact", fix, data.Projects.SelectMany(p => p.Impact));
        }

        if (OnCv(SectionRegistry.Certifications))
        {
            var (name, fix) = Section(SectionRegistry.Certifications);
            Scan($"{name}: name", fix, data.Certifications.Select(c => c.Name));
            Scan($"{name}: issuer", fix, data.Certifications.Select(c => c.Issuer));
        }

        return found;
    }

    /// <summary>The row for the check page, or null when every character can be drawn (the rule stays quiet and the page keeps its eight rows).</summary>
    public static CvCheckRow? Row(IReadOnlyList<UnsupportedText> found)
    {
        if (found.Count == 0) return null;

        var fields = string.Join("; ", found.Select(f =>
            $"{f.Field} ({string.Concat(f.Characters.Take(ShownPerField))}{(f.Characters.Count > ShownPerField ? "…" : "")})"));
        var message = $"{(found.Count == 1 ? "1 field has" : $"{found.Count} fields have")} characters the PDF and share-image fonts cannot draw: {fields}. "
            + "They print as boxes or blanks in /cv.pdf and /og.png, and some PDF text readers (an ATS may be one) cannot extract them. "
            + "The website itself shows them. Replace them with characters from a supported script (Latin, Greek, Cyrillic, common simplified Chinese, Japanese kana) or accept the gap.";
        return new CvCheckRow(Category, CvCheckStatus.Fail, message, found.Select(f => f.Fix).DistinctBy(f => f.Url).ToList());
    }
}
