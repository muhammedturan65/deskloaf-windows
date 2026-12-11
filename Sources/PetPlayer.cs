using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;

namespace DeskLoaf
{
    public enum Direction
    {
        Left,
        Right
    }

    public enum ActivityKind
    {
        Seated,
        Loaf,
        Walk,
        Sleep,
        Stretch,
        Yawn
    }

    public struct Activity : IEquatable<Activity>
    {
        public ActivityKind Kind;
        public Direction WalkDirection;

        public static readonly Activity Seated = new Activity(ActivityKind.Seated, Direction.Right);
        public static readonly Activity Loaf = new Activity(ActivityKind.Loaf, Direction.Right);
        public static readonly Activity Sleep = new Activity(ActivityKind.Sleep, Direction.Right);
        public static readonly Activity Stretch = new Activity(ActivityKind.Stretch, Direction.Right);
        public static readonly Activity Yawn = new Activity(ActivityKind.Yawn, Direction.Right);

        public static Activity Walk(Direction dir)
        {
            return new Activity(ActivityKind.Walk, dir);
        }

        private Activity(ActivityKind kind, Direction dir)
        {
            Kind = kind;
            WalkDirection = dir;
        }

        public bool Equals(Activity other)
        {
            if (Kind != other.Kind) return false;
            if (Kind == ActivityKind.Walk) return WalkDirection == other.WalkDirection;
            return true;
        }

        public override bool Equals(object obj)
        {
            if (!(obj is Activity)) return false;
            return Equals((Activity)obj);
        }

        public override int GetHashCode()
        {
            return ((int)Kind * 397) ^ (Kind == ActivityKind.Walk ? (int)WalkDirection : 0);
        }

        public static bool operator ==(Activity a, Activity b) { return a.Equals(b); }
        public static bool operator !=(Activity a, Activity b) { return !a.Equals(b); }
    }

    public sealed class PetCapabilities
    {
        public bool WalkTransitions;
        public bool Sleep;
        public bool Loaf;
        public bool SleepLoaf;
        public bool Stretch;
        public bool Yawn;
    }

    public sealed class PetPlayer
    {
        private enum PhaseKind
        {
            Seated, Stand, Walk, Sit,
            SeatedToLoaf, Loaf, LoafToSeated, LoafToSleep, SleepingToLoaf,
            LieDown, Sleeping, WakeUp, Stretch, Yawn
        }

        private struct Phase : IEquatable<Phase>
        {
            public PhaseKind Kind;
            public Direction Dir;

            public Phase(PhaseKind kind, Direction dir)
            {
                Kind = kind;
                Dir = dir;
            }

            public static readonly Phase Seated = new Phase(PhaseKind.Seated, Direction.Right);
            public static readonly Phase SeatedToLoaf = new Phase(PhaseKind.SeatedToLoaf, Direction.Right);
            public static readonly Phase Loaf = new Phase(PhaseKind.Loaf, Direction.Right);
            public static readonly Phase LoafToSeated = new Phase(PhaseKind.LoafToSeated, Direction.Right);
            public static readonly Phase LoafToSleep = new Phase(PhaseKind.LoafToSleep, Direction.Right);
            public static readonly Phase SleepingToLoaf = new Phase(PhaseKind.SleepingToLoaf, Direction.Right);
            public static readonly Phase LieDown = new Phase(PhaseKind.LieDown, Direction.Right);
            public static readonly Phase Sleeping = new Phase(PhaseKind.Sleeping, Direction.Right);
            public static readonly Phase WakeUp = new Phase(PhaseKind.WakeUp, Direction.Right);
            public static readonly Phase Stretch = new Phase(PhaseKind.Stretch, Direction.Right);
            public static readonly Phase Yawn = new Phase(PhaseKind.Yawn, Direction.Right);

            public static Phase Stand(Direction d) { return new Phase(PhaseKind.Stand, d); }
            public static Phase Walk(Direction d) { return new Phase(PhaseKind.Walk, d); }
            public static Phase Sit(Direction d) { return new Phase(PhaseKind.Sit, d); }

