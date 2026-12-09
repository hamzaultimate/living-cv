using System.Text.RegularExpressions;
using Portfolio.Data.Entities;

namespace Portfolio.Web.Services;

/// <summary>One rule's outcome. <paramref name="Applicable"/> is false for a rule that depends on a section the CV does not show; such a finding earns and costs nothing.</summary>
public record CvAtsFinding(string Category, bool Passed, string Message, bool Applicable = true);

/// <summary><paramref name="Score"/> is <paramref name="PointsEarned"/> over <paramref name="PointsAvailable"/> (the weights of the applicable rules), as a whole number out of 100.</summary>
public record CvAtsRuleReport(int Score, IReadOnlyList<CvAtsFinding> Findings, int PointsEarned, int PointsAvailable);

/// <summary>
/// A template's names for the four sections the rules read ("teaching experience", "curriculum &amp; initiatives"), in lower case, so a rule's message can speak in the owner's words.
/// The rules and their scores do not depend on it: only the sentences do. Without it (<see langword="null"/>) the messages keep their neutral wording.
/// </summary>
public sealed record CvSectionWords(string Experience, string Skills, string Projects, string Certifications)
{
    public static CvSectionWords From(TemplateView template) => new(
        Lower(template, SectionRegistry.Experience), Lower(template, SectionRegistry.Skills), Lower(template, SectionRegistry.Projects), Lower(template, SectionRegistry.Certifications));

    private static string Lower(TemplateView template, string key) => template.Section(key).Label.Trim().ToLowerInvariant();
}

