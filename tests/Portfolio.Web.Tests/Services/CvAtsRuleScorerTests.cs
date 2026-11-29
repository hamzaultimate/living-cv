using Portfolio.Data.Entities;
using Portfolio.Web.Services;
using Xunit;

namespace Portfolio.Web.Tests.Services;

public class CvAtsRuleScorerTests
{
    private static CvData FullMarksCvData()
    {
        var experience = new List<Experience>
        {
            new()
            {
                Company = "Acme Corp",
                Title = "Senior Engineer",
                Start = "Jan 2023",
                End = null,
                Current = true,
                Summary = "Led backend platform work.",
                Highlights =
                {
                    "Cut p95 latency by 40% across the payments service",
                    "Scaled the platform to 20k requests per second",
                },
            },
        };
        var skills = new List<Skill>
        {
            new() { Name = "C#", Group = "Backend", SortOrder = 1 },
            new() { Name = "Azure", Group = "Cloud", SortOrder = 1 },
        };
        var projects = new List<Project>
        {
            new()
            {
                Title = "Payments Platform",
                Slug = "payments-platform",
                Summary = "Rebuilt the core payments pipeline for reliability.",
                Impact = { "Reduced failed transactions by 25%" },
            },
        };
        var certifications = new List<Certification>
        {
            new() { Name = "Azure Fundamentals", Issuer = "Microsoft" },
        };

        return new CvData(
            "Test Person",
            "Senior Engineer",
            "A senior engineer with a decade of experience building reliable backend systems at scale.",
            new[] { "test@example.com", "+1 555 0100" },
            experience,
            skills.GroupBy(s => s.Group).ToList(),
            projects,
            certifications);
    }

    [Fact]
    public void FullMarksCvData_ScoresOneHundred()
    {
        var report = CvAtsRuleScorer.Score(FullMarksCvData());

        Assert.Equal(100, report.Score);
        Assert.All(report.Findings, f => Assert.True(f.Passed));
    }

    [Fact]
    public void MissingSecondContact_FailsContactCheck()
    {
        var data = FullMarksCvData() with { Contacts = new[] { "test@example.com" } };

        var report = CvAtsRuleScorer.Score(data);

        var contact = Assert.Single(report.Findings, f => f.Category == "Contact");
        Assert.False(contact.Passed);
        Assert.Equal(85, report.Score);
    }

    [Fact]
    public void UnquantifiedHighlights_FailImpactCheck()
    {
        var experience = new List<Experience>
        {
            new()
            {
                Company = "Acme Corp",
                Title = "Senior Engineer",
                Start = "Jan 2023",
                Current = true,
                Summary = "Led backend platform work.",
                Highlights = { "Helped improve the payments service", "Worked closely with the platform team" },
            },
        };
        var data = FullMarksCvData() with { Experience = experience, Projects = Array.Empty<Project>() };

        var report = CvAtsRuleScorer.Score(data);

        var impact = Assert.Single(report.Findings, f => f.Category == "Impact");
        Assert.False(impact.Passed);
    }

    [Fact]
    public void InconsistentDateFormats_FailDatesCheck()
    {
        var experience = new List<Experience>
        {
            new() { Company = "Acme Corp", Title = "Senior Engineer", Start = "Jan 2023", Current = true, Summary = "s", Highlights = { "Grew revenue by 10%" } },
            new() { Company = "Old Co", Title = "Engineer", Start = "2019", End = "2022", Current = false, Summary = "s", Highlights = { "Shipped 5 releases" } },
        };
        var data = FullMarksCvData() with { Experience = experience };

        var report = CvAtsRuleScorer.Score(data);

        var dates = Assert.Single(report.Findings, f => f.Category == "Dates");
        Assert.False(dates.Passed);
    }

    private static string[] AllFour => ["experience", "skills", "projects", "certifications"];

    private static CvAtsFinding Finding(CvAtsRuleReport report, string category) =>
        Assert.Single(report.Findings, f => f.Category == category);

    [Fact]
    public void ADataSetWithNoSectionOrder_AppliesEveryRule_AsBefore()
    {
        var data = FullMarksCvData();

        var report = CvAtsRuleScorer.Score(data);

        Assert.Null(data.SectionOrder);
        Assert.All(report.Findings, f => Assert.True(f.Applicable));
        Assert.Equal(100, report.PointsAvailable);
        Assert.Equal(100, report.PointsEarned);
        Assert.Equal(["Contact", "Summary", "Experience", "Impact", "Length", "Skills", "Dates", "Bonus"], report.Findings.Select(f => f.Category));
    }

    [Fact]
    public void AllFourSectionsOnTheCv_ScoreExactlyAsWithNoOrder()
    {
        var report = CvAtsRuleScorer.Score(FullMarksCvData() with { SectionOrder = AllFour });

        Assert.Equal(100, report.Score);
        Assert.Equal(100, report.PointsAvailable);
        Assert.All(report.Findings, f => Assert.True(f.Applicable));
    }

