using Campusza.Services.Campusza;
using Xunit;

namespace Campusza.Tests;

public class RosterImportRulesTests
{
    [Fact]
    public void Twelve_hundred_rows_keep_about_twenty_problems_and_do_not_invent_classes()
    {
        var classes = new List<ImportClassOption>
        {
            new()
            {
                Id = "class-1a",
                Display = "1-A",
                GradeStored = "209",
                SectionStored = "221",
                Keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "1a", "209221" },
            },
        };
        var before = classes.Count;
        var lines = new List<string>
        {
            "Name,Gender,Date of birth,Class,Section,Roll no,Admission no,Parent name,Parent phone,Parent email,Address",
        };
        for (var i = 1; i <= 1180; i++)
        {
            lines.Add($"Student {i},female,12-04-2010,1,A,{i},ADM{i},Parent {i},98{i:00000000},parent{i}@school.edu,Road {i}");
        }
        for (var i = 1; i <= 10; i++)
            lines.Add($"Missing {i},male,12-04-2010,9,Z,{i},BAD{i},Parent M{i},97{i:00000000},m{i}@school.edu,Road");
        for (var i = 1; i <= 5; i++)
            lines.Add($"Bad Date {i},female,2010/04/12,1,A,{2000 + i},DATE{i},Parent D{i},96{i:00000000},d{i}@school.edu,Road");
        for (var i = 1; i <= 5; i++)
            lines.Add($"Student {i},female,12-04-2010,1,A,{3000 + i},ADM{i},Parent {i},98{i:00000000},dup{i}@school.edu,Road");

        var parsed = RosterImportRules.ParseCsv(string.Join("\n", lines));
        Assert.Equal(1200, parsed.Count);
        var reviewed = RosterImportRules.PreviewStudents(
            parsed,
            classes,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        Assert.Equal(1180, reviewed.Count(r => r.Status == "valid"));
        Assert.Equal(15, reviewed.Count(r => r.Status == "error"));
        Assert.Equal(5, reviewed.Count(r => r.Status == "duplicate"));
        Assert.Contains(reviewed, r => r.Reason.Contains("No section named"));
        Assert.Contains(reviewed, r => r.Reason.Contains("Date of birth"));
        Assert.Contains(reviewed, r => r.Status == "duplicate");
        Assert.Equal(before, classes.Count);
        Assert.All(reviewed.Where(r => r.Status == "valid"), r => Assert.Equal("class-1a", r.ClassId));
    }

    [Fact]
    public void Temporary_password_is_not_the_date_of_birth()
    {
        var password = RosterImportRules.NewTemporaryPassword();
        Assert.False(RosterImportRules.TryParseDate(password, out _));
        Assert.NotEqual("12-04-2010", password);
        Assert.NotEqual("2010-04-12", password);
    }

    [Fact]
    public void Class_name_1_a_matches_grade_and_section()
    {
        var classes = new List<ImportClassOption>
        {
            new()
            {
                Id = "class-1a",
                Display = "1-A",
                Keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { RosterImportRules.NormalizeKey("1-A") },
            },
        };
        var match = RosterImportRules.FindClass(classes, "1", "A");
        Assert.NotNull(match);
        Assert.Equal("class-1a", match!.Id);
        Assert.Null(RosterImportRules.FindClass(classes, "12", "B"));
    }
}
