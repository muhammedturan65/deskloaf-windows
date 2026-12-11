using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace DeskLoaf
{
    public sealed class PetPreferences
    {
        public static readonly int[] Sizes = new int[] { 64, 96, 128 };
        public const int DefaultGroundOffset = 0;
        public const int MinGroundOffset = -32;
        public const int MaxGroundOffset = 32;

        private readonly string _filePath;
        private int _height = 96;
        private ActivityLevel _level = ActivityLevel.Normal;
        private bool _autonomous = true;
        private bool _hidden = false;
        private int _groundOffset = DefaultGroundOffset;
        private bool _clickThrough = true;
        private string _displayDevice = "";
        private bool _sitOnWindows = false;
        private bool _followMouse = false;
        private bool _batterySleep = true;
        private bool _soundEnabled = true;

        public PetPreferences(string characterId)
        {
            string safeId = string.IsNullOrEmpty(characterId) ? "default" : characterId;
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string dir = Path.Combine(Path.Combine(appData, "DeskLoaf"), safeId);
            _filePath = Path.Combine(dir, "preferences.json");
            Load();
        }

        public int Height
        {
            get { return _height; }
            set
            {
                for (int i = 0; i < Sizes.Length; i++)
                {
                    if (Sizes[i] == value) { _height = value; Save(); return; }
                }
            }
        }

        public ActivityLevel Level { get { return _level; } set { _level = value; Save(); } }
        public bool Autonomous { get { return _autonomous; } set { _autonomous = value; Save(); } }
        public bool Hidden { get { return _hidden; } set { _hidden = value; Save(); } }
        public int GroundOffset { get { return _groundOffset; } set { _groundOffset = ClampOffset(value); Save(); } }
        public bool ClickThrough { get { return _clickThrough; } set { _clickThrough = value; Save(); } }
        public string DisplayDevice { get { return _displayDevice; } set { _displayDevice = value ?? ""; Save(); } }
        public bool SitOnWindows { get { return _sitOnWindows; } set { _sitOnWindows = value; Save(); } }
        public bool FollowMouse { get { return _followMouse; } set { _followMouse = value; Save(); } }
        public bool BatterySleep { get { return _batterySleep; } set { _batterySleep = value; Save(); } }
        public bool SoundEnabled { get { return _soundEnabled; } set { _soundEnabled = value; Save(); } }

        private static int ClampOffset(int value)
        {
            return Math.Min(Math.Max(value, MinGroundOffset), MaxGroundOffset);
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_filePath)) return;
                string json = File.ReadAllText(_filePath);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> dict = serializer.Deserialize<Dictionary<string, object>>(json);
                if (dict == null) return;

                object val;
                if (dict.TryGetValue("characterHeight", out val) && val != null)
                {
                    int h = Convert.ToInt32(val);
                    for (int i = 0; i < Sizes.Length; i++)
                    {
                        if (Sizes[i] == h) { _height = h; break; }
                    }
                }
                if (dict.TryGetValue("activityLevel", out val) && val is string)
                {
                    string s = ((string)val).ToLowerInvariant();
                    if (s == "calm") _level = ActivityLevel.Calm;
                    else if (s == "active") _level = ActivityLevel.Active;
                    else _level = ActivityLevel.Normal;
                }
                if (dict.TryGetValue("autonomousMode", out val) && val is bool) _autonomous = (bool)val;
                if (dict.TryGetValue("petHidden", out val) && val is bool) _hidden = (bool)val;
                if (dict.TryGetValue("groundOffset", out val) && val != null) _groundOffset = ClampOffset(Convert.ToInt32(val));
                if (dict.TryGetValue("clickThrough", out val) && val is bool) _clickThrough = (bool)val;
                if (dict.TryGetValue("displayDevice", out val) && val is string) _displayDevice = (string)val;
                if (dict.TryGetValue("sitOnWindows", out val) && val is bool) _sitOnWindows = (bool)val;
                if (dict.TryGetValue("followMouse", out val) && val is bool) _followMouse = (bool)val;
                if (dict.TryGetValue("batterySleep", out val) && val is bool) _batterySleep = (bool)val;
                if (dict.TryGetValue("soundEnabled", out val) && val is bool) _soundEnabled = (bool)val;
            }
            catch
            {
                // Ignore corrupt preferences.
            }
        }

        private void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(_filePath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Dictionary<string, object> dict = new Dictionary<string, object>();
                dict["characterHeight"] = _height;
                dict["activityLevel"] = _level.ToString().ToLowerInvariant();
                dict["autonomousMode"] = _autonomous;
                dict["petHidden"] = _hidden;
                dict["groundOffset"] = _groundOffset;
                dict["clickThrough"] = _clickThrough;
                dict["displayDevice"] = _displayDevice;
                dict["sitOnWindows"] = _sitOnWindows;
                dict["followMouse"] = _followMouse;
                dict["batterySleep"] = _batterySleep;
                dict["soundEnabled"] = _soundEnabled;
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                File.WriteAllText(_filePath, serializer.Serialize(dict));
            }
            catch
            {
                // Best-effort persistence.
            }
        }
    }
}