            public string ClipId
            {
                get
                {
                    string dirStr = Dir == Direction.Left ? "left" : "right";
                    switch (Kind)
                    {
                        case PhaseKind.Seated: return "seated-idle";
                        case PhaseKind.SeatedToLoaf: return "seated-to-loaf";
                        case PhaseKind.Loaf: return "loaf-idle";
                        case PhaseKind.LoafToSeated: return "loaf-to-seated";
                        case PhaseKind.LoafToSleep: return "loaf-to-sleep";
                        case PhaseKind.SleepingToLoaf: return "sleep-to-loaf";
                        case PhaseKind.Stand: return "stand-" + dirStr;
                        case PhaseKind.Walk: return "walk-" + dirStr;
                        case PhaseKind.Sit: return "sit-" + dirStr;
                        case PhaseKind.LieDown: return "lie-down";
                        case PhaseKind.Sleeping: return "sleeping-idle";
                        case PhaseKind.WakeUp: return "wake-up";
                        case PhaseKind.Stretch: return "stretch";
                        case PhaseKind.Yawn: return "yawn";
                        default: return "seated-idle";
                    }
                }
            }

            public bool Equals(Phase other)
            {
                if (Kind != other.Kind) return false;
                if (Kind == PhaseKind.Stand || Kind == PhaseKind.Walk || Kind == PhaseKind.Sit)
                {
                    return Dir == other.Dir;
                }
                return true;
            }
        }

        private struct BlinkEntry
        {
            public int Index;
            public double End;
            public BlinkEntry(int index, double end) { Index = index; End = end; }
        }

        private readonly SpriteLibrary _library;
        public readonly PetCapabilities Capabilities;
        private readonly List<Activity> _demoActivities;
        private readonly double _walkSpeed;
        private readonly PetRandom _random;
        private Phase _phase = Phase.Seated;
        private double _elapsed = 0;
        private readonly List<BlinkEntry> _blinkCycle = new List<BlinkEntry>();
        private int _walkCycles = 0;
        private int? _demoIndex;
        private double? _walkDestination;

        private Activity _activity = Activity.Seated;
        private double _x = 0;
        private DoubleRange _horizontalRange = new DoubleRange(0, 0);
        private double _pointsPerPixel = 1.0;

        public PetPlayer(SpriteLibrary library, double walkSpeed)
            : this(library, walkSpeed, new PetRandom())
        {
        }

        public PetPlayer(SpriteLibrary library, double walkSpeed, ulong seed)
            : this(library, walkSpeed, new PetRandom(seed))
        {
        }

        private PetPlayer(SpriteLibrary library, double walkSpeed, PetRandom random)
        {
            _library = library;
            _walkSpeed = walkSpeed;
            _random = random;

            HashSet<string> ids = new HashSet<string>(_library.Clips.Keys);
            string[] coreIds = new string[] { "seated-idle", "walk-left", "walk-right" };
            List<string> missing = new List<string>();
            for (int i = 0; i < coreIds.Length; i++)
            {
                if (!ids.Contains(coreIds[i])) missing.Add(coreIds[i]);
            }
            if (missing.Count > 0)
            {
                throw new InvalidDataException("Runtime missing required clips: " + string.Join(", ", missing.ToArray()) + ".");
            }

            bool walkTransitions = IncludesGroup(ids, new string[] { "stand-left", "sit-left", "stand-right", "sit-right" });
            bool sleep = IncludesGroup(ids, new string[] { "sleeping-idle", "lie-down", "wake-up" });
            bool loaf = IncludesGroup(ids, new string[] { "loaf-idle", "seated-to-loaf", "loaf-to-seated" });
            bool sleepLoaf = IncludesGroup(ids, new string[] { "loaf-to-sleep", "sleep-to-loaf" });

            if (sleepLoaf && !(sleep && loaf))
            {
                throw new InvalidDataException("Sleep/loaf transitions require both sleep and loaf support.");
            }

            HashSet<string> loopIds = new HashSet<string>(new string[] {
                "seated-idle", "walk-left", "walk-right", "sleeping-idle", "loaf-idle"
            });
            foreach (KeyValuePair<string, SpriteClip> kv in _library.Clips)
            {
                PlaybackMode expected = loopIds.Contains(kv.Key) ? PlaybackMode.Loop : PlaybackMode.Once;
                if (kv.Value.Playback != expected)
                {
                    throw new InvalidDataException(kv.Key + " playback must be " + expected.ToString().ToLowerInvariant() + ".");
                }
            }

            bool stretch = ids.Contains("stretch");
            bool yawn = ids.Contains("yawn");

            Capabilities = new PetCapabilities();
            Capabilities.WalkTransitions = walkTransitions;
            Capabilities.Sleep = sleep;
            Capabilities.Loaf = loaf;
            Capabilities.SleepLoaf = sleepLoaf;
            Capabilities.Stretch = stretch;
            Capabilities.Yawn = yawn;

            _demoActivities = new List<Activity>();
            if (loaf) _demoActivities.Add(Activity.Loaf);
            _demoActivities.Add(Activity.Walk(Direction.Right));
            _demoActivities.Add(Activity.Walk(Direction.Left));
            if (sleep) _demoActivities.Add(Activity.Sleep);
            if (sleepLoaf)
            {
                _demoActivities.Add(Activity.Loaf);
                _demoActivities.Add(Activity.Sleep);
            }
            if (stretch) _demoActivities.Add(Activity.Stretch);
            if (yawn) _demoActivities.Add(Activity.Yawn);
            _demoActivities.Add(Activity.Seated);

            ResetBlink();
        }

