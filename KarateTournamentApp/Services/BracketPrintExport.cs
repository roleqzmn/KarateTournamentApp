using System.Numerics;
using System.Net;
using System.Text;
using KarateTournamentApp.Models;

namespace KarateTournamentApp.Services;

internal static class BracketPrintExport
{
    private const int RoundsPerSheet = 4;
    private const string Styles = """
        body { max-width: 75rem; }
        h1 { font-size: 19pt; margin: 0 0 2mm; }
        .category { margin: 0 0 2mm; overflow-wrap: anywhere; }
        .advance { font-size: 9pt; margin: 0 0 2mm; }
        .bracket { display: grid; column-gap: 8mm; margin-inline: auto; }
        .round { font-size: 10pt; margin: 0 0 1mm; text-align: center; }
        .match {
          align-self: center; border: 1px solid #444; padding: 0.8mm 1.3mm;
          font-size: 8pt; line-height: 1.15; overflow-wrap: anywhere;
        }
        .match-heading { font-weight: bold; margin-bottom: 0.4mm; }
        .side { display: grid; grid-template-columns: 10mm minmax(0, 1fr) auto; gap: 1mm; }
        .side + .side { border-top: 1px solid #aaa; margin-top: 0.4mm; padding-top: 0.4mm; }
        .winner { font-weight: bold; }
        .corner { color: #404040; white-space: nowrap; }
        .connector { position: relative; width: 0; justify-self: end; }
        .connector::before {
          content: ""; position: absolute; width: 4mm; top: 25%; bottom: 25%;
          border: 1px solid #444; border-left: 0;
        }
        .connector::after {
          content: ""; position: absolute; width: 4mm; left: 4mm; top: 50%;
          border-top: 1px solid #444;
        }
        @media print {
          body { max-width: none; }
          .sheet + .sheet { break-before: page; }
        }
        """;

    internal static bool CanExport(Category category) =>
        category.CategoryType.UsesMatchBracket() && category.BracketMatches.Count > 0;

    internal static string CreateHtml(Category category)
    {
        var matches = category.BracketMatches;
        var namesById = category.Participants.DistinctBy(person => person.Id).ToDictionary(person => person.Id, person => person.FullName);
        var html = PrintHtmlDocument.Start($"Drabinka – {category.Name}", Styles, landscape: true);
        if (matches.Count == 0)
            return PrintHtmlDocument.Finish(html.AppendLine("<h1>Drabinka</h1><p>Brak rozlosowanych walk.</p>"));

        var occupied = new bool[matches.Count];
        for (var position = matches.Count - 1; position >= 0; position--)
        {
            var match = matches[position];
            var left = LeftChild(position);
            occupied[position] = match.Aka.HasValue || match.Shiro.HasValue
                || (left < occupied.Length && occupied[(int)left])
                || (left + 1 < occupied.Length && occupied[(int)left + 1]);
        }

        var lastRoundDepth = Depth(matches.Count - 1);
        for (var firstRoundDepth = lastRoundDepth; firstRoundDepth >= 0;)
        {
            var lastDepthOnSheet = Math.Max(0, firstRoundDepth - RoundsPerSheet + 1);
            var end = Math.Min(matches.Count, StartOfRound(lastDepthOnSheet + 1));
            for (var root = StartOfRound(lastDepthOnSheet); root < end; root++)
                AppendSheet(html, category, namesById, occupied, root, lastDepthOnSheet, firstRoundDepth);
            firstRoundDepth = lastDepthOnSheet - 1;
        }

        return PrintHtmlDocument.Finish(html);
    }

