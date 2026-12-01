using System.Windows.Input;
using KarateTournamentApp.Models;
using KarateTournamentApp.Commands;
using KarateTournamentApp.Services;
using KarateTournamentApp.Services.Dialogs;

namespace KarateTournamentApp.ViewModels
{
    /// <summary>
    /// ViewModel for judge control panel
    /// </summary>
    public class ScoreboardJudgeViewModel : ViewModelBase
    {
        private readonly CompetitionManagerViewModel _competitionManager;
        private readonly ScoreboardViewModel _scoreboardViewModel;
        private readonly IDialogService _dialogService;
        private const int MaxManualTimeInSeconds = 600;

        public CompetitionManagerViewModel CompetitionManager => _competitionManager;

        public string CategoryName => _competitionManager.Category.Name;
        public string AkaName => _competitionManager.AkaParticipant?.FullName ?? "---";
        public string ShiroName => _competitionManager.ShiroParticipant?.FullName ?? "---";
        public bool UsesMatchBracket => _competitionManager.UsesMatchBracket;
        public string BracketControlsTitle => _competitionManager.Category.CategoryType == CategoryType.Grappling
            ? "Kontrola Grapplingu" : "Kontrola Shobu Sanbon";
        public int AkaScore => _competitionManager.CurrentMatch?.AkaScore ?? 0;
        public int ShiroScore => _competitionManager.CurrentMatch?.ShiroScore ?? 0;
        public int AkaAtenai => _competitionManager.CurrentMatch is ShobuSanbonMatch akaMatch ? akaMatch.AtenaiAka : 0;
        public int ShiroAtenai => _competitionManager.CurrentMatch is ShobuSanbonMatch shiroMatch ? shiroMatch.AtenaiShiro : 0;
        public int AkaChukoku => _competitionManager.CurrentMatch is ShobuSanbonMatch akaPenaltyMatch ? akaPenaltyMatch.ChukokuAka : 0;
        public int ShiroChukoku => _competitionManager.CurrentMatch is ShobuSanbonMatch shiroPenaltyMatch ? shiroPenaltyMatch.ChukokuShiro : 0;

        // Timed match controls
        public ICommand AddAkaPointCommand { get; }
        public ICommand AddShiroPointCommand { get; }
        public ICommand RemoveAkaPointCommand { get; }
        public ICommand RemoveShiroPointCommand { get; }
        public ICommand AddAkaAtenaiCommand { get; }
        public ICommand RemoveAkaAtenaiCommand { get; }
        public ICommand AddShiroAtenaiCommand { get; }
        public ICommand RemoveShiroAtenaiCommand { get; }
        public ICommand AddAkaChukokuCommand { get; }
        public ICommand RemoveAkaChukokuCommand { get; }
        public ICommand AddShiroChukokuCommand { get; }
        public ICommand RemoveShiroChukokuCommand { get; }
        public ICommand ToggleTimerCommand { get; }
        public ICommand ResetTimerCommand { get; }
        public ICommand SetTimeCommand { get; }
        public ICommand FinishMatchCommand { get; }
        public ICommand NextMatchCommand { get; }
        public ICommand ExportBracketCommand { get; }

        public bool IsTimerRunning => _competitionManager.CurrentMatch is ShobuSanbonMatch match && match.IsRunning;

        public string TimerToggleText => IsTimerRunning ? "Stop" : "Start";

        public string TimeDisplay
        {
            get
            {
                if (_scoreboardViewModel != null)
                {
                    return _scoreboardViewModel.TimeDisplay;
                }

                if (_competitionManager.CurrentMatch is ShobuSanbonMatch shobuMatch)
                {
                    return ScoreboardViewModel.FormatTime(shobuMatch.TimeRemaining);
                }

                return "--:--";
            }
        }

        private string _timeInput;
        public string TimeInput
        {
            get => _timeInput;
            set
            {
                _timeInput = value;
                OnPropertyChanged();
            }
        }

