namespace Portfolio.Web.Services;

/// <summary>The one definition of a six-digit hex colour (<c>#rrggbb</c>), shared by the template validator, the template view and the share image.
/// Checked character by character on purpose: a regex ending in <c>$</c> also matches before a trailing newline, so <c>"#aabbcc\n"</c> would pass.</summary>
public static class HexColour
{
    /// <summary>True only for exactly seven characters: <c>#</c> then six ASCII hex digits. Nothing else is allowed, not even trailing whitespace.</summary>
    public static bool IsValid(string? value)
    {
        if (value is not { Length: 7 } || value[0] != '#') return false;
        for (var i = 1; i < 7; i++)
            if (!char.IsAsciiHexDigit(value[i])) return false;
        return true;
    }
}
