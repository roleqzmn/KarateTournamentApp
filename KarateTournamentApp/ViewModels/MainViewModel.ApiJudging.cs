using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using KarateClassLibrary.Contracts;
using KarateTournamentApp.Models;
using KarateTournamentApp.Services.Api;
using KarateTournamentApp.Services.Dialogs;
using KarateTournamentApp.Services.Navigation;

namespace KarateTournamentApp.ViewModels;

public partial class MainViewModel
{
    private readonly JudgingSessionStore? _sessions;
    private FileStream? _activeJudgeLock;
    private IWindowHandle? _activeJudgeWindow;
    private JudgingSession? _activeJudgeSession;
    private string? _judgingWarning;
    public ObservableCollection<JudgingSession> JudgingSessions { get; } = new();
    public ICommand StartApiJudgingCommand { get; }
    public ICommand ResumeApiJudgingCommand { get; }
    public ICommand ReleaseApiJudgingCommand { get; }
    public ICommand SubmitApiJudgingCommand { get; }
    public ICommand ArchiveApiJudgingCommand { get; }
    public ICommand RecoverApiCategoryCommand { get; }

    public string? JudgingWarning
    {
        get => _judgingWarning;
        private set { _judgingWarning = value; OnPropertyChanged(); }
    }

    private bool CanUseSessions() => _api is not null && _sessions is not null && !IsLoading && _activeJudgeLock is null;

    private bool CanStartApiJudging(CategoryViewModel item) =>
        CanStartCategory(item) && !_judgeMats.SelectMany(mat => mat.Slots).Any(slot => slot.CategoryId == item.Category.Id);

    private bool CanStartCategory(CategoryViewModel item) =>
        item is not null && IsApiPreview && CanUseSessions() && !item.Category.IsFinished
        && CanJudge(item.Category)
        && !JudgingSessions.Any(session => session.CategoryId == item.Category.Id)
        && _apiSnapshot!.Categories.Any(category => category.Id == item.Category.Id && !category.IsClaimed);

    private static bool CanJudge(Category category) => category is TeamCategory teamCategory
        ? teamCategory.Teams.Count > 0 && teamCategory.Teams.All(team => team.Members.Count > 0)
        : category.Participants.Count > 0 && (category.CategoryType.UsesMatchBracket()
            || category.CategoryType is CategoryType.Kata or CategoryType.Kihon or CategoryType.KobudoShort or CategoryType.KobudoLong);

    private async Task StartApiJudgingAsync(CategoryViewModel item)
    {
        var station = _dialogService.ShowTextInput("Przejęcie konkurencji",
            "Podaj nazwę stanowiska sędziego.", Environment.MachineName);
        if (string.IsNullOrWhiteSpace(station))
            return;
        station = station.Trim();
        if (station.Length > 100)
            throw new InvalidOperationException("Nazwa stanowiska może mieć do 100 znaków.");
        await OpenJudgingSessionAsync(new JudgingSession(item.Category.Id, item.Name, Guid.NewGuid(), station));
    }

    private Task ResumeApiJudgingAsync(JudgingSession session) => OpenJudgingSessionAsync(session);

    private async Task OpenJudgingSessionAsync(JudgingSession requested)
    {
        var heldLock = _sessions!.Lock(requested.CategoryId);
        IsLoading = true;
        try
        {
            var session = _sessions.Load(requested.CategoryId) ?? requested;
            if (session.Category is null)
            {
                _sessions.Save(session);
                try
                {
                    await _api!.ClaimCategoryAsync(session.CategoryId, new(session.Token, session.StationName, session.MatClaimToken));
                }
                catch (ApiConflictException) when (session.MatClaimToken.HasValue)
                {
                    _sessions.Delete(session.CategoryId);
                    throw;
                }

                var currentSnapshot = _apiSnapshot;
                var snapshot = currentSnapshot is null ? await _api.GetSnapshotAsync()
                    : await _api.GetCategorySnapshotAsync(session.CategoryId);
                var category = snapshot.Categories.Single(item => item.Id == session.CategoryId);
                session.Category = TournamentSnapshotMapper.MapCategories(snapshot with { Categories = [category] }).Single().Category;
                if (!CanJudge(session.Category))
                {
                    session.Category = null;
                    throw new InvalidOperationException("Ta konkurencja nie ma obsługiwanego składu. Zwolnij sesję albo popraw skład po zwolnieniu.");
                }
                var checkpoint = await _api.GetJudgingCheckpointAsync(session.CategoryId, session.Token);
                if (checkpoint.Checkpoint is { } saved)
                    JudgingCheckpointMapper.Restore(session, saved);
                _sessions.Save(session);
                ShowApiSnapshot(currentSnapshot is null ? snapshot : MergeClaimedCategory(currentSnapshot, snapshot.Participants, category));
            }
            if (session.Category.IsFinished)
                return;

            var view = new CategoryViewModel(session.Category, _ => { }, _ => { }, _dialogService,
                _windowService, _uiScheduler, "Sesja lokalna");
            var judge = view.OpenApiJudge(session.Draft, session.TeamDraft,
                (draft, teamDraft) => SaveJudgingCheckpoint(session, draft, teamDraft));
            _activeJudgeLock = heldLock;
            _activeJudgeWindow = judge;
            _activeJudgeSession = session;
            judge.Closed += (_, _) =>
            {
                _activeJudgeLock?.Dispose();
                _activeJudgeLock = null;
                _activeJudgeWindow = null;
                _activeJudgeSession = null;
                RefreshJudgingSessions();
                CommandManager.InvalidateRequerySuggested();
            };
        }
        finally
        {
            if (_activeJudgeLock != heldLock)
                heldLock.Dispose();
            IsLoading = false;
            RefreshJudgingSessions();
        }
    }

