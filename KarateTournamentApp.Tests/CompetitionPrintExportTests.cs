using KarateClassLibrary;
using KarateTournamentApp.Models;
using KarateTournamentApp.Services;
using Xunit;

namespace KarateTournamentApp.Tests;

public sealed class CompetitionPrintExportTests
{
    [Fact]
    public void TeamClassificationKeepsSavedOrderAndShowsRosterAndNotes()
    {
        var category = new TeamCategory { Name = "Kata <Drużyny>", CategoryType = CategoryType.Team };
        var champion = new Team("Smoki & Orły", Sex.Unisex) { Members = [Person(1, "Jan")] };
        KataPerformanceResult[] results =
        [
            new TeamKataResult { Team = champion, Score = 17.5m, JudgeScores = [7m, 8.5m, 9m, 10m], DiscardedJudgeScoreIndexes = [0, 3] },
            new TeamKataResult { Team = new Team("Tygrysy", Sex.Unisex), Score = 17.5m }
        ];

        var html = ClassificationPrintExport.CreateHtml(category, results);

        Assert.Contains("Kata &lt;Drużyny&gt; · Team Kata", html);
        Assert.Contains("<tr><td>1</td><td>Smoki &amp; Orły</td><td>Jan Nowak</td>", html);
        Assert.Contains("<tr><td>2</td><td>Tygrysy</td>", html);
        Assert.Contains("<td>17,50</td>", html);
        Assert.Contains("<s>7,00</s> · 8,50 · 9,00 · <s>10,00</s>", html);
    }

    [Theory]
    [InlineData(CategoryType.Kumite)]
    [InlineData(CategoryType.Grappling)]
    public void CombatClassificationShowsPlacementsAndClubWithoutSyntheticScores(CategoryType discipline)
    {
        var category = new Category { Name = "Juniorzy", CategoryType = discipline };
        var html = ClassificationPrintExport.CreateHtml(category,
            [new ParticipantResult { Participant = Person(1, "Jan", "Klub <A>"), Score = 123m }]);

        Assert.Contains("<tr><td>1</td><td>Jan Nowak</td><td>Klub &lt;A&gt;</td></tr>", html);
        Assert.DoesNotContain("Nota końcowa", html);
        Assert.DoesNotContain("123", html);
    }

    private static Participant Person(int id, string firstName, string? club = null) =>
        new(firstName, "Nowak", 15, Belts.Kyu8, Sex.Male, [CategoryType.Kata], club) { Id = id };
}
