using KarateClassLibrary;
using System.IO;
using Regex = System.Text.RegularExpressions.Regex;
using KarateTournamentApp.Commands;
using KarateTournamentApp.Models;
using KarateTournamentApp.Services;
using KarateTournamentApp.Services.Dialogs;
using KarateTournamentApp.Services.Navigation;
using KarateTournamentApp.Services.Scheduling;
using KarateTournamentApp.ViewModels;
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

    [Fact]
    public void BracketShowsByesSourcesAndScoresForFinishedFights()
    {
        var category = new Category
        {
            Name = "Grappling <Junior>",
            CategoryType = CategoryType.Grappling,
            Participants = [Person(1, "Jan & Adam"), Person(2, "Ewa"), Person(3, "Ola")],
            BracketMatches = [new() { Aka = 1 }, new(1, null), new(2, 3)]
        };

        var drawn = BracketPrintExport.CreateHtml(category);

        Assert.Contains("A4 landscape", drawn);
        Assert.Contains("Grappling &lt;Junior&gt; · Grappling", drawn);
        Assert.Contains("Zwycięzca walki 2", drawn);
        Assert.Contains("Wolny los</span><span></span>", drawn);
        Assert.Contains("Jan &amp; Adam Nowak", drawn);
        Assert.Contains("connector", drawn);

        category.BracketMatches[0] = new Match(1, 3)
            { WinnerId = 3, AkaScore = 2, ShiroScore = 5, IsFinished = true, IsDisqualification = true };
        var finished = BracketPrintExport.CreateHtml(category);

        Assert.Contains("Walka 3 · Dyskwalifikacja", finished);
        Assert.Contains("Jan &amp; Adam Nowak</span><span>2</span>", finished);
        Assert.Contains("side winner\"><span class=\"corner\">SHIRO</span><span>Ola Nowak</span><span>5</span>", finished);
    }

    [Fact]
    public void LargeBracketPutsEachMatchOnOneSheetAndLinksToNextSheet()
    {
        var category = new Category
        {
            Name = "Kumite", CategoryType = CategoryType.Kumite,
            Participants = new(Enumerable.Range(1, 32).Select(id => Person(id, $"Zawodnik {id}"))),
            BracketMatches = Enumerable.Range(0, 15).Select(_ => new Match())
                .Concat(Enumerable.Range(0, 16).Select(i => new Match(2 * i + 1, 2 * i + 2))).ToList()
        };

        var html = BracketPrintExport.CreateHtml(category);

        Assert.Equal(3, Regex.Matches(html, "<section class=\"sheet\">").Count);
        Assert.Contains("przechodzi do walki 31 (AKA)", html);
        Assert.Contains("przechodzi do walki 31 (SHIRO)", html);
        var numbers = Regex.Matches(html, "match-heading\">Walka (\\d+)")
            .Select(match => int.Parse(match.Groups[1].Value)).Order().ToArray();
        Assert.Equal(Enumerable.Range(1, 31), numbers);
    }

    [Fact]
    public async Task ResultsWindowExportsClassificationAfterTheCompetitionFinishes()
    {
        var person = Person(1, "Jan");
        var category = new Category
        {
            Name = "Kata juniorzy", CategoryType = CategoryType.Kata, Participants = [person],
            FinalResults = [new ParticipantResult { Participant = person, Score = 24m, JudgeScores = [8m, 8m, 8m] }]
        };
        var path = Path.Combine(Path.GetTempPath(), $"karate-ranking-{Guid.NewGuid():N}.html");
        var dialogs = new ExportDialogs(path);
        var manager = new IndividualCompetitionManagerViewModel(category, new WpfWindowService(), new WpfUiScheduler());
        var results = new ResultsViewModel(manager, dialogs);
        var command = Assert.IsType<AsyncRelayCommand>(results.ExportClassificationCommand);
        try
        {
            Assert.False(command.CanExecute(null));
            Assert.False(results.ExportBracketCommand.CanExecute(null));
            category.IsFinished = true;

            await command.ExecuteAsync();

            Assert.Equal("klasyfikacja.html", dialogs.RequestedFile);
            Assert.Contains("Jan Nowak", await File.ReadAllTextAsync(path));
        }
        finally { File.Delete(path); }
    }

    private static Participant Person(int id, string firstName, string? club = null) =>
        new(firstName, "Nowak", 15, Belts.Kyu8, Sex.Male, [CategoryType.Kata], club) { Id = id };

    private sealed class ExportDialogs(string path) : IDialogService
    {
        public string? RequestedFile { get; private set; }

        public string? ShowSaveFileDialog(string title, string filter, string defaultFileName)
        {
            RequestedFile = defaultFileName;
            return path;
        }

        public DialogResult ShowMessage(string message, string title, DialogButtons buttons, DialogIcon icon) => DialogResult.Ok;
        public string? ShowOpenFileDialog(string title, string filter) => throw new NotSupportedException();
        public string? ShowTextInput(string title, string prompt, string defaultValue) => throw new NotSupportedException();
    }
}
