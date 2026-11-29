using System.Globalization;
using System.Net;
using KarateTournamentApp.Models;

namespace KarateTournamentApp.Services;

internal static class ClassificationPrintExport
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    internal static string CreateHtml(Category category, IReadOnlyList<KataPerformanceResult> rankings)
    {
        var title = $"Klasyfikacja końcowa – {category.Name}";
        var discipline = category is TeamCategory ? "Team Kata" : category.CategoryType.ToString();
        var html = PrintHtmlDocument.Start(title, "th:first-child, td:first-child { width: 3em; }");
        html.AppendLine($"<h1>Klasyfikacja końcowa</h1><p>{WebUtility.HtmlEncode(category.Name)} · {discipline}</p>");
        var hasNotes = !category.CategoryType.UsesMatchBracket();
        var entrant = category is TeamCategory ? "Drużyna" : "Zawodnik";
        var details = category is TeamCategory ? "Skład" : "Klub";
        html.Append($"<table><thead><tr><th>Miejsce</th><th>{entrant}</th><th>{details}</th>");
        if (hasNotes)
            html.Append("<th>Nota końcowa</th><th>Noty sędziów</th>");
        html.AppendLine("</tr></thead><tbody>");

        for (var index = 0; index < rankings.Count; index++)
        {
            var result = rankings[index];
            html.Append($"<tr><td>{index + 1}</td><td>{WebUtility.HtmlEncode(result.Name)}</td>"
                + $"<td>{WebUtility.HtmlEncode(result.Details)}</td>");
            if (hasNotes)
            {
                var notes = result.JudgeScores.Select((score, ordinal) =>
                {
                    var value = score.ToString("0.00", Polish);
                    return result.DiscardedJudgeScoreIndexes.Contains(ordinal) ? $"<s>{value}</s>" : value;
                });
                html.Append($"<td>{result.Score.ToString("0.00", Polish)}</td><td>{string.Join(" · ", notes)}</td>");
            }
            html.AppendLine("</tr>");
        }

        html.AppendLine("</tbody></table>");
        if (hasNotes && rankings.Any(result => result.DiscardedJudgeScoreIndexes.Count > 0))
            html.AppendLine("<p>Przekreślone noty odrzucono przy liczeniu wyniku.</p>");
        return PrintHtmlDocument.Finish(html);
    }
}
