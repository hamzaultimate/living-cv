using System.Text.Json.Serialization;
using Portfolio.Web.Configuration;

namespace Portfolio.Web.Services;

/// <summary>
/// A profession template loaded from <c>Templates/&lt;key&gt;/template.json</c>: the profession-specific section list,
/// copy, ordering and theme that shared pages and services read instead of hardcoding. Unknown properties in a manifest
/// are rejected (see <see cref="TemplateCatalog"/>), so a typo cannot silently do nothing.
/// </summary>
public class TemplateDefinition
{
    /// <summary>Lets editors validate the manifest against <c>Templates/template.schema.json</c>; not read by the app.</summary>
    [JsonPropertyName("$schema")]
    public string? Schema { get; set; }

    /// <summary>Lowercase kebab-case, equal to the folder name, immutable once released.</summary>
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Profession { get; set; } = "";
    public string Description { get; set; } = "";

    /// <summary>Layout archetype: one of <see cref="Archetypes.Implemented"/>.</summary>
    public string Archetype { get; set; } = Archetypes.Showcase;

    /// <summary>True for professions where published content can harm third parties (patients, clients); requires <see cref="Guidance"/>.</summary>
    public bool Sensitive { get; set; }

    /// <summary>A note shown to the owner when picking this template, e.g. never to publish patient-identifiable information.</summary>
    public string? Guidance { get; set; }

    public TemplateTheme Theme { get; set; } = new();

    /// <summary>Wording the onboarding wizard offers as a starting point for the owner's title and summary. Suggestions only: the owner edits them.</summary>
    public TemplateHeroSuggestions HeroSuggestions { get; set; } = new();

    /// <summary>Default order of the public navigation and sections. A section left out is not part of the template (hidden).</summary>
    public List<TemplateSection> Sections { get; set; } = new();

    /// <summary>Canonical ordering for skill groups (CV and Skills page); groups not listed sort last.</summary>
    public List<string> SkillGroups { get; set; } = new();

    public TemplateSeo Seo { get; set; } = new();

    public TemplateCopy Copy { get; set; } = new();

    /// <summary>Wording and field visibility for the admin content editors (experience, skills, projects, certifications, talks, testimonials, blog) and the profile's hero, metrics and about editors. Optional: whatever it
    /// leaves out uses the neutral wording in <see cref="EditorFields"/>.</summary>
    public TemplateEditor Editor { get; set; } = new();

    /// <summary>Optional sample content, a path relative to the template folder.</summary>
    public TemplateStarterRef? Starter { get; set; }
}

/// <summary>The closed list of layout archetypes.</summary>
public static class Archetypes
{
    public const string Showcase = "showcase";
    public const string Credentials = "credentials";
    public const string Gallery = "gallery";
    public const string Results = "results";

    /// <summary>Archetypes the plan names (showcase, gallery, results, credentials).</summary>
    public static readonly IReadOnlyList<string> Known = [Showcase, Gallery, Results, Credentials];

    /// <summary>Archetypes that have layout partials under <c>Pages/Shared/Layouts/&lt;archetype&gt;</c>. A manifest naming any other is skipped.</summary>
    public static readonly IReadOnlyList<string> Implemented = [Showcase, Gallery, Results, Credentials];

    /// <summary>Archetypes whose home page also lists the owner's skills (the credentials layout leads with them, the gallery and results layouts show them as a strip).</summary>
    public static bool ShowsSkillsOnHome(string archetype) => archetype is Credentials or Gallery || archetype == Results;

    /// <summary>Archetypes whose home page also shows the names of the clients the owner's work was for (the results layout's wordmark strip).</summary>
    public static bool ShowsClientsOnHome(string archetype) => archetype == Results;
}

public class TemplateTheme
{
    /// <summary>Value of the <c>data-template</c> attribute on the page, matching <c>[data-template="..."]</c> blocks in <c>Styles/themes</c>.
    /// Empty means the base look defined on <c>:root</c>, with no attribute.</summary>
    public string? Default { get; set; }

    /// <summary>Browser UI colour (meta theme-color). Empty keeps the base value.</summary>
    public string? ThemeColor { get; set; }

    /// <summary>The accent colours an owner may pick instead of the template's own. The allow-list for <c>SiteProfile.AccentColor</c>:
    /// a stored key that is not listed here is ignored. Empty means the template offers none.</summary>
    public List<TemplateAccent> Accents { get; set; } = new();
}

