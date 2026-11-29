using System.Globalization;
using System.Net;
using KarateClassLibrary;
using KarateClassLibrary.Contracts;

namespace KarateTournamentApp.Services;

internal static class SchedulePrintExport
{
    internal static string CreateHtml(TournamentScheduleDto schedule)
    {
        var html = PrintHtmlDocument.Start("Harmonogram turnieju", """
            body { max-width: 54rem; }
            @media print { body { max-width: none; } section + section { break-before: page; } }
            """);
        html.AppendLine("<h1>Harmonogram turnieju</h1>");

        foreach (var mat in schedule.Mats)
        {
            html.AppendLine($"<section><h2>Mata {mat.Number}</h2>");
            if (mat.Slots.Length == 0)
            {
                html.AppendLine("<p>Brak zaplanowanych konkurencji.</p></section>");
                continue;
            }

            html.AppendLine("<table><thead><tr><th>Lp.</th><th>Konkurencja</th><th>Dyscyplina</th><th>Od</th><th>Do</th></tr></thead><tbody>");
            for (var index = 0; index < mat.Slots.Length; index++)
            {
                var slot = mat.Slots[index];
                var name = WebUtility.HtmlEncode(slot.CategoryName);
                var discipline = slot.CategoryType == CategoryType.Team ? "Team Kata" : slot.CategoryType.ToString();
                html.AppendLine($"<tr><td>{index + 1}</td><td>{name}</td><td>{discipline}</td>"
                    + $"<td>{FormatTime(slot.StartsAt)}</td><td>{FormatTime(slot.EndsAt)}</td></tr>");
            }
            html.AppendLine("</tbody></table></section>");
        }

        if (schedule.Mats.Length == 0)
            html.AppendLine("<p>Brak zaplanowanych mat.</p>");
        return PrintHtmlDocument.Finish(html);
    }

    private static string FormatTime(DateTime? time) => time?.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) ?? "—";
}