    private static TournamentSnapshotDto MergeClaimedCategory(TournamentSnapshotDto current,
        IReadOnlyList<ParticipantDto> participants, CategoryDto category)
    {
        var refreshedIds = participants.Select(person => person.Id).ToHashSet();
        return new TournamentSnapshotDto(
            current.Participants.Where(person => !refreshedIds.Contains(person.Id)).Concat(participants).ToArray(),
            current.Categories.Where(item => item.Id != category.Id).Append(category).OrderBy(item => item.Id).ToArray());
    }

    private void SaveJudgingCheckpoint(JudgingSession session, IndividualJudgeDraft? draft, TeamJudgeDraft? teamDraft)
    {
        session.Draft = draft;
        session.TeamDraft = teamDraft;
        try
        {
            _sessions!.Save(session);
            JudgingWarning = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            JudgingWarning = $"Nie zapisano postępu sesji „{session.Name}”: {exception.Message}";
        }
    }

    private async Task ReleaseApiJudgingAsync(JudgingSession selected)
    {
        if (_dialogService.ShowMessage($"Zapisać stan konkurencji „{selected.Name}” i zwolnić ją do wznowienia?",
            "Zapisz i zwolnij", DialogButtons.YesNo, DialogIcon.Question) != DialogResult.Yes)
            return;
        await SaveHandoffAsync(selected, alreadyReleased: false, CancellationToken.None);
    }

    private void RefreshJudgingSessions()
    {
        if (_sessions is null)
            return;
        try
        {
            var entries = _sessions.LoadAll(error => JudgingWarning = error).ToArray();
            JudgingSessions.Clear();
            foreach (var session in entries)
                JudgingSessions.Add(session);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            JudgingWarning = $"Nie można odczytać lokalnych sesji: {exception.Message}";
        }
        OnPropertyChanged(nameof(JudgeMatSession));
    }

    private async Task SubmitApiJudgingAsync(JudgingSession selected)
    {
        using var heldLock = _sessions!.Lock(selected.CategoryId);
        IsLoading = true;
        try
        {
            var session = _sessions.Load(selected.CategoryId);
            if (session?.Category is not { IsFinished: true } category)
                throw new InvalidOperationException("Zakończ konkurencję przed wysłaniem wyników.");

            if (category.CategoryType.UsesMatchBracket())
            {
                var matches = JudgingCheckpointMapper.CaptureBracket(category).Select(match => match.ToResultRequest()).ToArray();
                var ranking = category.FinalResults.Select(result => result.Participant.Id).ToArray();
                await _api!.SubmitBracketResultsAsync(session.CategoryId, category.CategoryType, new(session.Token, matches, ranking));
            }
            else if (category is TeamCategory teamCategory)
            {
                var draft = session.TeamDraft ?? throw new InvalidDataException("Nie ma lokalnego zapisu ocen drużyn.");
                if (draft.Results.Length != teamCategory.Teams.Count)
                    throw new InvalidDataException("Lokalny wynik nie zawiera ocen wszystkich drużyn.");
                var judge = new IndividualCompetitionManagerViewModel(category, _windowService, _uiScheduler);
                judge.RestoreTeamDraft(draft);
                var results = judge.GetTeamRankings().Select((result, index) =>
                    new TeamResultRequest(result.Team.Id, index + 1, result.JudgeScores.ToArray())).ToArray();
                // Retries must keep the ranking if a tie has already been resolved.
                _sessions.Save(session);
                await _api!.SubmitTeamResultsAsync(session.CategoryId, new(session.Token, results));
            }
            else
            {
                var judge = new IndividualCompetitionManagerViewModel(category, _windowService, _uiScheduler);
                var draft = session.Draft ?? throw new InvalidDataException("Nie ma lokalnego zapisu ocen.");
                judge.RestoreDraft(draft);
                if (draft.Results.Length != category.Participants.Count)
                    throw new InvalidDataException("Lokalny wynik nie zawiera ocen wszystkich zawodników.");
                var results = judge.GetFinalRankings().Select((result, index) =>
                    new IndividualResultRequest(result.Participant.Id, index + 1, result.JudgeScores.ToArray())).ToArray();
                // Persist the resolved ranking before sending so retries keep the same tie decisions.
                _sessions.Save(session);
                await _api!.SubmitIndividualResultsAsync(session.CategoryId, new(session.Token, results));
            }
            _sessions.Delete(session.CategoryId);
            try
            {
                ShowApiSnapshot(await _api.GetSnapshotAsync());
            }
            catch (Exception error) when (error is InvalidOperationException or InvalidDataException or IOException)
            {
                _dialogService.ShowMessage(
                    $"Wyniki zapisano na serwerze. Nie udało się odświeżyć kolejki. Wybierz „Pobierz turniej z API”.\n\n{error.Message}",
                    "Wyniki", DialogButtons.Ok, DialogIcon.Warning);
                return;
            }
            _dialogService.ShowMessage("Wyniki zapisano na serwerze.", "Wyniki");
        }
        finally
        {
            IsLoading = false;
            RefreshJudgingSessions();
        }
    }

    private Task ArchiveApiJudgingAsync(JudgingSession selected)
    {
        if (ConfirmApiDelete($"Zarchiwizować lokalną sesję „{selected.Name}”? Operacja nie zwalnia blokady na serwerze."))
        {
            using var heldLock = _sessions!.Lock(selected.CategoryId);
            _sessions.Archive(selected.CategoryId);
            if (_pendingHandoff?.Token == selected.Token)
                _pendingHandoff = null;
            RefreshJudgingSessions();
        }
        return Task.CompletedTask;
    }
}