/// <summary>An alternative accent colour for a template, with a tone for each colour mode so text on it keeps its contrast.
/// Applied as the <c>--c-accent</c> and <c>--c-accent-strong</c> variables only (see <see cref="TemplateView.AccentStyle"/>).</summary>
public class TemplateAccent
{
    /// <summary>Lowercase kebab-case identifier, stored on the profile.</summary>
    public string Key { get; set; } = "";

    /// <summary>Plain-text name shown to the owner.</summary>
    public string Label { get; set; } = "";

    public TemplateAccentTone Dark { get; set; } = new();
    public TemplateAccentTone Light { get; set; } = new();
}

/// <summary>The accent and its stronger (hover) shade for one colour mode, as #rrggbb.</summary>
public class TemplateAccentTone
{
    public string Accent { get; set; } = "";
    public string Strong { get; set; } = "";
}

/// <summary>Starting wording for the wizard's Basics step. Plain text; the summary may use {title}.</summary>
public class TemplateHeroSuggestions
{
    /// <summary>A typical professional title for this profession, e.g. "Registered Nurse".</summary>
    public string Title { get; set; } = "";

    /// <summary>A short summary the owner can keep or rewrite. Must not describe a real person.</summary>
    public string Summary { get; set; } = "";
}

/// <summary>One entry of the template's section list. Order is the default navigation and home order.</summary>
public class TemplateSection
{
    /// <summary>One of <see cref="SectionRegistry.Keys"/>.</summary>
    public string Key { get; set; } = "";

    /// <summary>Navigation label (and the word used in "back to ..." links).</summary>
    public string Label { get; set; } = "";

    /// <summary>Shorter label for the desktop navigation; defaults to <see cref="Label"/>.</summary>
    public string? ShortLabel { get; set; }

    /// <summary>What one entry is called, e.g. "Case study" or "Initiative".</summary>
    public string? ItemLabel { get; set; }

    public bool Enabled { get; set; } = true;

    /// <summary>True for a section the owner cannot switch off on the sections page (the page would be pointless without it). Nothing in the engine needs any
    /// particular section, so shipped templates leave this off; a template that wants one always shown says so here.</summary>
    public bool Required { get; set; }
}

/// <summary>SEO copy patterns. Placeholders: {name}, {title}, {summary}.</summary>
public class TemplateSeo
{
    /// <summary>Home page title (the full literal title, not suffixed).</summary>
    public string Title { get; set; } = "{name} — {title}";
    public string Description { get; set; } = "{summary}";
    public string AboutDescription { get; set; } = "{summary}";

    /// <summary>When true the home page lists the enabled certifications as credentials in its schema.org Person markup.</summary>
    public bool CredentialsJsonLd { get; set; }

    public static string Apply(string pattern, SiteOptions site) =>
        pattern
            .Replace("{name}", site.OwnerName)
            .Replace("{title}", site.JobTitle)
            .Replace("{summary}", site.Summary);

    /// <summary>Longest meta description search engines show before cutting it themselves.</summary>
    public const int MaxDescriptionLength = 160;

    /// <summary><see cref="Apply"/> for a meta description: a long name or title can push the expanded pattern past
    /// <see cref="MaxDescriptionLength"/>, so it is cut at a word boundary (when there is a space in its second half, else at the length limit) and ends with an ellipsis.</summary>
    public static string ApplyDescription(string pattern, SiteOptions site)
    {
        var text = Apply(pattern, site).Trim();
        if (text.Length <= MaxDescriptionLength) return text;
        var cut = text[..(MaxDescriptionLength - 1)];
        var space = cut.LastIndexOf(' ');
        if (space > MaxDescriptionLength / 2) cut = cut[..space];
        else if (char.IsHighSurrogate(cut[^1])) cut = cut[..^1]; // never split a surrogate pair (an emoji)
        return cut.TrimEnd(' ', ',', ';', ':', '-', '—', '.') + "…";
    }
}

/// <summary>How the admin editors talk about the template's content: what one entry is called, each field's label and hint, and which optional
/// fields the template does not use. A hidden field is only left off the form: a value already stored in it is never changed or removed.</summary>
public class TemplateEditor
{
    public TemplateEditorSection Experience { get; set; } = new();
    public TemplateEditorSection Skills { get; set; } = new();
    public TemplateEditorSection Projects { get; set; } = new();
    public TemplateEditorSection Certifications { get; set; } = new();
    public TemplateEditorSection Talks { get; set; } = new();
    public TemplateEditorSection Testimonials { get; set; } = new();
    public TemplateEditorSection Blog { get; set; } = new();