        private static bool IncludesGroup(HashSet<string> ids, string[] group)
        {
            int count = 0;
            for (int i = 0; i < group.Length; i++)
            {
                if (ids.Contains(group[i])) count++;
            }
            if (count == 0) return false;
            if (count != group.Length)
            {
                Array.Sort(group);
                throw new InvalidDataException("Supply all clips in the group: " + string.Join(", ", group) + ".");
            }
            return true;
        }

        public bool IsDemo { get { return _demoIndex.HasValue; } }
        public bool IsSeated { get { return _phase.Kind == PhaseKind.Seated && _activity.Kind == ActivityKind.Seated; } }
        public bool IsLoafing { get { return _phase.Kind == PhaseKind.Loaf && _activity.Kind == ActivityKind.Loaf; } }
        public bool IsSleeping { get { return _phase.Kind == PhaseKind.Sleeping && _activity.Kind == ActivityKind.Sleep; } }
        public string ClipId { get { return _phase.ClipId; } }
        public Activity CurrentActivity { get { return _activity; } }
        public double X { get { return _x; } }
        public DoubleRange HorizontalRange { get { return _horizontalRange; } }

        private SpriteClip CurrentClip { get { return _library.Clips[ClipId]; } }

        public int FrameIndex
        {
            get
            {
                if (_phase.Kind == PhaseKind.Seated)
                {
                    for (int i = 0; i < _blinkCycle.Count; i++)
                    {
                        if (_elapsed < _blinkCycle[i].End) return _blinkCycle[i].Index;
                    }
                }
                return CurrentClip.FrameIndex(_elapsed);
            }
        }

        public BitmapSource Image
        {
            get { return CurrentClip.Frames[FrameIndex].Image; }
        }

        public double TimeToCycleEnd
        {
            get { return CycleDuration - _elapsed; }
        }

        public double NextUpdate
        {
            get
            {
                double boundary = double.PositiveInfinity;
                if (_phase.Kind == PhaseKind.Seated && _blinkCycle.Count > 0)
                {
                    bool found = false;
                    for (int i = 0; i < _blinkCycle.Count; i++)
                    {
                        if (_elapsed < _blinkCycle[i].End)
                        {
                            boundary = _blinkCycle[i].End - _elapsed;
                            found = true;
                            break;
                        }
                    }
                    if (!found) boundary = CurrentClip.TimeToNextFrame(_elapsed);
                }
                else
                {
                    boundary = CurrentClip.TimeToNextFrame(_elapsed);
                }
                if (_phase.Kind == PhaseKind.Walk)
                {
                    return Math.Min(boundary, Math.Min(TimeToCycleEnd, 1.0 / 30.0));
                }
                return Math.Min(boundary, TimeToCycleEnd);
            }
        }

        public double WalkStride(Direction direction)
        {
            string clipId = Phase.Walk(direction).ClipId;
            return _walkSpeed * _pointsPerPixel * _library.Clips[clipId].Duration;
        }

