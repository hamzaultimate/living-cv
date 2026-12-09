namespace Portfolio.Web.Services;

public enum CvCheckStatus { Pass, Fail, NotApplicable }

/// <summary>
/// A place the owner can go to act on a row. The label is the template's own name for the page; the link reads "Edit ..." unless
/// <paramref name="Text"/> says otherwise.
/// </summary>
public sealed record CvCheckFix(string Label, string Url, string? Text = null)
{
    public string LinkText => Text ?? "Edit " + Label.ToLowerInvariant();
}

public sealed record CvCheckRow(string Category, CvCheckStatus Status, string Message, IReadOnlyList<CvCheckFix> Fixes);

public sealed record CvCheckResult(int Score, int PointsEarned, int PointsAvailable, IReadOnlyList<CvCheckRow> Rows, bool CouldNotRead = false)
{
    /// <summary>The result when the content could not be read: no rows and no score, because a score of an empty CV would be wrong, not low.</summary>
    public static CvCheckResult Unavailable { get; } = new(0, 0, 0, [], CouldNotRead: true);

    /// <summary>How many checks fail (a not-applicable check is not one of them).</summary>
    public int ToFix => Rows.Count(r => r.Status == CvCheckStatus.Fail);
}

/// <summary>
/// The owner's CV check: the rule score of the CV as it is now, computed from the database each time and never stored. The CV is built by
/// <see cref="PortfolioContentService.BuildCvDataAsync"/>, the same call the CV page and the PDF use, for the saved template (an owner's
/// <c>?preview=</c> does not apply here), so the check describes exactly what <c>/cv</c> shows.
/// </summary>
public sealed class CvCheckService
{
    private const string ProfileBasics = "/admin/profile";
    private const string SectionsPage = "/admin/sections";

    /// <summary>The content sections a failing rule reads, so the page can send the owner to the editors that fix it.</summary>
    private static readonly IReadOnlyDictionary<string, string[]> FixSections = new Dictionary<string, string[]>
    {
        ["Experience"] = [SectionRegistry.Experience],
        ["Dates"] = [SectionRegistry.Experience],
        ["Impact"] = [SectionRegistry.Experience, SectionRegistry.Projects],
        ["Length"] = [SectionRegistry.Experience, SectionRegistry.Projects],
        ["Skills"] = [SectionRegistry.Skills],
        ["Bonus"] = [SectionRegistry.Certifications, SectionRegistry.Projects],
    };

    private readonly PortfolioContentService _content;
    private readonly ISiteProfileProvider _profile;
    private readonly TemplateResolver _templates;

    public CvCheckService(PortfolioContentService content, ISiteProfileProvider profile, TemplateResolver templates)
    {
        _content = content;
        _profile = profile;
        _templates = templates;
    }

    public async Task<CvCheckResult> CheckAsync()
    {
        var site = await _profile.GetAsync();
        var template = _templates.Resolve(site);
        var data = await _content.BuildCvDataAsync(site, template);
        // A failed query returns an empty list, which would score as an empty CV. Say so instead of showing a low score.
        if (_content.HadFallback) return CvCheckResult.Unavailable;
        return Build(CvAtsRuleScorer.Score(data, CvSectionWords.From(template)), template);
    }

    /// <summary>
    /// Rows for a report (build it with <see cref="CvSectionWords"/> to have the messages use the template's section names). A failing row links to the editors that fix it (only for a section the template has on); a not-applicable row
    /// ("Not on your CV") points to the Sections page, where the section can be switched back on; a passing row has no link.
    /// </summary>
    public static CvCheckResult Build(CvAtsRuleReport report, TemplateView template)
    {
        var rows = report.Findings.Select(f =>
        {
            var status = !f.Applicable ? CvCheckStatus.NotApplicable : f.Passed ? CvCheckStatus.Pass : CvCheckStatus.Fail;
            var fixes = status switch
            {
                CvCheckStatus.Fail => FixesFor(f.Category, template),
                CvCheckStatus.NotApplicable => [SectionsFix(template)],
                _ => (IReadOnlyList<CvCheckFix>)[],
            };
            return new CvCheckRow(f.Category, status, f.Message, fixes);
        }).ToList();
        return new CvCheckResult(report.Score, report.PointsEarned, report.PointsAvailable, rows);
    }

    private static CvCheckFix SectionsFix(TemplateView template)
    {
        var label = new EditorView(template, ProfileParts.Sections).Heading;
        return new CvCheckFix(label, SectionsPage, "Open " + label.ToLowerInvariant());
    }

    private static IReadOnlyList<CvCheckFix> FixesFor(string category, TemplateView template)
    {
        if (!FixSections.TryGetValue(category, out var sections)) return [new CvCheckFix("Profile basics", ProfileBasics)];

        return sections
            .Select(s => new EditorView(template, s))
            .Where(v => v.SectionEnabled)
            .Select(v => new CvCheckFix(v.SectionLabel, "/admin/content/" + v.Section))
            .ToList();
    }
}