    /// <summary>The profile's own blocks (<see cref="ProfileParts"/>): the home page introduction, the headline metrics and the About page.</summary>
    public TemplateEditorSection Hero { get; set; } = new();
    public TemplateEditorSection Metrics { get; set; } = new();
    public TemplateEditorSection About { get; set; } = new();

    /// <summary>The sections page: wording for the list of sections, and which of its optional fields a template leaves out.</summary>
    public TemplateEditorSection Sections { get; set; } = new();

    /// <summary>The export and import page: its wording (every field only carries words).</summary>
    public TemplateEditorSection Transfer { get; set; } = new();

    /// <summary>The editor settings for a section key (<see cref="SectionRegistry"/>), or null for a section that has no editor.</summary>
    public TemplateEditorSection? For(string section) => section switch
    {
        SectionRegistry.Experience => Experience,
        SectionRegistry.Skills => Skills,
        SectionRegistry.Projects => Projects,
        SectionRegistry.Certifications => Certifications,
        SectionRegistry.Talks => Talks,
        SectionRegistry.Testimonials => Testimonials,
        SectionRegistry.Blog => Blog,
        ProfileParts.Hero => Hero,
        ProfileParts.Metrics => Metrics,
        ProfileParts.About => About,
        ProfileParts.Sections => Sections,
        ProfileParts.Transfer => Transfer,
        _ => null,
    };
}

public class TemplateEditorSection
{
    /// <summary>What one entry is called in the editor ("Role", "Clinical skill"). Projects use the section's own itemLabel when this is empty.</summary>
    public string? ItemLabel { get; set; }

    /// <summary>Overrides by field key (see <see cref="EditorFields"/> for the keys of each section).</summary>
    public Dictionary<string, TemplateEditorField> Fields { get; set; } = new();
}

public class TemplateEditorField
{
    /// <summary>Replaces the field's label.</summary>
    public string? Label { get; set; }

    /// <summary>Replaces the short help text under the field.</summary>
    public string? Hint { get; set; }

    /// <summary>True to leave the field off the form. Not allowed for the fields an entry cannot exist without.</summary>
    public bool Hidden { get; set; }
}

/// <summary>Where a template's sample content comes from: its own <see cref="File"/> in the template folder, or
/// <see cref="SeedSource"/> for the app's built-in demo persona (the seed files), so it is not copied into a second file.</summary>
public class TemplateStarterRef
{
    public const string SeedSource = "seed";

    /// <summary>Sample content file in the template folder. Exclusive with <see cref="Source"/>.</summary>
    public string? File { get; set; }

    /// <summary>Only "seed": use the demo persona in <c>Portfolio.Data/Seed</c>. Exclusive with <see cref="File"/>.</summary>
    public string? Source { get; set; }

    public bool IsSeed() => string.Equals(Source, SeedSource, StringComparison.Ordinal);
}

/// <summary>Marks a copy string that may be left empty in a manifest.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OptionalCopyAttribute : Attribute;

/// <summary>
/// Every piece of profession-specific wording the shared pages show. There are no defaults on purpose: a template that
/// forgets a string fails validation instead of silently showing another profession's words. Strings are plain text;
/// the pages escape them (see <see cref="TemplateView.Text"/>). Description patterns accept {name}, {title}, {summary}.
/// </summary>
public class TemplateCopy
{
    public LayoutCopy Layout { get; set; } = new();
    public AboutCopy About { get; set; } = new();
    public HomeCopy Home { get; set; } = new();
    public ProjectsCopy Projects { get; set; } = new();
    public ExperienceCopy Experience { get; set; } = new();
    public SkillsCopy Skills { get; set; } = new();
    public CertificationsCopy Certifications { get; set; } = new();
    public BlogCopy Blog { get; set; } = new();
    public TalksCopy Talks { get; set; } = new();
    public ContactCopy Contact { get; set; } = new();
    public CvCopy Cv { get; set; } = new();
}

public class LayoutCopy
{
    /// <summary>Small print in the footer; empty hides it.</summary>
    [OptionalCopy] public string FooterNote { get; set; } = "";
}

public class AboutCopy
{
    /// <summary>Shown on /about while the About text, cards and notes are all empty; empty shows nothing.</summary>
    [OptionalCopy] public string Empty { get; set; } = "";
}

public class HomeCopy
{
    public string WorkEyebrow { get; set; } = "";
    public string WorkHeading { get; set; } = "";
    public string WorkEmptyTitle { get; set; } = "";
    public string WorkEmptyBody { get; set; } = "";
    public string TestimonialsEyebrow { get; set; } = "";
    public string TestimonialsHeading { get; set; } = "";
    public string ContactHeading { get; set; } = "";
    public string ExperienceEyebrow { get; set; } = "";
    public string ExperienceHeading { get; set; } = "";
    public string CredentialsEyebrow { get; set; } = "";
    public string CredentialsHeading { get; set; } = "";
    public string SkillsHeading { get; set; } = "";