public static partial class CvAtsRuleScorer
{
    /// <summary>
    /// Scores <paramref name="data"/> with eight weighted rules. A rule that depends on a section absent from <see cref="CvData.SectionOrder"/> (the CV's order
    /// minus the sections switched off) is not applicable and is left out of the total; a section that is on but empty still counts and fails. With no
    /// <see cref="CvData.SectionOrder"/> every rule applies. Rows of a section that is not on the CV are not scored either.
    /// </summary>
    public static CvAtsRuleReport Score(CvData data, CvSectionWords? words = null)
    {
        bool OnCv(string section) => data.SectionOrder is null || data.SectionOrder.Contains(section);
        var onExperience = OnCv(SectionRegistry.Experience);
        var onSkills = OnCv(SectionRegistry.Skills);
        var onProjects = OnCv(SectionRegistry.Projects);
        var onCertifications = OnCv(SectionRegistry.Certifications);

        var experience = onExperience ? data.Experience : Array.Empty<Experience>();
        var skillGroups = onSkills ? data.SkillGroups : Array.Empty<IGrouping<string, Skill>>();
        var projects = onProjects ? data.Projects : Array.Empty<Project>();
        var certifications = onCertifications ? data.Certifications : Array.Empty<Certification>();

        // The sections whose lines a rule reads, in the template's words; the neutral wording when none are given.
        string Names(params (bool On, string? Word)[] parts) => string.Join(" and ", parts.Where(p => p.On && p.Word is not null).Select(p => p.Word!));
        var lineNames = words is null ? "" : Names((onExperience, words.Experience), (onProjects, words.Projects));
        var impactSubject = lineNames.Length == 0 ? "highlight/impact lines" : $"the lines under {lineNames}";
        var bonusNames = words is null ? "" : Names((onCertifications, words.Certifications), (onProjects, words.Projects));

        var findings = new List<CvAtsFinding>();
        var earned = 0;
        var available = 0;

        void Rule(string category, int points, bool applicable, bool passed, string message)
        {
            if (!applicable)
            {
                findings.Add(new CvAtsFinding(category, false, message, Applicable: false));
                return;
            }

            available += points;
            if (passed) earned += points;
            findings.Add(new CvAtsFinding(category, passed, message));
        }

        // 1. Contact info — 15 pts
        var hasEmail = data.Contacts.Any(c => c.Contains('@'));
        var contactPassed = hasEmail && data.Contacts.Count >= 2;
        Rule("Contact", 15, true, contactPassed, contactPassed
            ? "Email plus at least one other contact method present."
            : "Missing email or a second contact method (phone/LinkedIn/GitHub).");

        // 2. Summary — 10 pts
        var summaryLength = data.Summary.Length;
        var summaryPassed = summaryLength is >= 40 and <= 500;
        Rule("Summary", 10, true, summaryPassed, summaryPassed
            ? $"Summary is {summaryLength} characters."
            : $"Summary is {summaryLength} characters (expected 40-500).");

        // 3. Experience entries complete — 15 pts
        var allComplete = experience.Count > 0 && experience.All(e =>
            !string.IsNullOrWhiteSpace(e.Company) && !string.IsNullOrWhiteSpace(e.Title) && !string.IsNullOrWhiteSpace(e.Start));
        Rule("Experience", 15, onExperience, allComplete, !onExperience
            ? NotApplicable(words is null ? "the experience section is not on your CV" : $"the {words.Experience} section is not on your CV")
            : allComplete
                ? (words is null ? $"{experience.Count} experience entries, all with Company/Title/Start." : $"{experience.Count} entries under {words.Experience}, all with Company/Title/Start.")
                : (words is null ? "At least one experience entry is missing Company, Title, or Start." : $"At least one entry under {words.Experience} is missing Company, Title, or Start."));

        // 4. Quantified impact — 20 pts
        var impactLines = experience.SelectMany(e => e.Highlights)
            .Concat(projects.SelectMany(p => p.Impact))
            .ToList();
        var quantifiedRatio = impactLines.Count == 0
            ? 0d
            : (double)impactLines.Count(QuantifiedRegex().IsMatch) / impactLines.Count;
        var impactPassed = impactLines.Count > 0 && quantifiedRatio >= 0.5;
        var impactApplicable = onExperience || onProjects;
        Rule("Impact", 20, impactApplicable, impactPassed, !impactApplicable
            ? NotApplicable(words is null ? "neither experience nor projects is on your CV" : $"neither {words.Experience} nor {words.Projects} is on your CV")
            : impactPassed
                ? $"{quantifiedRatio:P0} of {impactSubject} are quantified."
                : $"Only {quantifiedRatio:P0} of {impactSubject} are quantified (target 50%+).");

        // 5. Line length — 10 pts
        var longLines = experience.SelectMany(e => e.Highlights)
            .Concat(projects.Select(p => p.Summary))
            .Concat(projects.SelectMany(p => p.Impact))
            .Count(line => line.Length > 220);
        Rule("Length", 10, true, longLines == 0, longLines == 0
            ? (lineNames.Length == 0 ? "No highlight, summary, or impact line exceeds 220 characters." : $"No line under {lineNames} exceeds 220 characters.")
            : (lineNames.Length == 0 ? $"{longLines} line(s) exceed 220 characters." : $"{longLines} line(s) under {lineNames} exceed 220 characters."));

        // 6. Skills grouped — 10 pts
        var hasSkills = skillGroups.Count > 0 && skillGroups.All(g => g.Any());
        Rule("Skills", 10, onSkills, hasSkills, !onSkills
            ? NotApplicable(words is null ? "the skills section is not on your CV" : $"the {words.Skills} section is not on your CV")
            : hasSkills
                ? (words is null ? $"{skillGroups.Count} skill groups, none empty." : $"{skillGroups.Count} groups under {words.Skills}, none empty.")
                : (words is null ? "No skills, or a skill group has no entries." : $"Nothing under {words.Skills}, or a group has no entries."));

        // 7. Consistent date format — 10 pts
        var dateValues = experience.Select(e => e.Start)
            .Concat(experience.Where(e => !e.Current).Select(e => e.End).OfType<string>())
            .ToList();
        var formats = dateValues.Select(ClassifyDateFormat).Distinct().ToList();
        var datesPassed = dateValues.Count > 0 && formats.Count == 1 && formats[0] != "Other";
        Rule("Dates", 10, onExperience, datesPassed, !onExperience
            ? NotApplicable(words is null ? "the experience section is not on your CV" : $"the {words.Experience} section is not on your CV")
            : datesPassed
                ? (words is null ? $"All experience dates use a consistent '{formats[0]}' format." : $"All dates under {words.Experience} use a consistent '{formats[0]}' format.")
                : (words is null ? "Experience dates are missing or use inconsistent formats." : $"Dates under {words.Experience} are missing or use inconsistent formats."));

        // 8. Certs/projects bonus — 10 pts
        var bonusPassed = certifications.Count > 0 || projects.Count > 0;
        var bonusApplicable = onCertifications || onProjects;
        Rule("Bonus", 10, bonusApplicable, bonusPassed, !bonusApplicable
            ? NotApplicable(words is null ? "neither certifications nor projects is on your CV" : $"neither {words.Certifications} nor {words.Projects} is on your CV")
            : bonusPassed
                ? (words is null ? "Certifications and/or projects present." : $"Something under {bonusNames.Replace(" and ", " and/or ")} is present.")
                : (words is null ? "No certifications or featured projects on your CV." : $"No {string.Join(" or ", new[] { onCertifications ? words.Certifications : null, onProjects ? $"featured {words.Projects}" : null }.OfType<string>())} on your CV."));

        // Contact and Summary always apply, so `available` is never zero.
        var score = (int)Math.Round(100d * earned / available, MidpointRounding.AwayFromZero);
        return new CvAtsRuleReport(score, findings, earned, available);
    }

    private static string NotApplicable(string reason) => $"Not applicable: {reason}.";

    private static string ClassifyDateFormat(string value)
    {
        if (MonthYearRegex().IsMatch(value)) return "MonYYYY";
        if (YearOnlyRegex().IsMatch(value)) return "YYYY";
        return "Other";
    }

    [GeneratedRegex(@"[\d%$€£]")]
    private static partial Regex QuantifiedRegex();

    [GeneratedRegex(@"^[A-Za-z]{3,9}\s\d{4}$")]
    private static partial Regex MonthYearRegex();

    [GeneratedRegex(@"^\d{4}$")]
    private static partial Regex YearOnlyRegex();
}
