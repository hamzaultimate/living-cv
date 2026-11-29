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