    /// <summary>Optional wording of the gallery home page's button to the work grid; <c>{work}</c> is the work section's label. Empty uses "View {work}".</summary>
    [OptionalCopy] public string ViewWork { get; set; } = "";

    /// <summary>Optional wording of the gallery home page's link to the full work page; <c>{work}</c> is the work section's label. Empty uses "All {work} →".</summary>
    [OptionalCopy] public string AllWork { get; set; } = "";

    /// <summary>Optional wording of the hero's CV button (showcase, credentials, gallery and results). Empty uses "Download CV".</summary>
    [OptionalCopy] public string DownloadCv { get; set; } = "";

    /// <summary>Optional wording of the hero's LinkedIn button (showcase, credentials, gallery and results). Empty uses "LinkedIn".</summary>
    [OptionalCopy] public string LinkedIn { get; set; } = "";

    /// <summary>Optional wording of the showcase hero's GitHub button (the only hero that has one). Empty uses "GitHub".</summary>
    [OptionalCopy] public string GitHub { get; set; } = "";

    /// <summary>Optional heading of the results home page's strip of client names. Empty uses "Worked with".</summary>
    [OptionalCopy] public string ClientsHeading { get; set; } = "";

    public string DownloadCvText() => string.IsNullOrWhiteSpace(DownloadCv) ? "Download CV" : DownloadCv;
    public string LinkedInText() => string.IsNullOrWhiteSpace(LinkedIn) ? "LinkedIn" : LinkedIn;
    public string GitHubText() => string.IsNullOrWhiteSpace(GitHub) ? "GitHub" : GitHub;
    public string ClientsHeadingText() => string.IsNullOrWhiteSpace(ClientsHeading) ? "Worked with" : ClientsHeading;

    public string ViewWorkFor(string work) => CopyText.Fill(ViewWork, "View {work}", work, null);
    public string AllWorkFor(string work) => CopyText.Fill(AllWork, "All {work} →", work, null);
}

/// <summary>Fills the optional wording patterns of the gallery and results layouts: <c>{work}</c> is the work section's label and <c>{item}</c> what one entry is called, in lower case.</summary>
public static class CopyText
{
    private static readonly System.Text.RegularExpressions.Regex Token = new(@"\{(work|item)\}", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>One pass over the pattern, so a label that itself contains "{item}" or "{work}" is printed as written and never filled again.</summary>
    public static string Fill(string? pattern, string fallback, string? work, string? item) =>
        Token.Replace(string.IsNullOrWhiteSpace(pattern) ? fallback : pattern,
            m => m.Groups[1].Value == "work" ? work ?? "" : (item ?? "").ToLowerInvariant());

    /// <summary>The tokens each optional wording key may use (none for a key not listed). The validator refuses any other {...} so a token is never silently dropped.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> AllowedTokens = new Dictionary<string, string[]>
    {
        ["copy.home.viewWork"] = ["{work}"],
        ["copy.home.allWork"] = ["{work}"],
        ["copy.projects.nextItem"] = ["{item}"],
        ["copy.projects.readItem"] = ["{item}"],
        ["copy.projects.watchVideo"] = [],
        ["copy.home.downloadCv"] = [],
        ["copy.home.linkedIn"] = [],
        ["copy.home.gitHub"] = [],
        ["copy.contact.downloadCv"] = [],
        ["copy.home.clientsHeading"] = [],
        ["copy.projects.filterAll"] = [],
    };
}

public class ProjectsCopy
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Eyebrow { get; set; } = "";
    public string Heading { get; set; } = "";
    public string Lead { get; set; } = "";
    public string EmptyTitle { get; set; } = "";
    public string EmptyBody { get; set; } = "";
    public string FilterLabel { get; set; } = "";
    public string FeaturedBadge { get; set; } = "";
    public string ProblemHeading { get; set; } = "";
    public string ApproachHeading { get; set; } = "";
    public string NoWriteup { get; set; } = "";
    public string StackHeading { get; set; } = "";
    public string LinksHeading { get; set; } = "";
    public string ProofHeading { get; set; } = "";
    public string ScreenshotsHeading { get; set; } = "";

    /// <summary>Alt text of a project image that has no caption of its own; <c>{title}</c> is the project title.</summary>
    public string ImageAlt { get; set; } = "";

