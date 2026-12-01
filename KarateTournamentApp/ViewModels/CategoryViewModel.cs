using System.Windows.Input;
using System.Windows.Threading;
using KarateClassLibrary.Contracts;
using KarateClassLibrary.Scoring;
using KarateTournamentApp.Models;
using KarateTournamentApp.Commands;
using KarateTournamentApp.Services;
using KarateTournamentApp.Services.Dialogs;
using KarateTournamentApp.Services.Navigation;
using KarateTournamentApp.Services.Scheduling;

namespace KarateTournamentApp.ViewModels
{
    public class CategoryViewModel : ViewModelBase
    {
        private const string PublicCompetitionDisplayKey = "public-competition-display";

        private readonly Category _category;
        private readonly Action<CategoryViewModel> _mergeRequestCallback;
        private readonly Action<CategoryViewModel> _deleteRequestCallback;
        private readonly IDialogService _dialogService;
        private readonly IWindowService _windowService;
        private readonly IUiScheduler _uiScheduler;

        public CategoryViewModel(
            Category category,
            Action<CategoryViewModel> mergeRequestCallback,
            Action<CategoryViewModel> deleteRequestCallback,
            IDialogService dialogService,
            IWindowService windowService,
            IUiScheduler uiScheduler,
            string? apiStatus = null)
        {
            _category = category;
            _mergeRequestCallback = mergeRequestCallback;
            _deleteRequestCallback = deleteRequestCallback;
            _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
            _windowService = windowService ?? throw new ArgumentNullException(nameof(windowService));
            _uiScheduler = uiScheduler ?? throw new ArgumentNullException(nameof(uiScheduler));
            ApiStatus = apiStatus;
            MergeCommand = new RelayCommand(o => RequestMerge(), o => IsEditable);
            RenameCommand = new RelayCommand(o => RenameCategory(), o => IsEditable);
            RemoveParticipantCommand = new RelayCommand(RemoveParticipant, o => IsEditable);
            StartCompetitionCommand = new RelayCommand(o => StartCompetition(), o => IsEditable && CanStartCompetition());
            DeleteCommand = new RelayCommand(o => RequestDelete(), o => IsEditable && CanDelete());
            InitializeBracketCommand = new RelayCommand(o => InitializeBracket(), o => IsEditable && CanInitializeBracket());
            ViewResultsCommand = new RelayCommand(o => ViewResults(), o => CanViewResults());
            ExportBracketCommand = PrintHtmlDocument.ExportCommand(_dialogService, "drabinka.html",
                () => BracketPrintExport.CreateHtml(_category), () => CanExportBracket);
        }

        public Category Category => _category;
        public string? ApiStatus { get; }
        public bool IsEditable => ApiStatus is null;
        public bool HasApiStatus => !IsEditable;
        public bool CanExportBracket => BracketPrintExport.CanExport(_category);

        public string Name => _category.Name;
        public int ParticipantCount => _category.Participants.Count;
        public string CategoryTypeDisplay => _category is TeamCategory ? "Team Kata" : _category.CategoryType.ToString();
        public string SexDisplay => _category.Sex.ToString();
        public bool HasBracketWinner =>
            _category.CategoryType.UsesMatchBracket()
            && _category.IsFinished
            && _category.BracketMatches.Any()
            && _category.BracketMatches[0].WinnerId.HasValue;

        public string BracketWinnerDisplay
        {
            get
            {
                if (!HasBracketWinner)
                {
                    return string.Empty;
                }

                var winnerId = _category.BracketMatches[0].WinnerId!.Value;
                var winner = _category.Participants.FirstOrDefault(p => p.Id == winnerId);
                return winner != null ? $"Zwyciezca: {winner.FullName}" : "Zwyciezca: ---";
            }
        }

        public string AgeRangeDisplay
        {
            get
            {
                if (_category.MinAge.HasValue && _category.MaxAge.HasValue)
                {
                    if (_category.MinAge == _category.MaxAge)
                        return $"{_category.MinAge} lat";
                    return $"{_category.MinAge}-{_category.MaxAge} lat";
                }
                return "Brak";
            }
        }