        public void SetStage(DoubleRange range, double scale, double? initialX)
        {
            _horizontalRange = range;
            _pointsPerPixel = scale;
            double rawX = initialX ?? _x;
            _x = Math.Min(Math.Max(rawX, range.Min), range.Max);
            if (_walkDestination.HasValue)
            {
                _walkDestination = Math.Min(Math.Max(_walkDestination.Value, range.Min), range.Max);
            }
        }

        public bool Supports(Activity activity)
        {
            switch (activity.Kind)
            {
                case ActivityKind.Seated:
                case ActivityKind.Walk:
                    return true;
                case ActivityKind.Sleep:
                    return Capabilities.Sleep;
                case ActivityKind.Loaf:
                    return Capabilities.Loaf;
                case ActivityKind.Stretch:
                    return Capabilities.Stretch;
                case ActivityKind.Yawn:
                    return Capabilities.Yawn;
                default:
                    return false;
            }
        }

        public void Select(Activity activity, double? destination, bool routeNow)
        {
            if (!Supports(activity)) return;
            _demoIndex = null;
            _activity = activity;
            _walkDestination = destination;
            if (routeNow) RouteFromRest();
        }

        public void ToggleDemo(bool routeNow)
        {
            if (IsDemo)
            {
                Select(Activity.Seated, null, routeNow);
            }
            else
            {
                _demoIndex = 0;
                _walkDestination = null;
                _activity = _demoActivities[0];
                if (routeNow) RouteFromRest();
            }
        }

        public void ApplyPendingActivity()
        {
            RouteFromRest();
        }

        public void Advance(double delta)
        {
            double remaining = delta;
            int guard = 0;
            while (remaining > 1e-9 && guard++ < 500)
            {
                RouteFromRest();
                double end = CycleDuration;
                if (end - _elapsed <= 1e-9) { FinishCycle(); continue; }
                double step = Math.Min(remaining, end - _elapsed);
                if (_phase.Kind == PhaseKind.Walk)
                {
                    Direction dir = _phase.Dir;
                    double sign = dir == Direction.Left ? -1.0 : 1.0;
                    double edge = dir == Direction.Left ? _horizontalRange.Min : _horizontalRange.Max;
                    double limit = _walkDestination ?? edge;
                    double distance = Math.Max(0, (limit - _x) * sign);
                    double travel = _walkSpeed * _pointsPerPixel * step;
                    _x = Math.Min(Math.Max(_x + sign * Math.Min(distance, travel),
                        _horizontalRange.Min), _horizontalRange.Max);
                    if (distance <= travel + 0.000001 && _activity == Activity.Walk(dir))
                    {
                        FinishWalkRequest();
                    }
                }
                remaining -= step;
                if (step >= end - _elapsed)
                {
                    FinishCycle();
                }
                else
                {
                    _elapsed += step;
                }
            }
        }

        private double CycleDuration
        {
            get
            {
                if (_phase.Kind == PhaseKind.Seated)
                {
                    if (IsDemo && _activity.Kind == ActivityKind.Seated) return 2.0;
                    if (_blinkCycle.Count > 0) return _blinkCycle[_blinkCycle.Count - 1].End;
                    return CurrentClip.Duration;
                }
                return CurrentClip.Duration;
            }
        }

        private void RouteFromRest()
        {
            if (_phase.Kind == PhaseKind.Loaf && _elapsed > 0) return;
            if (_phase.Kind == PhaseKind.Seated && _blinkCycle.Count > 0 && _elapsed >= _blinkCycle[0].End) return;
            if (_phase.Kind == PhaseKind.Walk && _elapsed == 0 && _activity != Activity.Walk(_phase.Dir))
            {
                FinishWalking(_phase.Dir);
            }

            if (_phase.Kind == PhaseKind.Seated)
            {
                switch (_activity.Kind)
                {
                    case ActivityKind.Walk:
                        Enter(Capabilities.WalkTransitions ? Phase.Stand(_activity.WalkDirection) : Phase.Walk(_activity.WalkDirection));
                        break;
                    case ActivityKind.Sleep:
                        Enter(Phase.LieDown);
                        break;
                    case ActivityKind.Loaf:
                        Enter(Phase.SeatedToLoaf);
                        break;
                    case ActivityKind.Stretch:
                        Enter(Phase.Stretch);
                        break;
                    case ActivityKind.Yawn:
                        Enter(Phase.Yawn);
                        break;
                }
            }
            else if (_phase.Kind == PhaseKind.Loaf)
            {
                if (_activity.Kind == ActivityKind.Sleep && Capabilities.SleepLoaf)
                {
                    Enter(Phase.LoafToSleep);
                }
                else if (_activity.Kind != ActivityKind.Loaf)
                {
                    Enter(Phase.LoafToSeated);
                }
            }
            else if (_phase.Kind == PhaseKind.Sleeping)
            {
                if (_activity.Kind == ActivityKind.Loaf && Capabilities.SleepLoaf)
                {
                    Enter(Phase.SleepingToLoaf);
                }
                else if (_activity.Kind != ActivityKind.Sleep)
                {
                    Enter(Phase.WakeUp);
                }
            }
        }

