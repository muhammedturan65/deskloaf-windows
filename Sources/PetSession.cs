using System;

namespace DeskLoaf
{
    public sealed class PetSession
    {
        private const double ManualIdleHold = 90.0;
        private const double WakeSettle = 2.0;
        private const double Epsilon = 1e-6;

        public readonly PetPlayer Player;
        private readonly BehaviorScheduler _scheduler;
        private double? _wait;
        private bool _stretchAfterWake = false;
        private double _activeTime = 0;
        private Activity? _manualActivity;
        private bool _autonomous;
        private ActivityLevel _level;
        private bool _paused = false;
        private bool _hidden = false;

        public PetSession(PetPlayer player, BehaviorScheduler scheduler, bool autonomous, ActivityLevel level)
        {
            Player = player;
            _scheduler = scheduler;
            _autonomous = autonomous;
            _level = level;
            Reconcile();
        }

        public double ActiveTime { get { return _activeTime; } }
        public Activity? ManualActivity { get { return _manualActivity; } }
        public bool Autonomous { get { return _autonomous; } }
        public ActivityLevel Level { get { return _level; } }

        public bool Paused
        {
            get { return _paused; }
            set { _paused = value; ResumeIfVisible(); }
        }

        public bool Hidden
        {
            get { return _hidden; }
            set { _hidden = value; ResumeIfVisible(); }
        }

        public bool IsSuspended { get { return _paused || _hidden; } }

        public double? NextUpdate
        {
            get
            {
                if (IsSuspended) return null;
                double waitVal = (_wait.HasValue && _wait.Value > 0) ? _wait.Value : double.PositiveInfinity;
                return Math.Min(Math.Max(0.016, Player.NextUpdate), waitVal);
            }
        }

        public void Select(Activity activity)
        {
            if (!Player.Supports(activity)) return;
            ClearWait();
            _manualActivity = activity;
            if (activity.Kind == ActivityKind.Yawn) _scheduler.RecordYawn(_activeTime);
            Player.Select(activity, null, !IsSuspended);
            Reconcile();
        }

        public void TriggerNextNow()
        {
            if (IsSuspended || Player.IsDemo) return;
            _manualActivity = null;
            if (!_autonomous) _autonomous = true;
            if (Player.IsSeated || Player.IsLoafing || Player.IsSleeping)
            {
                _wait = 0;
                Reconcile();
            }
        }

        public void TriggerPetReaction()
        {
            if (IsSuspended || Player.IsDemo) return;
            if (Player.IsSleeping || Player.IsLoafing) Select(Activity.Seated);
            else if (Player.IsSeated)
            {
                if (Player.Supports(Activity.Stretch)) Select(Activity.Stretch);
                else if (Player.Supports(Activity.Yawn)) Select(Activity.Yawn);
            }
        }

        public void ToggleDemo()
        {
            ClearWait();
            _manualActivity = null;
            Player.ToggleDemo(!IsSuspended);
            Reconcile();
        }

        public void SetAutonomous(bool enabled)
        {
            _autonomous = enabled;
            ClearWait();
            _manualActivity = null;
            Player.Select(Activity.Seated, null, !IsSuspended);
            Reconcile();
        }

        public void SetLevel(ActivityLevel level)
        {
            _level = level;
            if (_autonomous && !Player.IsDemo && !_manualActivity.HasValue && Player.IsSeated && !_stretchAfterWake)
            {
                _wait = _scheduler.SeatedDelay(level);
            }
        }

        public void Advance(double delta)
        {
            if (IsSuspended || delta <= 0) return;
            double remaining = delta;
            int guard = 0;
            while (remaining > 1e-9 && guard++ < 500)
            {
                double cycleLimit = Player.TimeToCycleEnd > 1e-9 ? Player.TimeToCycleEnd : 0.016;
                double waitLimit = (_wait.HasValue && _wait.Value > 1e-9) ? _wait.Value : double.PositiveInfinity;
                double step = Math.Min(remaining, Math.Min(cycleLimit, waitLimit));
                if (step <= 0) break;

                Player.Advance(step);
                _activeTime += step;
                remaining -= step;
                if (_wait.HasValue) _wait = Math.Max(0.0, _wait.Value - step);
                Reconcile();
            }
        }

        private void ClearWait()
        {
            _wait = null;
            _stretchAfterWake = false;
        }

        private void ResumeIfVisible()
        {
            if (IsSuspended) return;
            Player.ApplyPendingActivity();
            Reconcile();
        }