        public ScoreboardJudgeViewModel(CompetitionManagerViewModel competitionManager, IDialogService dialogService, ScoreboardViewModel scoreboardViewModel = null)
        {
            _competitionManager = competitionManager;
            _dialogService = dialogService ?? throw new System.ArgumentNullException(nameof(dialogService));
            _scoreboardViewModel = scoreboardViewModel;

            // Initialize commands
            AddAkaPointCommand = new RelayCommand(o => AddPoint(true, 1));
            AddShiroPointCommand = new RelayCommand(o => AddPoint(false, 1));
            RemoveAkaPointCommand = new RelayCommand(o => AddPoint(true, -1));
            RemoveShiroPointCommand = new RelayCommand(o => AddPoint(false, -1));

            AddAkaAtenaiCommand = new RelayCommand(o => AddPenalty(true, PenaltyType.Atenai, 1));
            RemoveAkaAtenaiCommand = new RelayCommand(o => AddPenalty(true, PenaltyType.Atenai, -1));
            AddShiroAtenaiCommand = new RelayCommand(o => AddPenalty(false, PenaltyType.Atenai, 1));
            RemoveShiroAtenaiCommand = new RelayCommand(o => AddPenalty(false, PenaltyType.Atenai, -1));
            AddAkaChukokuCommand = new RelayCommand(o => AddPenalty(true, PenaltyType.Chukoku, 1));
            RemoveAkaChukokuCommand = new RelayCommand(o => AddPenalty(true, PenaltyType.Chukoku, -1));
            AddShiroChukokuCommand = new RelayCommand(o => AddPenalty(false, PenaltyType.Chukoku, 1));
            RemoveShiroChukokuCommand = new RelayCommand(o => AddPenalty(false, PenaltyType.Chukoku, -1));

            ToggleTimerCommand = new RelayCommand(o => ToggleTimer());
            ResetTimerCommand = new RelayCommand(o => ResetTimer());
            SetTimeCommand = new RelayCommand(SetTime, CanSetTime);

            var finishMatch = _competitionManager.FinishMatchCommand;
            FinishMatchCommand = new RelayCommand(parameter =>
            {
                _scoreboardViewModel?.RefreshClock();
                finishMatch.Execute(parameter);
            }, finishMatch.CanExecute);
            NextMatchCommand = _competitionManager.NextMatchCommand;
            ExportBracketCommand = PrintHtmlDocument.ExportCommand(_dialogService, "drabinka.html",
                () => BracketPrintExport.CreateHtml(_competitionManager.Category), () => BracketPrintExport.CanExport(_competitionManager.Category));

            // Subscribe to changes
            _competitionManager.PropertyChanged += (s, e) => RefreshAll();
            if (_scoreboardViewModel != null)
            {
                _scoreboardViewModel.PropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == nameof(ScoreboardViewModel.TimeDisplay))
                    {
                        OnPropertyChanged(nameof(TimeDisplay));
                    }
                    else if (e.PropertyName == nameof(ScoreboardViewModel.IsTimerRunning))
                    {
                        OnPropertyChanged(nameof(IsTimerRunning));
                        OnPropertyChanged(nameof(TimerToggleText));
                    }
                };
            }
        }

        private void AddPoint(bool isAka, int points)
        {
            _scoreboardViewModel?.RefreshClock();
            _competitionManager.UpdateMatchScore(isAka, points);
            RefreshAll();
        }

        private void AddPenalty(bool isAka, PenaltyType penaltyType, int change)
        {
            _scoreboardViewModel?.RefreshClock();
            _competitionManager.UpdatePenalty(isAka, penaltyType, change);
            RefreshAll();
        }

        private void ToggleTimer()
        {
            if (IsTimerRunning)
            {
                StopTimer();
            }
            else
            {
                StartTimer();
            }
        }

        private void StartTimer()
        {
            _scoreboardViewModel?.StartTimer();
            RefreshAll();
        }

        private void StopTimer()
        {
            _scoreboardViewModel?.StopTimer();
            RefreshAll();
        }

        private void ResetTimer()
        {
            if (_competitionManager.CurrentMatch is ShobuSanbonMatch shobuMatch)
            {
                shobuMatch.TimeRemaining = 180;
                shobuMatch.IsRunning = false;
                _scoreboardViewModel?.StopTimer();
                RefreshAll();
            }
        }

        private bool CanSetTime(object? parameter) => _competitionManager.CurrentMatch is ShobuSanbonMatch
            && (parameter is string || !string.IsNullOrWhiteSpace(TimeInput));

        private void SetTime(object? parameter)
        {
            var input = parameter as string ?? TimeInput;
            if (_competitionManager.CurrentMatch is not ShobuSanbonMatch match || string.IsNullOrWhiteSpace(input))
                return;

            if (!TryParseTime(input, out var seconds))
            {
                _dialogService.ShowMessage(
                    "Podaj czas od 0 do 600 sekund lub w formacie MM:SS, maksymalnie 10:00.",
                    "Nieprawidłowy czas", DialogButtons.Ok, DialogIcon.Warning);
                return;
            }

            match.TimeRemaining = seconds;
            match.IsRunning = false;
            _scoreboardViewModel?.StopTimer();
            TimeInput = string.Empty;
            RefreshAll();
        }

        private static bool TryParseTime(string input, out double seconds)
        {
            if (!double.TryParse(input, out seconds))
            {
                var parts = input.Split(':');
                if (parts.Length != 2 || !int.TryParse(parts[0], out var minutes) || minutes < 0
                    || !int.TryParse(parts[1], out var secondsPart) || secondsPart is < 0 or >= 60)
                    return false;
                seconds = minutes * 60d + secondsPart;
            }
            return seconds is >= 0 and <= MaxManualTimeInSeconds;
        }

        private void RefreshAll()
        {
            OnPropertyChanged(nameof(AkaName));
            OnPropertyChanged(nameof(ShiroName));
            OnPropertyChanged(nameof(CategoryName));
            OnPropertyChanged(nameof(UsesMatchBracket));
            OnPropertyChanged(nameof(AkaScore));
            OnPropertyChanged(nameof(ShiroScore));
            OnPropertyChanged(nameof(AkaAtenai));
            OnPropertyChanged(nameof(ShiroAtenai));
            OnPropertyChanged(nameof(AkaChukoku));
            OnPropertyChanged(nameof(ShiroChukoku));
            OnPropertyChanged(nameof(IsTimerRunning));
            OnPropertyChanged(nameof(TimerToggleText));
            OnPropertyChanged(nameof(TimeDisplay));
        }
    }
}