        private void FinishCycle()
        {
            switch (_phase.Kind)
            {
                case PhaseKind.Seated:
                    if (IsDemo && _activity.Kind == ActivityKind.Seated) NextDemoActivity();
                    else ResetBlink();
                    break;
                case PhaseKind.Stand:
                    Direction standDir = _phase.Dir;
                    Enter(_activity == Activity.Walk(standDir) ? Phase.Walk(standDir) : Phase.Sit(standDir));
                    break;
                case PhaseKind.Walk:
                    Direction walkDir = _phase.Dir;
                    _walkCycles++;
                    if (IsDemo && _walkCycles >= 5 && _activity == Activity.Walk(walkDir)) FinishWalkRequest();
                    if (_activity != Activity.Walk(walkDir)) FinishWalking(walkDir);
                    break;
                case PhaseKind.Sit:
                case PhaseKind.WakeUp:
                case PhaseKind.LoafToSeated:
                    Enter(Phase.Seated);
                    break;
                case PhaseKind.LieDown:
                    Enter(Phase.Sleeping);
                    break;
                case PhaseKind.SeatedToLoaf:
                case PhaseKind.SleepingToLoaf:
                    Enter(Phase.Loaf);
                    break;
                case PhaseKind.LoafToSleep:
                    Enter(Phase.Sleeping);
                    break;
                case PhaseKind.Loaf:
                    if (IsDemo && _activity.Kind == ActivityKind.Loaf) NextDemoActivity();
                    break;
                case PhaseKind.Sleeping:
                    if (IsDemo && _activity.Kind == ActivityKind.Sleep) NextDemoActivity();
                    break;
                case PhaseKind.Stretch:
                    FinishExpression(Activity.Stretch);
                    break;
                case PhaseKind.Yawn:
                    FinishExpression(Activity.Yawn);
                    break;
            }
            _elapsed = 0;
            RouteFromRest();
        }

        private void Enter(Phase phase)
        {
            _phase = phase;
            _elapsed = 0;
            _walkCycles = 0;
            if (phase.Kind == PhaseKind.Seated) ResetBlink();
        }

        private void FinishWalking(Direction direction)
        {
            Enter(Capabilities.WalkTransitions ? Phase.Sit(direction) : Phase.Seated);
        }

        private void FinishWalkRequest()
        {
            if (IsDemo) NextDemoActivity();
            else _activity = Activity.Seated;
        }

        private void FinishExpression(Activity expression)
        {
            if (_activity == expression)
            {
                if (IsDemo) NextDemoActivity();
                else _activity = Activity.Seated;
            }
            Enter(Phase.Seated);
        }

        private void NextDemoActivity()
        {
            if (!_demoIndex.HasValue) return;
            int next = (_demoIndex.Value + 1) % _demoActivities.Count;
            _demoIndex = next;
            _activity = _demoActivities[next];
        }

        private void ResetBlink()
        {
            SeatedIdleMeta idle = _library.SeatedIdle;
            if (idle == null) return;
            _blinkCycle.Clear();
            double end = _random.NextDouble(idle.Interval.Min, idle.Interval.Max);
            _blinkCycle.Add(new BlinkEntry(idle.Neutral, end));
            SpriteClip clip = CurrentClip;
            for (int i = 0; i < idle.Blink.Count; i++)
            {
                int index = idle.Blink[i];
                end += clip.Frames[index].Duration;
                _blinkCycle.Add(new BlinkEntry(index, end));
            }
        }
    }
}