    /// <summary>Accessible name of the image gallery on a project page.</summary>
    public string GalleryLabel { get; set; } = "";

    /// <summary>Accessible name of the button that opens an image full size; a caption is appended after a colon.</summary>
    public string OpenImageLabel { get; set; } = "";

    /// <summary>Optional wording of the "next" link on a gallery case-study page (also its navigation's name); <c>{item}</c> is what one entry is called. Empty uses "Next {item}".</summary>
    [OptionalCopy] public string NextItem { get; set; } = "";

    /// <summary>Optional wording of the cue on a gallery work card; <c>{item}</c> is what one entry is called. Empty uses "Read {item} →".</summary>
    [OptionalCopy] public string ReadItem { get; set; } = "";

    /// <summary>Optional label of a link to a video file on a gallery page, used when the video has no caption. Empty uses "Watch the video ↗".</summary>
    [OptionalCopy] public string WatchVideo { get; set; } = "";

    /// <summary>Optional label of the "show everything" chip of the work page's category filter (every layout). Empty uses "All".</summary>
    [OptionalCopy] public string FilterAll { get; set; } = "";

    public string FilterAllText() => string.IsNullOrWhiteSpace(FilterAll) ? "All" : FilterAll;
    public string NextItemFor(string item) => CopyText.Fill(NextItem, "Next {item}", null, item);
    public string ReadItemFor(string item) => CopyText.Fill(ReadItem, "Read {item} →", null, item);
    public string WatchVideoText() => string.IsNullOrWhiteSpace(WatchVideo) ? "Watch the video ↗" : WatchVideo;

    /// <summary><see cref="ImageAlt"/> for one project.</summary>
    public string AltFor(string title) => ImageAlt.Replace("{title}", title);
}

public class ExperienceCopy
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Eyebrow { get; set; } = "";
    public string Heading { get; set; } = "";
    public string Lead { get; set; } = "";
    public string Empty { get; set; } = "";
}

public class SkillsCopy
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Eyebrow { get; set; } = "";
    public string Heading { get; set; } = "";
    public string Lead { get; set; } = "";
    public string Empty { get; set; } = "";
}

public class CertificationsCopy
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Eyebrow { get; set; } = "";
    public string Heading { get; set; } = "";
    public string Lead { get; set; } = "";
    public string EmptyTitle { get; set; } = "";
    public string EmptyBody { get; set; } = "";
    public string FilterLabel { get; set; } = "";
    public string StatusEarned { get; set; } = "";
    public string StatusInProgress { get; set; } = "";
    public string StatusPlanned { get; set; } = "";
    public string ViewCertificate { get; set; } = "";
    public string ViewCredential { get; set; } = "";
}

public class BlogCopy
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Eyebrow { get; set; } = "";
    public string Heading { get; set; } = "";
    public string Lead { get; set; } = "";
    public string Empty { get; set; } = "";
}

public class TalksCopy
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Eyebrow { get; set; } = "";
    public string Heading { get; set; } = "";
    public string Empty { get; set; } = "";
    public string Watch { get; set; } = "";
}

public class ContactCopy
{
    public string Description { get; set; } = "";
    public string Heading { get; set; } = "";
    public string Lead { get; set; } = "";

    /// <summary>Optional wording of the contact page's PDF download button. Empty uses "Download CV".</summary>
    [OptionalCopy] public string DownloadCv { get; set; } = "";

    public string DownloadCvText() => string.IsNullOrWhiteSpace(DownloadCv) ? "Download CV" : DownloadCv;
}

public class CvCopy
{
    public string Description { get; set; } = "";
    public string ExperienceHeading { get; set; } = "";
    public string SkillsHeading { get; set; } = "";
    public string ProjectsHeading { get; set; } = "";
    public string CertificationsHeading { get; set; } = "";

    /// <summary>Optional. The CV sections after the summary, in print order: a subset of <see cref="CvSections.Default"/>, no repeats. Absent uses that default order.</summary>
    public List<string>? Order { get; set; }

    /// <summary>Optional print colour as #rrggbb, at least 4.5:1 on white (a manifest test checks it). Absent uses <see cref="CvSections.DefaultAccent"/>.
    /// An accent the owner picked takes precedence (see <see cref="TemplateView.CvAccent"/>).</summary>
    [OptionalCopy] public string Accent { get; set; } = "";

    public IReadOnlyList<string> OrderList() => Order is null ? CvSections.Default : Order;
    public string AccentText() => string.IsNullOrWhiteSpace(Accent) ? CvSections.DefaultAccent : Accent;
}