        private void Reconcile()
        {
            if (IsSuspended || !_autonomous || Player.IsDemo) return;

            if (_manualActivity.HasValue)
            {
                Activity manual = _manualActivity.Value;
                if ((manual.Kind == ActivityKind.Seated && Player.IsSeated) ||
                    (manual.Kind == ActivityKind.Sleep && Player.IsSleeping))
                {
                    if (!_wait.HasValue) _wait = ManualIdleHold;
                    if (_wait.Value > Epsilon) return;
                    Player.Select(Activity.Seated, null, true);
                }
                else if (manual.Kind == ActivityKind.Loaf && Player.IsLoafing)
                {
                    if (!_wait.HasValue) _wait = ManualIdleHold;
                    if (_wait.Value > Epsilon) return;
                    Player.Select(Activity.Seated, null, true);
                }
                else if (manual.Kind == ActivityKind.Walk || manual.Kind == ActivityKind.Yawn || manual.Kind == ActivityKind.Stretch)
                {
                    if (!Player.IsSeated) return;
                }
                else
                {
                    return;
                }
                _manualActivity = null;
                _wait = null;
            }

            if (Player.IsSleeping)
            {
                if (!_wait.HasValue)
                {
                    double cycle = Math.Max(0.1, Player.TimeToCycleEnd);
                    double limit = Math.Max(1.0, Math.Floor(_scheduler.Profile.SleepSeconds.Max / cycle));
                    double cycles = Math.Max(1.0, Math.Min(limit, Math.Ceiling(_scheduler.SleepDelay(_level) / cycle)));
                    _wait = cycles * cycle;
                }
                if (_wait.Value <= Epsilon)
                {
                    _wait = null;
                    ScheduledAction chosen = _scheduler.Choose(_activeTime, "sleep", Player.X,
                        Player.HorizontalRange, Player.WalkStride(Direction.Right), Player.WalkStride(Direction.Left));
                    if (chosen != null && chosen.Kind == ScheduledAction.ActionKind.Loaf)
                    {
                        _scheduler.RecordRest("sleep");
                        Player.Select(Activity.Loaf, null, true);
                    }
                    else
                    {
                        _scheduler.RecordRest("sleep");
                        _stretchAfterWake = _scheduler.ShouldStretchAfterWake();
                        Player.Select(Activity.Seated, null, true);
                    }
                }
                return;
            }

            if (Player.IsLoafing)
            {
                if (!_wait.HasValue) _wait = _scheduler.LoafDelay(_level);
                if (_wait.Value > Epsilon) return;
                _wait = null;
                _scheduler.RecordRest("loaf");
                ScheduledAction chosen = _scheduler.Choose(_activeTime, "loaf", Player.X,
                    Player.HorizontalRange, Player.WalkStride(Direction.Right), Player.WalkStride(Direction.Left));
                if (chosen != null && chosen.Kind == ScheduledAction.ActionKind.Sleep)
                {
                    Player.Select(Activity.Sleep, null, true);
                }
                else
                {
                    Player.Select(Activity.Seated, null, true);
                }
                return;
            }

            if (!Player.IsSeated) return;
            if (!_wait.HasValue)
            {
                _wait = _stretchAfterWake ? WakeSettle : _scheduler.SeatedDelay(_level);
            }
            if (_wait.Value > Epsilon) return;

            _wait = null;
            if (_stretchAfterWake)
            {
                _stretchAfterWake = false;
                Player.Select(Activity.Stretch, null, true);
                return;
            }

            ScheduledAction next = _scheduler.Choose(_activeTime, "seated", Player.X,
                Player.HorizontalRange, Player.WalkStride(Direction.Right), Player.WalkStride(Direction.Left));
            if (next == null)
            {
                _wait = _scheduler.SeatedDelay(_level);
                return;
            }
            switch (next.Kind)
            {
                case ScheduledAction.ActionKind.Walk:
                    Player.Select(Activity.Walk(next.WalkDirection), next.WalkDestination, true);
                    break;
                case ScheduledAction.ActionKind.Sleep:
                    _scheduler.RecordRest("seated");
                    Player.Select(Activity.Sleep, null, true);
                    break;
                case ScheduledAction.ActionKind.Loaf:
                    _scheduler.RecordRest("seated");
                    Player.Select(Activity.Loaf, null, true);
                    break;
                case ScheduledAction.ActionKind.Seated:
                    Player.Select(Activity.Seated, null, true);
                    break;
                case ScheduledAction.ActionKind.Yawn:
                    Player.Select(Activity.Yawn, null, true);
                    break;
            }
        }
    }

    public static class PlaybackClock
    {
        public static double Elapsed(double previous, double now, double scheduledDelay)
        {
            double elapsed = now - previous;
            return (elapsed >= 0 && elapsed <= scheduledDelay + 0.5) ? elapsed : 0;
        }
    }
}