    private static void AppendSheet(StringBuilder html, Category category, IReadOnlyDictionary<int, string> namesById,
        bool[] occupied, int root, int lastDepth, int firstDepth)
    {
        var matches = category.BracketMatches;
        var columns = firstDepth - lastDepth + 1;
        var rows = 1 << (columns - 1);
        html.AppendLine($"<section class=\"sheet\"><h1>Drabinka</h1><p class=\"category\">{WebUtility.HtmlEncode(category.Name)} · {category.CategoryType}</p>");
        if (root > 0)
        {
            var parentNumber = FightNumber((root - 1) / 2, matches.Count);
            var corner = root % 2 == 1 ? "AKA" : "SHIRO";
            html.AppendLine($"<p class=\"advance\">Zwycięzca tej części przechodzi do walki {parentNumber} ({corner}).</p>");
        }
        var width = columns * 58 + (columns - 1) * 8;
        html.AppendLine($"<div class=\"bracket\" style=\"max-width:{width}mm;grid-template-columns:repeat({columns},minmax(0,1fr));"
            + $"grid-template-rows:auto repeat({rows},18mm)\">");

        for (var depth = firstDepth; depth >= lastDepth; depth--)
        {
            var offset = depth - lastDepth;
            var column = firstDepth - depth + 1;
            var span = 1 << (firstDepth - depth);
            var start = ((root + 1) << offset) - 1;
            var end = Math.Min(matches.Count, start + (1 << offset));
            html.AppendLine($"<h2 class=\"round\" style=\"grid-area:1/{column}\">{RoundName(depth)}</h2>");
            for (var position = start; position < end; position++)
            {
                var row = 2 + (position - start) * span;
                if (column > 1 && LeftChild(position) + 1 < matches.Count)
                    html.AppendLine($"<div class=\"connector\" aria-hidden=\"true\" style=\"grid-column:{column - 1};grid-row:{row}/span {span}\"></div>");
                AppendMatch(html, matches, namesById, occupied, position, column, row, span);
            }
        }
        html.AppendLine("</div></section>");
    }

    private static void AppendMatch(StringBuilder html, IReadOnlyList<Match> matches, IReadOnlyDictionary<int, string> namesById,
        bool[] occupied, int position, int column, int row, int span)
    {
        var match = matches[position];
        var hasPair = match.Aka.HasValue && match.Shiro.HasValue;
        var bye = match.IsFinished && (match.Aka.HasValue ^ match.Shiro.HasValue);
        var resolution = match.IsDisqualification && match.IsFinished ? " · Dyskwalifikacja" : "";
        html.AppendLine($"<div class=\"match\" style=\"grid-column:{column};grid-row:{row}/span {span}\">"
            + $"<div class=\"match-heading\">Walka {FightNumber(position, matches.Count)}{resolution}</div>");
        AppendSide(html, "AKA", match.Aka, match.WinnerId, hasPair && match.IsFinished ? match.AkaScore : null,
            LeftChild(position), occupied, bye, namesById);
        AppendSide(html, "SHIRO", match.Shiro, match.WinnerId, hasPair && match.IsFinished ? match.ShiroScore : null,
            LeftChild(position) + 1, occupied, bye, namesById);
        html.AppendLine("</div>");
    }

    private static void AppendSide(StringBuilder html, string corner, int? participantId, int? winnerId,
        short? score, long sourcePosition, bool[] occupied, bool bye, IReadOnlyDictionary<int, string> namesById)
    {
        var label = participantId is int id ? namesById.GetValueOrDefault(id, $"Zawodnik #{id}")
            : bye ? "Wolny los"
            : sourcePosition < occupied.Length && occupied[(int)sourcePosition]
                ? $"Zwycięzca walki {FightNumber((int)sourcePosition, occupied.Length)}" : "—";
        var style = participantId.HasValue && participantId == winnerId ? "side winner" : "side";
        html.AppendLine($"<div class=\"{style}\"><span class=\"corner\">{corner}</span>"
            + $"<span>{WebUtility.HtmlEncode(label)}</span><span>{score}</span></div>");
    }

    private static int Depth(int position) => BitOperations.Log2((uint)position + 1);
    private static long LeftChild(int position) => 2L * position + 1;
    private static int StartOfRound(int depth) => (int)((1L << depth) - 1);
    private static int FightNumber(int position, int matchCount)
    {
        var depth = Depth(position);
        return matchCount - Math.Min(matchCount, StartOfRound(depth + 1)) + position - StartOfRound(depth) + 1;
    }

    private static string RoundName(int depth) => depth switch
    {
        0 => "Finał",
        1 => "Półfinały",
        2 => "Ćwierćfinały",
        _ => $"1/{1 << depth} finału"
    };
}
