using System;
using System.Windows.Threading;
using KarateTournamentApp.Models;

namespace KarateTournamentApp.ViewModels
{
    /// <summary>
    /// ViewModel for public scoreboard display
    /// </summary>
    public class ScoreboardViewModel : ViewModelBase
    {
        private readonly CompetitionManagerViewModel _competitionManager;
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
        private readonly TimeProvider _clock;
        private ShobuSanbonMatch? _runningMatch;
        private long _startedAt;
        private double _startingSeconds;

        public CompetitionManagerViewModel CompetitionManager => _competitionManager;

        public string CategoryName => _competitionManager.Category.Name;

        public string AkaName => _competitionManager.AkaParticipant?.FullName ?? "---";
        public string ShiroName => _competitionManager.ShiroParticipant?.FullName ?? "---";

        public int AkaScore => _competitionManager.CurrentMatch?.AkaScore ?? 0;
        public int ShiroScore => _competitionManager.CurrentMatch?.ShiroScore ?? 0;

        public string TimeDisplay
        {
            get
            {
                if (_competitionManager.CurrentMatch is ShobuSanbonMatch shobuMatch)
                {
                    return FormatTime(shobuMatch.TimeRemaining);
                }
                return "";
            }
        }

        public int AkaAtenai => _competitionManager.CurrentMatch is ShobuSanbonMatch shobuMatch 
            ? shobuMatch.AtenaiAka : 0;

        public int AkaChukoku => _competitionManager.CurrentMatch is ShobuSanbonMatch shobuMatch
            ? shobuMatch.ChukokuAka : 0;

        public int ShiroAtenai => _competitionManager.CurrentMatch is ShobuSanbonMatch shobuMatch 
            ? shobuMatch.AtenaiShiro : 0;

        public int ShiroChukoku => _competitionManager.CurrentMatch is ShobuSanbonMatch shobuMatch
            ? shobuMatch.ChukokuShiro : 0;

        public bool AkaHansoku => AkaAtenai >= 3 || AkaChukoku >= 4;
        public bool ShiroHansoku => ShiroAtenai >= 3 || ShiroChukoku >= 4;

        public bool UsesMatchBracket => _competitionManager.UsesMatchBracket;
        public bool IsTimerRunning => _runningMatch is { IsRunning: true };

        public ScoreboardViewModel(CompetitionManagerViewModel competitionManager)
            : this(competitionManager, TimeProvider.System)
        {
        }

        internal ScoreboardViewModel(CompetitionManagerViewModel competitionManager, TimeProvider clock)
        {
            _competitionManager = competitionManager;
            _clock = clock;
            _timer.Tick += (_, _) => RefreshClock();

            _competitionManager.PropertyChanged += (_, _) =>
            {
                if (_runningMatch is { } match
                    && (!ReferenceEquals(match, _competitionManager.CurrentMatch) || !match.IsRunning))
                    ClearTimer();
                RefreshAll();
            };
        }

        internal static string FormatTime(double remaining)
        {
            var displaySeconds = (int)Math.Ceiling(remaining);
            return $"{displaySeconds / 60:D2}:{displaySeconds % 60:D2}";
        }

        internal void RefreshClock()
        {
            if (_runningMatch is not { IsRunning: true } match)
                return;

            match.TimeRemaining = Math.Max(0, _startingSeconds - _clock.GetElapsedTime(_startedAt).TotalSeconds);
            if (match.TimeRemaining == 0)
                ClearTimer();
            OnPropertyChanged(nameof(TimeDisplay));
        }

        public void StartTimer()
        {
            if (IsTimerRunning || _competitionManager.CurrentMatch is not ShobuSanbonMatch
                { IsFinished: false, TimeRemaining: > 0 } match)
                return;

            _runningMatch = match;
            _startedAt = _clock.GetTimestamp();
            _startingSeconds = match.TimeRemaining;
            match.IsRunning = true;
            _timer.Start();
            OnPropertyChanged(nameof(IsTimerRunning));
        }

        public void StopTimer()
        {
            RefreshClock();
            ClearTimer();
            OnPropertyChanged(nameof(TimeDisplay));
        }

        private void ClearTimer()
        {
            _timer.Stop();
            if (_runningMatch is not { } match)
                return;
            _runningMatch = null;
            match.IsRunning = false;
            OnPropertyChanged(nameof(IsTimerRunning));
        }

        private void RefreshAll()
        {
            OnPropertyChanged(nameof(AkaName));
            OnPropertyChanged(nameof(ShiroName));
            OnPropertyChanged(nameof(AkaScore));
            OnPropertyChanged(nameof(ShiroScore));
            OnPropertyChanged(nameof(AkaAtenai));
            OnPropertyChanged(nameof(AkaChukoku));
            OnPropertyChanged(nameof(ShiroAtenai));
            OnPropertyChanged(nameof(ShiroChukoku));
            OnPropertyChanged(nameof(AkaHansoku));
            OnPropertyChanged(nameof(ShiroHansoku));
            OnPropertyChanged(nameof(TimeDisplay));
            OnPropertyChanged(nameof(UsesMatchBracket));
        }
    }
}
