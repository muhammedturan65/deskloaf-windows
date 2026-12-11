using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace DeskLoaf
{
    public enum ActivityLevel
    {
        Calm,
        Normal,
        Active
    }

    public struct DoubleRange
    {
        public double Min;
        public double Max;

        public DoubleRange(double min, double max)
        {
            Min = min;
            Max = max;
        }
    }

    public struct IntRange
    {
        public int Min;
        public int Max;

        public IntRange(int min, int max)
        {
            Min = min;
            Max = max;
        }
    }

    public sealed class LevelMultipliers
    {
        public double Calm;
        public double Normal;
        public double Active;

        public double ValueFor(ActivityLevel level)
        {
            switch (level)
            {
                case ActivityLevel.Calm: return Calm;
                case ActivityLevel.Active: return Active;
                default: return Normal;
            }
        }
    }

    public sealed class BehaviorProfile
    {
        public DoubleRange SeatedSeconds;
        public DoubleRange SleepSeconds;
        public DoubleRange? LoafSeconds;
        public double StretchAfterWakeChance;
        public double YawnCooldownSeconds;
        public IntRange WalkCycles;
        public double WalkSourcePixelsPerSecond;
        public double WalkWeight;
        public double SleepWeight;
        public double? SeatedNextWalkWeight;
        public double? SeatedNextLoafWeight;
        public double? SeatedNextSleepWeight;
        public double? LoafNextSeatedWeight;
        public double? LoafNextSleepWeight;
        public double? SleepNextSeatedWeight;
        public double? SleepNextLoafWeight;
        public int? SleepLoafRepeatWindow;
        public Dictionary<string, LevelMultipliers> ActivityLevelMultipliers;
        public double YawnWeight;

        public static BehaviorProfile CreateStandard()
        {
            BehaviorProfile p = new BehaviorProfile();
            p.SeatedSeconds = new DoubleRange(20, 90);
            p.SleepSeconds = new DoubleRange(60, 300);
            p.LoafSeconds = null;
            p.StretchAfterWakeChance = 0.6;
            p.YawnCooldownSeconds = 240;
            p.WalkCycles = new IntRange(3, 12);
            p.WalkSourcePixelsPerSecond = 180;
            p.WalkWeight = 50;
            p.SleepWeight = 40;
            p.YawnWeight = 10;
            return p;
        }

        public static BehaviorProfile LoadBesideRuntime(string runtimePath)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(runtimePath));
            string behaviorPath = Path.Combine(dir, "behavior.json");
            if (!File.Exists(behaviorPath))
            {
                return CreateStandard();
            }
            string json = File.ReadAllText(behaviorPath);
            return Parse(json, behaviorPath);
        }

        public static BehaviorProfile LoadFromJson(string json, string sourceName)
        {
            if (string.IsNullOrEmpty(json))
            {
                return CreateStandard();
            }
            return Parse(json, sourceName);
        }

        private static BehaviorProfile Parse(string json, string sourceName)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            Dictionary<string, object> obj = serializer.Deserialize<Dictionary<string, object>>(json);
            if (obj == null)
            {
                throw new InvalidDataException("Invalid behavior.json in " + sourceName);
            }

            BehaviorProfile p = new BehaviorProfile();
            p.SeatedSeconds = ReadDoubleRange(obj, "seatedSeconds", true, sourceName);
            p.SleepSeconds = ReadDoubleRange(obj, "sleepSeconds", true, sourceName);
            if (HasNonNull(obj, "loafSeconds"))
            {
                p.LoafSeconds = ReadDoubleRange(obj, "loafSeconds", true, sourceName);
            }
            p.StretchAfterWakeChance = ReadDouble(obj, "stretchAfterWakeChance", sourceName);
            p.YawnCooldownSeconds = ReadDouble(obj, "yawnCooldownSeconds", sourceName);
            p.WalkCycles = ReadIntRange(obj, "walkCycles", sourceName);
            p.WalkSourcePixelsPerSecond = ReadDouble(obj, "walkSourcePixelsPerSecond", sourceName);
            p.WalkWeight = ReadDouble(obj, "walkWeight", sourceName);
            p.SleepWeight = ReadDouble(obj, "sleepWeight", sourceName);
            p.YawnWeight = ReadDouble(obj, "yawnWeight", sourceName);

            p.SeatedNextWalkWeight = ReadOptionalDouble(obj, "seatedNextWalkWeight", sourceName);
            p.SeatedNextLoafWeight = ReadOptionalDouble(obj, "seatedNextLoafWeight", sourceName);
            p.SeatedNextSleepWeight = ReadOptionalDouble(obj, "seatedNextSleepWeight", sourceName);
            p.LoafNextSeatedWeight = ReadOptionalDouble(obj, "loafNextSeatedWeight", sourceName);
            p.LoafNextSleepWeight = ReadOptionalDouble(obj, "loafNextSleepWeight", sourceName);
            p.SleepNextSeatedWeight = ReadOptionalDouble(obj, "sleepNextSeatedWeight", sourceName);
            p.SleepNextLoafWeight = ReadOptionalDouble(obj, "sleepNextLoafWeight", sourceName);

            if (HasNonNull(obj, "sleepLoafRepeatWindow"))
            {
                int window = ReadInt(obj["sleepLoafRepeatWindow"], "sleepLoafRepeatWindow", sourceName);
                if (window < 2 || window > 32)
                {
                    throw new InvalidDataException("Invalid behavior.json field sleepLoafRepeatWindow: expected 2..32");
                }
                p.SleepLoafRepeatWindow = window;
            }

            if (HasNonNull(obj, "activityLevelMultipliers"))
            {
                Dictionary<string, object> sections = obj["activityLevelMultipliers"] as Dictionary<string, object>;
                if (sections == null)
                {
                    throw new InvalidDataException("Invalid activityLevelMultipliers in " + sourceName);
                }
                p.ActivityLevelMultipliers = new Dictionary<string, LevelMultipliers>();
                foreach (KeyValuePair<string, object> kv in sections)
                {
                    if (kv.Key != "seated" && kv.Key != "loaf" && kv.Key != "sleep")
                    {
                        throw new InvalidDataException("Unknown scheduler section: " + kv.Key);
                    }
                    Dictionary<string, object> levels = kv.Value as Dictionary<string, object>;
                    if (levels == null || !levels.ContainsKey("calm") || !levels.ContainsKey("normal") || !levels.ContainsKey("active") || levels.Count != 3)
                    {
                        throw new InvalidDataException("Expected calm, normal, active in " + kv.Key);
                    }
                    LevelMultipliers m = new LevelMultipliers();
                    m.Calm = ReadMultiplier(levels["calm"], kv.Key + ".calm", sourceName);
                    m.Normal = ReadMultiplier(levels["normal"], kv.Key + ".normal", sourceName);
                    m.Active = ReadMultiplier(levels["active"], kv.Key + ".active", sourceName);
                    p.ActivityLevelMultipliers[kv.Key] = m;
                }
            }

            double[] weights = new double[] {
                p.WalkWeight, p.SleepWeight, p.YawnWeight,
                p.SeatedNextWalkWeight ?? 0, p.SeatedNextLoafWeight ?? 0, p.SeatedNextSleepWeight ?? 0,
                p.LoafNextSeatedWeight ?? 0, p.LoafNextSleepWeight ?? 0,
                p.SleepNextSeatedWeight ?? 0, p.SleepNextLoafWeight ?? 0
            };
            bool weightsValid = true;
            for (int i = 0; i < weights.Length; i++)
            {
                if (double.IsNaN(weights[i]) || double.IsInfinity(weights[i]) || weights[i] < 0 || weights[i] > 1000)
                {
                    weightsValid = false;
                    break;
                }
            }

            if (p.SeatedSeconds.Min < 1 || p.SleepSeconds.Min < 1 ||
                double.IsInfinity(p.SeatedSeconds.Max) || double.IsInfinity(p.SleepSeconds.Max) ||
                p.StretchAfterWakeChance < 0 || p.StretchAfterWakeChance > 1 ||
                double.IsNaN(p.YawnCooldownSeconds) || double.IsInfinity(p.YawnCooldownSeconds) || p.YawnCooldownSeconds < 0 ||
                p.WalkCycles.Min < 1 || p.WalkCycles.Max > 100 || p.WalkCycles.Min > p.WalkCycles.Max ||
                p.WalkSourcePixelsPerSecond < 1 || p.WalkSourcePixelsPerSecond > 1000 ||
                !weightsValid || (p.WalkWeight + p.SleepWeight + p.YawnWeight <= 0))
            {
                throw new InvalidDataException("Invalid behavior.json base duration, movement, or transition weight.");
            }

            return p;
        }

        private static bool HasNonNull(Dictionary<string, object> obj, string key)
        {
            object val;
            return obj.TryGetValue(key, out val) && val != null;
        }

        private static double ReadDouble(Dictionary<string, object> obj, string key, string sourceName)
        {
            object val;
            if (!obj.TryGetValue(key, out val) || val == null || val is bool)
            {
                throw new InvalidDataException("Missing or invalid field " + key + " in " + sourceName);
            }
            return Convert.ToDouble(val);
        }

        private static double? ReadOptionalDouble(Dictionary<string, object> obj, string key, string sourceName)
        {
            if (!HasNonNull(obj, key)) return null;
            return ReadDouble(obj, key, sourceName);
        }

        private static int ReadInt(object val, string key, string sourceName)
        {
            if (val == null || val is bool)
            {
                throw new InvalidDataException("Invalid integer field " + key + " in " + sourceName);
            }
            double d = Convert.ToDouble(val);
            int i = Convert.ToInt32(val);
            if (Math.Abs(d - i) > 1e-9)
            {
                throw new InvalidDataException("Expected integer for " + key + " in " + sourceName);
            }
            return i;
        }

        private static double ReadMultiplier(object val, string key, string sourceName)
        {
            if (val == null || val is bool)
            {
                throw new InvalidDataException("Invalid multiplier " + key + " in " + sourceName);
            }
            double d = Convert.ToDouble(val);
            if (double.IsNaN(d) || double.IsInfinity(d) || d < 0.1 || d > 10.0)
            {
                throw new InvalidDataException("Multiplier out of range [0.1, 10] for " + key);
            }
            return d;
        }

        private static DoubleRange ReadDoubleRange(Dictionary<string, object> obj, string key, bool minOne, string sourceName)
        {
            object raw;
            if (!obj.TryGetValue(key, out raw) || raw == null)
            {
                throw new InvalidDataException("Missing range " + key + " in " + sourceName);
            }
            ArrayList list = raw as ArrayList;
            if (list == null || list.Count != 2 || list[0] is bool || list[1] is bool)
            {
                throw new InvalidDataException("Expected 2 numbers for " + key + " in " + sourceName);
            }
            double low = Convert.ToDouble(list[0]);
            double high = Convert.ToDouble(list[1]);
            if (double.IsNaN(low) || double.IsInfinity(low) || double.IsNaN(high) || double.IsInfinity(high) ||
                (minOne && low < 1) || low > high)
            {
                throw new InvalidDataException("Invalid range values for " + key + " in " + sourceName);
            }
            return new DoubleRange(low, high);
        }

        private static IntRange ReadIntRange(Dictionary<string, object> obj, string key, string sourceName)
        {
            object raw;
            if (!obj.TryGetValue(key, out raw) || raw == null)
            {
                throw new InvalidDataException("Missing range " + key + " in " + sourceName);
            }
            ArrayList list = raw as ArrayList;
            if (list == null || list.Count != 2)
            {
                throw new InvalidDataException("Expected 2 integers for " + key + " in " + sourceName);
            }
            int low = ReadInt(list[0], key + "[0]", sourceName);
            int high = ReadInt(list[1], key + "[1]", sourceName);
            if (low > high)
            {
                throw new InvalidDataException("Invalid integer range for " + key + " in " + sourceName);
            }
            return new IntRange(low, high);
        }
    }

    public sealed class PetRandom
    {
        private ulong _state;

        public PetRandom()
        {
            byte[] buf = Guid.NewGuid().ToByteArray();
            _state = BitConverter.ToUInt64(buf, 0) ^ (ulong)Environment.TickCount;
        }

        public PetRandom(ulong seed)
        {
            _state = seed;
        }

        public ulong NextUInt64()
        {
            _state += 0x9e3779b97f4a7c15UL;
            ulong value = _state;
            value = (value ^ (value >> 30)) * 0xbf58476d1ce4e5b9UL;
            value = (value ^ (value >> 27)) * 0x94d049bb133111ebUL;
            return value ^ (value >> 31);
        }

        public double NextUnitDouble()
        {
            return (NextUInt64() >> 11) * (1.0 / 9007199254740992.0);
        }

        public double NextDouble(double min, double max)
        {
            if (max <= min) return min;
            return min + NextUnitDouble() * (max - min);
        }

        public int NextInt(int minInclusive, int maxInclusive)
        {
            if (maxInclusive <= minInclusive) return minInclusive;
            ulong span = (ulong)(maxInclusive - minInclusive + 1);
            return minInclusive + (int)(NextUInt64() % span);
        }
    }

    public sealed class ScheduledAction
    {
        public enum ActionKind { Walk, Sleep, Loaf, Seated, Yawn }

        public ActionKind Kind;
        public Direction WalkDirection;
        public double WalkDestination;
    }

    public sealed class BehaviorScheduler
    {
        private enum Kind { Walk, Sleep, Loaf, Seated, Yawn }

        private struct WeightedOption
        {
            public Kind Kind;
            public double Weight;
            public WeightedOption(Kind k, double w) { Kind = k; Weight = w; }
        }

        private struct WalkOption
        {
            public Direction Direction;
            public double Stride;
            public int Limit;
            public WalkOption(Direction d, double s, int l) { Direction = d; Stride = s; Limit = l; }
        }

        public readonly BehaviorProfile Profile;
        private readonly PetCapabilities _capabilities;
        private readonly PetRandom _random;
        private Kind? _last;
        private double _nextYawn = 0;
        private readonly List<Kind> _recentRest = new List<Kind>();

        public BehaviorScheduler(BehaviorProfile profile, PetCapabilities capabilities)
        {
            Profile = profile;
            _capabilities = capabilities;
            _random = new PetRandom();
        }

        public BehaviorScheduler(BehaviorProfile profile, PetCapabilities capabilities, ulong seed)
        {
            Profile = profile;
            _capabilities = capabilities;
            _random = new PetRandom(seed);
        }

        public double SeatedDelay(ActivityLevel level)
        {
            double fallback = level == ActivityLevel.Calm ? 1.35 : (level == ActivityLevel.Active ? 0.7 : 1.0);
            return _random.NextDouble(Profile.SeatedSeconds.Min, Profile.SeatedSeconds.Max) * Multiplier("seated", level, fallback);
        }

        public double LoafDelay(ActivityLevel level)
        {
            DoubleRange range = Profile.LoafSeconds ?? new DoubleRange(60, 240);
            double fallback = level == ActivityLevel.Calm ? 1.25 : (level == ActivityLevel.Active ? 0.75 : 1.0);
            return _random.NextDouble(range.Min, range.Max) * Multiplier("loaf", level, fallback);
        }

        public double SleepDelay(ActivityLevel level)
        {
            double fallback = level == ActivityLevel.Calm ? 1.2 : (level == ActivityLevel.Active ? 0.8 : 1.0);
            return _random.NextDouble(Profile.SleepSeconds.Min, Profile.SleepSeconds.Max) * Multiplier("sleep", level, fallback);
        }

        private double Multiplier(string state, ActivityLevel level, double fallback)
        {
            LevelMultipliers m;
            if (Profile.ActivityLevelMultipliers != null && Profile.ActivityLevelMultipliers.TryGetValue(state, out m))
            {
                return m.ValueFor(level);
            }
            return fallback;
        }

        public void RecordRest(string kind)
        {
            Kind? mapped = null;
            if (kind == "loaf") mapped = Kind.Loaf;
            else if (kind == "sleep") mapped = Kind.Sleep;
            else if (kind == "seated") mapped = Kind.Seated;

            if (!mapped.HasValue) return;
            _recentRest.Add(mapped.Value);
            if (_recentRest.Count > 4) _recentRest.RemoveAt(0);
        }

        public bool ShouldStretchAfterWake()
        {
            return _capabilities.Stretch && _random.NextUnitDouble() < Profile.StretchAfterWakeChance;
        }

        public void RecordYawn(double time)
        {
            if (_capabilities.Yawn)
            {
                _nextYawn = time + Profile.YawnCooldownSeconds;
            }
        }

        public ScheduledAction Choose(double time, string state, double x, DoubleRange range,
                                      double rightStride, double leftStride)
        {
            List<WalkOption> walkOptions = new List<WalkOption>();
            double availLeft = x - range.Min;
            if (leftStride > 0 && availLeft >= leftStride)
            {
                int limit = (int)Math.Min(Profile.WalkCycles.Max, Math.Floor(availLeft / leftStride));
                walkOptions.Add(new WalkOption(Direction.Left, leftStride, limit));
            }
            double availRight = range.Max - x;
            if (rightStride > 0 && availRight >= rightStride)
            {
                int limit = (int)Math.Min(Profile.WalkCycles.Max, Math.Floor(availRight / rightStride));
                walkOptions.Add(new WalkOption(Direction.Right, rightStride, limit));
            }

            int window = Profile.SleepLoafRepeatWindow ?? 3;
            int startIdx = Math.Max(0, _recentRest.Count - Math.Max(0, window));
            int recentCount = _recentRest.Count - startIdx;
            bool repeatedCycle = false;
            if (recentCount >= 2)
            {
                Kind prev2 = _recentRest[_recentRest.Count - 2];
                Kind prev1 = _recentRest[_recentRest.Count - 1];
                if (state == "loaf")
                {
                    repeatedCycle = (prev2 == Kind.Sleep && prev1 == Kind.Loaf);
                }
                else
                {
                    repeatedCycle = (prev2 == Kind.Loaf && prev1 == Kind.Sleep);
                }
            }

            List<WeightedOption> options = new List<WeightedOption>();
            if (state == "loaf")
            {
                options.Add(new WeightedOption(Kind.Seated, Profile.LoafNextSeatedWeight ?? 60));
                options.Add(new WeightedOption(Kind.Sleep, (!_capabilities.SleepLoaf || repeatedCycle) ? 0 : (Profile.LoafNextSleepWeight ?? 40)));
            }
            else if (state == "sleep")
            {
                options.Add(new WeightedOption(Kind.Seated, Profile.SleepNextSeatedWeight ?? 60));
                options.Add(new WeightedOption(Kind.Loaf, (!_capabilities.SleepLoaf || !Profile.LoafSeconds.HasValue || repeatedCycle) ? 0 : (Profile.SleepNextLoafWeight ?? 40)));
            }
            else
            {
                bool loafEnabled = _capabilities.Loaf && Profile.LoafSeconds.HasValue;
                WeightedOption[] raw = new WeightedOption[] {
                    new WeightedOption(Kind.Walk, walkOptions.Count == 0 ? 0 : (Profile.SeatedNextWalkWeight ?? Profile.WalkWeight)),
                    new WeightedOption(Kind.Loaf, loafEnabled ? (Profile.SeatedNextLoafWeight ?? 0) : 0),
                    new WeightedOption(Kind.Sleep, _capabilities.Sleep ? (Profile.SeatedNextSleepWeight ?? Profile.SleepWeight) : 0),
                    new WeightedOption(Kind.Yawn, (_capabilities.Yawn && time >= _nextYawn) ? Profile.YawnWeight : 0)
                };
                for (int i = 0; i < raw.Length; i++)
                {
                    if ((!_last.HasValue || raw[i].Kind != _last.Value) && raw[i].Weight > 0)
                    {
                        options.Add(raw[i]);
                    }
                }
            }

            double total = 0;
            for (int i = 0; i < options.Count; i++) total += options[i].Weight;
            if (total <= 0)
            {
                _last = null;
                return null;
            }

            double roll = _random.NextDouble(0, total);
            for (int i = 0; i < options.Count; i++)
            {
                WeightedOption opt = options[i];
                if (roll < opt.Weight)
                {
                    _last = opt.Kind;
                    ScheduledAction action = new ScheduledAction();
                    switch (opt.Kind)
                    {
                        case Kind.Walk:
                            WalkOption chosen = walkOptions[_random.NextInt(0, walkOptions.Count - 1)];
                            int minCycles = Math.Min(Profile.WalkCycles.Min, chosen.Limit);
                            int cycles = _random.NextInt(minCycles, chosen.Limit);
                            double sign = chosen.Direction == Direction.Left ? -1.0 : 1.0;
                            double dest = x + sign * chosen.Stride * cycles;
                            action.Kind = ScheduledAction.ActionKind.Walk;
                            action.WalkDirection = chosen.Direction;
                            action.WalkDestination = Math.Min(Math.Max(dest, range.Min), range.Max);
                            return action;
                        case Kind.Sleep:
                            action.Kind = ScheduledAction.ActionKind.Sleep;
                            return action;
                        case Kind.Loaf:
                            action.Kind = ScheduledAction.ActionKind.Loaf;
                            return action;
                        case Kind.Seated:
                            action.Kind = ScheduledAction.ActionKind.Seated;
                            return action;
                        case Kind.Yawn:
                            RecordYawn(time);
                            action.Kind = ScheduledAction.ActionKind.Yawn;
                            return action;
                    }
                }
                roll -= opt.Weight;
            }

            return null;
        }
    }
}