        private bool _isExpanded;
        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                _isExpanded = value;
                OnPropertyChanged();
            }
        }

        public ICommand MergeCommand { get; }
        public ICommand RenameCommand { get; }
        public ICommand RemoveParticipantCommand { get; }
        public ICommand StartCompetitionCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand InitializeBracketCommand { get; }
        public ICommand ViewResultsCommand { get; }
        public ICommand ExportBracketCommand { get; }

        private void RequestMerge()
        {
            _mergeRequestCallback?.Invoke(this);
        }

        private void RenameCategory()
        {
            var newName = _dialogService.ShowTextInput("Zmiana nazwy kategorii", "Podaj nowa nazwe kategorii:", _category.Name);
            if (newName == null)
            {
                return;
            }

            newName = newName.Trim();
            if (string.IsNullOrWhiteSpace(newName))
            {
                _dialogService.ShowMessage("Nazwa kategorii nie moze byc pusta.", "Bledna nazwa", DialogButtons.Ok, DialogIcon.Warning);
                return;
            }

            _category.Name = newName;
            Refresh();
        }

        private void RemoveParticipant(object? parameter)
        {
            if (parameter is Participant participant)
            {
                _category.Participants.Remove(participant);
                OnPropertyChanged(nameof(ParticipantCount));
                Refresh();
            }
        }

        private bool CanDelete()
        {
            // Can delete if category hasn't started or is empty
            return !_category.IsFinished;
        }

        private void RequestDelete()
        {
            _deleteRequestCallback?.Invoke(this);
        }

        private bool CanInitializeBracket()
        {
            // Can initialize bracket if:
            // 1. Category has at least 2 participants
            // 2. Category is a bracket-style category (ShobuSanbonCategory or has bracket matches)
            // 3. Bracket hasn't been initialized yet (no matches)
            // 4. Category hasn't finished
            return _category.Participants.Count >= 2 && 
                   _category.BracketMatches.Count == 0 && 
                   !_category.IsFinished;
        }

        private void InitializeBracket()
        {
            try
            {
                if (_category.CategoryType.UsesMatchBracket())
                    CompetitionManagerViewModel.InitializeTimedBracket(_category);
                else
                    _category.Participants.OrderBy(p => p.Id);
                _dialogService.ShowMessage(
                    $"Drabinka została zainicjalizowana!\n\n" +
                    $"Kategoria: {_category.Name}\n" +
                    $"Liczba zawodników: {_category.Participants.Count}\n" +
                    $"Liczba meczy: {_category.BracketMatches.Count}",
                    "Sukces",
                    DialogButtons.Ok,
                    DialogIcon.Information);

                Refresh();
            }
            catch (Exception ex)
            {
                _dialogService.ShowMessage(
                    $"Błąd podczas inicjalizacji drabinki:\n{ex.Message}",
                    "Błąd",
                    DialogButtons.Ok,
                    DialogIcon.Error);
            }
        }

        public void Refresh()
        {
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(ParticipantCount));
            OnPropertyChanged(nameof(CategoryTypeDisplay));
            OnPropertyChanged(nameof(SexDisplay));
            OnPropertyChanged(nameof(AgeRangeDisplay));
            OnPropertyChanged(nameof(HasBracketWinner));
            OnPropertyChanged(nameof(CanExportBracket));
            OnPropertyChanged(nameof(BracketWinnerDisplay));
            OnPropertyChanged(nameof(Category));
        }

        private bool CanStartCompetition()
        {
            return _category.Participants.Count >= 2 && !_category.IsFinished;
        }

        private bool CanViewResults()
        {
            // Can view results if category is finished and has saved results
            return _category.IsFinished && (_category is TeamCategory teamCategory
                ? teamCategory.TeamResults.Count > 0
                : _category.FinalResults?.Count > 0 || _category.JudgingScores.Any() || CanExportBracket);
        }

        private void ViewResults()
        {
            // Create a competition manager with saved results
            var competitionManager = new IndividualCompetitionManagerViewModel(_category, _windowService, _uiScheduler);
            
            if (_category is not TeamCategory)
            {
                // Load saved rankings if available, otherwise source from raw judging scores.
                var sourceResults = _category.FinalResults.Any() ? _category.FinalResults : BuildResultsFromJudgingScores();
                foreach (var result in sourceResults)
                    competitionManager.Results.Add(result);
            }

            var resultsViewModel = new ResultsViewModel(competitionManager, _dialogService);
            _windowService.ShowDialog(resultsViewModel, new WindowOptions
            {
                Title = $"Wyniki - {_category.Name}",
                Width = 800,
                Height = 600
            });
        }

        private List<ParticipantResult> BuildResultsFromJudgingScores()
        {
            var results = new List<ParticipantResult>();

            foreach (var (scores, participantId) in _category.JudgingScores)
            {
                var participant = _category.Participants.FirstOrDefault(p => p.Id == participantId);
                if (participant == null)
                {
                    continue;
                }

                var scoreCalculation = JudgingScoreCalculator.CalculateFinalScore(scores);

                results.Add(new ParticipantResult
                {
                    Participant = participant,
                    Score = scoreCalculation.FinalScore,
                    JudgeScores = new List<decimal>(scores),
                    DiscardedJudgeScoreIndexes = scoreCalculation.DiscardedScoreIndexes
                });
            }

            return results;
        }

        private void StartCompetition()
        {
            if (_category.CategoryType.UsesMatchBracket() || _category is ShobuSanbonCategory)
            {
                StartBracketCompetition();
            }
            else
            {
                StartIndividualCompetition();
            }
        }

        internal IWindowHandle OpenApiJudge(IndividualJudgeDraft? draft, TeamJudgeDraft? teamDraft,
            Action<IndividualJudgeDraft?, TeamJudgeDraft?> checkpoint) =>
            _category.CategoryType.UsesMatchBracket()
                ? StartBracketCompetition(() => checkpoint(null, null))
                : _category is TeamCategory
                    ? StartIndividualCompetition(teamDraft: teamDraft ?? TeamJudgeDraft.Empty, checkpoint: checkpoint)
                    : StartIndividualCompetition(draft ?? IndividualJudgeDraft.Empty, checkpoint: checkpoint);

        private IWindowHandle StartBracketCompetition(Action? onClosed = null)
        {
            var competitionManager = new CompetitionManagerViewModel(_category, _dialogService, preserveBracket: onClosed is not null);
            var scoreboardViewModel = new ScoreboardViewModel(competitionManager);
            var judgeViewModel = new ScoreboardJudgeViewModel(competitionManager, _dialogService, scoreboardViewModel);

            _windowService.ShowOrUpdate(PublicCompetitionDisplayKey, scoreboardViewModel, new WindowOptions
            {
                Title = $"Tablica wynikow - {_category.Name}",
                Width = 1200,
                Height = 800,
                SizeState = WindowSizeState.Maximized,
                FullScreenMonitor = WindowMonitor.SecondaryIfAvailable
            }, (_, _) => Refresh());

            var judgeHandle = _windowService.Show(judgeViewModel, new WindowOptions
            {
                Title = $"Panel sedziowski - {_category.Name}",
                Width = 800,
                Height = 600,
                FullScreenMonitor = WindowMonitor.Primary
            });

            judgeHandle.Closed += (_, _) =>
            {
                scoreboardViewModel.StopTimer();
                Refresh();
            };
            if (onClosed is not null)
                AttachCheckpoint(judgeHandle, () =>
                {
                    scoreboardViewModel.RefreshClock();
                    onClosed();
                });
            return judgeHandle;
        }

        private IWindowHandle StartIndividualCompetition(
            IndividualJudgeDraft? draft = null, TeamJudgeDraft? teamDraft = null,
            Action<IndividualJudgeDraft?, TeamJudgeDraft?>? checkpoint = null)
        {
            var competitionManager = new IndividualCompetitionManagerViewModel(_category, _windowService, _uiScheduler);
            if (draft is not null)
                competitionManager.RestoreDraft(draft);
            if (teamDraft is not null)
                competitionManager.RestoreTeamDraft(teamDraft);
            var scoreboardViewModel = new IndividualScoreboardViewModel(competitionManager);
            var judgeViewModel = new IndividualJudgeViewModel(competitionManager, _windowService, _dialogService);

            _windowService.ShowOrUpdate(PublicCompetitionDisplayKey, scoreboardViewModel, new WindowOptions
            {
                Title = $"Tablica wynikow - {_category.Name}",
                Width = 1200,
                Height = 800,
                SizeState = WindowSizeState.Maximized,
                FullScreenMonitor = WindowMonitor.SecondaryIfAvailable
            }, (_, _) => Refresh());

            var judgeHandle = _windowService.Show(judgeViewModel, new WindowOptions
            {
                Title = $"Panel sedziowski - {_category.Name}",
                Width = 900,
                Height = 700,
                FullScreenMonitor = WindowMonitor.Primary
            });
            if (checkpoint is not null)
                AttachCheckpoint(judgeHandle, () =>
                {
                    if (competitionManager.IsTeamKata)
                        checkpoint(null, competitionManager.CaptureTeamDraft());
                    else
                        checkpoint(competitionManager.CaptureDraft(), null);
                });
            return judgeHandle;
        }

        private static void AttachCheckpoint(IWindowHandle handle, Action save)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (_, _) => save();
            handle.Closed += (_, _) =>
            {
                timer.Stop();
                save();
            };
            save();
            timer.Start();
        }
    }


}