    [Fact]
    public void SkillsSwitchedOff_IsNotApplicable_AndTheScoreIsRescaled()
    {
        // The data still carries skills (as if a caller passed them); a section that is not on the CV is not scored.
        var data = FullMarksCvData() with { SectionOrder = ["experience", "projects", "certifications"] };

        var report = CvAtsRuleScorer.Score(data);

        var skills = Finding(report, "Skills");
        Assert.False(skills.Applicable);
        Assert.False(skills.Passed);
        Assert.StartsWith("Not applicable", skills.Message);
        Assert.Equal(90, report.PointsAvailable);
        Assert.Equal(90, report.PointsEarned);
        Assert.Equal(100, report.Score);
    }

    [Fact]
    public void SkillsOnButEmpty_StillFails_AndCostsItsPoints()
    {
        var data = FullMarksCvData() with { SectionOrder = AllFour, SkillGroups = [] };

        var report = CvAtsRuleScorer.Score(data);

        var skills = Finding(report, "Skills");
        Assert.True(skills.Applicable);
        Assert.False(skills.Passed);
        Assert.Equal(100, report.PointsAvailable);
        Assert.Equal(90, report.Score);
    }

    [Fact]
    public void ExperienceSwitchedOff_MakesExperienceAndDatesNotApplicable_ButImpactStillUsesProjects()
    {
        var data = FullMarksCvData() with { SectionOrder = ["skills", "projects", "certifications"] };

        var report = CvAtsRuleScorer.Score(data);

        Assert.False(Finding(report, "Experience").Applicable);
        Assert.False(Finding(report, "Dates").Applicable);
        var impact = Finding(report, "Impact");
        Assert.True(impact.Applicable);
        Assert.True(impact.Passed);
        Assert.Equal(75, report.PointsAvailable);
        Assert.Equal(100, report.Score);
    }

    [Fact]
    public void ExperienceOnButEmpty_FailsExperienceAndDates()
    {
        var data = FullMarksCvData() with { SectionOrder = AllFour, Experience = [] };

        var report = CvAtsRuleScorer.Score(data);

        Assert.True(Finding(report, "Experience").Applicable);
        Assert.False(Finding(report, "Experience").Passed);
        Assert.True(Finding(report, "Dates").Applicable);
        Assert.False(Finding(report, "Dates").Passed);
        Assert.Equal(100, report.PointsAvailable);
        Assert.Equal(75, report.Score);
    }

    [Fact]
    public void TheScore_IsEarnedOverAvailable_RoundedToAWholeNumber()
    {
        // Skills off (90 available) and no second contact (Contact fails): 75 of 90 = 83.33 -> 83.
        var data = FullMarksCvData() with
        {
            SectionOrder = ["experience", "projects", "certifications"],
            Contacts = ["test@example.com"],
        };

        var report = CvAtsRuleScorer.Score(data);

        Assert.Equal(75, report.PointsEarned);
        Assert.Equal(90, report.PointsAvailable);
        Assert.Equal(83, report.Score);
    }

    [Fact]
    public void WithNoSectionOnTheCv_OnlyContactSummaryAndLengthApply()
    {
        var full = CvAtsRuleScorer.Score(FullMarksCvData() with { SectionOrder = [] });
        var oneContact = CvAtsRuleScorer.Score(FullMarksCvData() with { SectionOrder = [], Contacts = ["test@example.com"] });

        Assert.Equal(["Contact", "Summary", "Length"], full.Findings.Where(f => f.Applicable).Select(f => f.Category));
        Assert.Equal(35, full.PointsAvailable);
        Assert.Equal(100, full.Score);
        Assert.Equal(35, oneContact.PointsAvailable);
        Assert.Equal(20, oneContact.PointsEarned);
        Assert.Equal(57, oneContact.Score); // 20 / 35 = 57.14
    }

    [Fact]
    public void Impact_IsNotApplicable_WhenNeitherExperienceNorProjectsIsOnTheCv()
    {
        var report = CvAtsRuleScorer.Score(FullMarksCvData() with { SectionOrder = ["skills", "certifications"] });

        Assert.False(Finding(report, "Impact").Applicable);
        Assert.Equal("Not applicable: neither experience nor projects is on your CV.", Finding(report, "Impact").Message);
        Assert.True(Finding(report, "Bonus").Applicable); // certifications are on
        Assert.True(Finding(report, "Bonus").Passed);
    }

    [Fact]
    public void Bonus_IsNotApplicable_WhenNeitherCertificationsNorProjectsIsOnTheCv()
    {
        var report = CvAtsRuleScorer.Score(FullMarksCvData() with { SectionOrder = ["experience", "skills"] });

        Assert.False(Finding(report, "Bonus").Applicable);
        Assert.Equal("Not applicable: neither certifications nor projects is on your CV.", Finding(report, "Bonus").Message);
        Assert.True(Finding(report, "Impact").Applicable);
    }

    [Fact]
    public void ASectionNotOnTheCv_IsNotScored_EvenWhenItsRowsAreInTheData()
    {
        // Only certifications are on the CV, so the projects in the data must not make Bonus pass on their own account.
        var data = FullMarksCvData() with { SectionOrder = ["certifications"], Certifications = [] };

        var report = CvAtsRuleScorer.Score(data);

        var bonus = Finding(report, "Bonus");
        Assert.True(bonus.Applicable);
        Assert.False(bonus.Passed);
        Assert.Equal("No certifications or featured projects on your CV.", bonus.Message);
    }
}
