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
