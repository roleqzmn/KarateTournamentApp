using System.IO;
using System.Net;
using System.Text;
using System.Windows.Input;
using KarateTournamentApp.Commands;
using KarateTournamentApp.Services.Dialogs;

namespace KarateTournamentApp.Services;

internal static class PrintHtmlDocument
{
    internal static StringBuilder Start(string title, string styles = "", bool landscape = false)
    {
        var encodedTitle = WebUtility.HtmlEncode(title);
        var paper = landscape ? "A4 landscape" : "A4";
        return new StringBuilder($$"""
            <!doctype html>
            <html lang="pl">
            <head>
            <meta charset="utf-8">
            <title>{{encodedTitle}}</title>
            <style>
            @page { size: {{paper}}; margin: 16mm; }
            body { color: #151515; font: 11pt Arial, sans-serif; max-width: 68rem; margin: 1.5rem auto; }
            h1, h2 { break-after: avoid; }
            table { width: 100%; border-collapse: collapse; }
            th, td { border: 1px solid #666; padding: 0.45rem; text-align: left; vertical-align: top; }
            th:first-child, td:first-child { text-align: right; }
            thead { display: table-header-group; }
            tr { break-inside: avoid; }
            @media print { body { margin: 0; max-width: none; } }
            {{styles}}
            </style>
            </head>
            <body>
            """).AppendLine();
    }

    internal static string Finish(StringBuilder html) => html.AppendLine("</body></html>").ToString();

    internal static ICommand ExportCommand(IDialogService dialogs, string fileName, Func<string> render, Func<bool> canExport) =>
        new AsyncRelayCommand(async () =>
        {
            var path = dialogs.ShowSaveFileDialog("Zapisz plik do wydruku", "Dokument do wydruku (*.html)|*.html", fileName);
            if (path is null)
                return;
            await File.WriteAllTextAsync(path, render());
            dialogs.ShowMessage("Plik zapisany. Otwórz go w przeglądarce i wybierz Drukuj (Ctrl+P).", "Eksport do wydruku");
        }, error => dialogs.ShowMessage(error.Message, "Eksport do wydruku", DialogButtons.Ok, DialogIcon.Error), canExport);
}
