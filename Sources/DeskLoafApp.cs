using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DeskLoaf
{
    public sealed class DeskLoafApp : IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private const string StartupRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupValueName = "DeskLoaf";

        private readonly SpriteLibrary _library;
        private readonly PetSession _session;
        private readonly PetPreferences _preferences;
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        private PetOverlay _overlay;
        private OverlayLayout _layout;
        private DispatcherTimer _timer;
        private DispatcherTimer _featureTimer;
        private GlobalHotkey _hotkey;
        private double _scheduledDelay = 0;
        private double _previousTick = 0;
        private double _lastLayoutCheck = 0;
        private bool _systemSleeping = false;
        private string _lastClipForSound = "";

        // Pomodoro state
        private bool _pomodoroActive = false;
        private bool _pomodoroBreak = false;
        private int _pomodoroWorkMin = 25;
        private int _pomodoroBreakMin = 5;
        private double _pomodoroRemainingSec = 0;
        private bool _batterySleepTriggered = false;
        private int _extraInstanceCounter = 2;

        private NotifyIcon _trayIcon;
        private Icon _trayIconHandle;
        private ContextMenuStrip _menu;
        private readonly List<KeyValuePair<ToolStripMenuItem, Activity>> _animationItems = new List<KeyValuePair<ToolStripMenuItem, Activity>>();
        private readonly List<KeyValuePair<ToolStripMenuItem, int>> _sizeItems = new List<KeyValuePair<ToolStripMenuItem, int>>();
        private readonly List<KeyValuePair<ToolStripMenuItem, ActivityLevel>> _activityItems = new List<KeyValuePair<ToolStripMenuItem, ActivityLevel>>();
        private readonly List<KeyValuePair<ToolStripMenuItem, int>> _groundItems = new List<KeyValuePair<ToolStripMenuItem, int>>();

        private ToolStripMenuItem _displayMenu;
        private ToolStripMenuItem _groundMenu;
        private ToolStripMenuItem _autonomousItem;
        private ToolStripMenuItem _pauseItem;
        private ToolStripMenuItem _visibilityItem;
        private ToolStripMenuItem _demoItem;
        private ToolStripMenuItem _clickThroughItem;
        private ToolStripMenuItem _sitOnWindowsItem;
        private ToolStripMenuItem _followMouseItem;
        private ToolStripMenuItem _batterySleepItem;
        private ToolStripMenuItem _soundItem;
        private ToolStripMenuItem _pomodoroStatusItem;
        private ToolStripMenuItem _pomodoroStopItem;
        private ToolStripMenuItem _startupItem;

        public DeskLoafApp(SpriteLibrary library, PetSession session, PetPreferences preferences)
        {
            _library = library;
            _session = session;
            _preferences = preferences;
            _session.Hidden = _preferences.Hidden;
        }

        public void Start()
        {
            InstallTrayMenu();
            UpdateLayout();
            Schedule();

            _hotkey = new GlobalHotkey();
            _hotkey.HotkeyPressed += delegate
            {
                Change(delegate
                {
                    _session.Hidden = !_session.Hidden;
                    _preferences.Hidden = _session.Hidden;
                });
            };

            _featureTimer = new DispatcherTimer();
            _featureTimer.Interval = TimeSpan.FromSeconds(1.0);
            _featureTimer.Tick += delegate { OnFeatureTick(); };
            _featureTimer.Start();

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
        }

        private void OnFeatureTick()
        {
            if (_session.IsSuspended || _systemSleeping) return;

            // 1. Window surface tracking & mouse follow
            if (_preferences.SitOnWindows)
            {
                UpdateLayout();
            }

            if (_preferences.FollowMouse && _layout != null && !_session.Player.IsDemo)
            {
                FollowCursorStep();
            }

            // 2. Battery saver check
            if (_preferences.BatterySleep)
            {
                CheckBatteryStatus();
            }

            // 3. Pomodoro countdown
            if (_pomodoroActive)
            {
                _pomodoroRemainingSec -= 1.0;
                if (_pomodoroRemainingSec <= 0)
                {
                    OnPomodoroPhaseComplete();
                }
            }
        }

        private void FollowCursorStep()
        {
            if (!_session.Player.IsSeated) return;
            System.Drawing.Point cur = Cursor.Position;
            double dpi = _overlay != null ? _overlay.CurrentDpiScale : 1.0;
            double cursorX = cur.X / dpi;
            double clamped = Math.Min(Math.Max(cursorX, _layout.HorizontalRange.Min), _layout.HorizontalRange.Max);
            double diff = clamped - _session.Player.X;
            if (Math.Abs(diff) > 48.0)
            {
                Direction dir = diff < 0 ? Direction.Left : Direction.Right;
                Change(delegate
                {
                    _session.Player.Select(Activity.Walk(dir), clamped, true);
                });
            }
        }

        private void CheckBatteryStatus()
        {
            try
            {
                PowerStatus ps = SystemInformation.PowerStatus;
                bool lowBattery = (ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline) &&
                                  (ps.BatteryLifePercent > 0f && ps.BatteryLifePercent <= 0.20f);
                if (lowBattery && !_batterySleepTriggered)
                {
                    _batterySleepTriggered = true;
                    if (_session.Player.Supports(Activity.Sleep))
                    {
                        Change(delegate { _session.Select(Activity.Sleep); });
                        if (_overlay != null) _overlay.ShowBubble("Pil azalıyor... Zzz", 4.0);
                    }
                }
                else if (!lowBattery && _batterySleepTriggered)
                {
                    _batterySleepTriggered = false;
                }
            }
            catch
            {
                // Ignore power status errors on desktops without battery.
            }
        }

        private void StartPomodoro(int workMin, int breakMin)
        {
            _pomodoroWorkMin = workMin;
            _pomodoroBreakMin = breakMin;
            _pomodoroBreak = false;
            _pomodoroRemainingSec = workMin * 60.0;
            _pomodoroActive = true;
            if (_overlay != null)
            {
                _overlay.ShowBubble(string.Format("Odak başladı: {0} dk", workMin), 3.5);
            }
        }

        private void StopPomodoro()
        {
            _pomodoroActive = false;
            _pomodoroRemainingSec = 0;
            if (_overlay != null) _overlay.ShowBubble("Pomodoro durduruldu", 2.5);
        }

        private void OnPomodoroPhaseComplete()
        {
            _pomodoroBreak = !_pomodoroBreak;
            _pomodoroRemainingSec = (_pomodoroBreak ? _pomodoroBreakMin : _pomodoroWorkMin) * 60.0;

            if (_preferences.SoundEnabled) SoundEffects.PlayChime();

            if (_pomodoroBreak)
            {
                if (_session.Player.Supports(Activity.Stretch))
                {
                    Change(delegate { _session.Select(Activity.Stretch); });
                }
                if (_overlay != null)
                {
                    _overlay.ShowBubble(string.Format("Mola zamanı! ({0} dk)", _pomodoroBreakMin), 6.0);
                }
            }
            else
            {
                if (_overlay != null)
                {
                    _overlay.ShowBubble(string.Format("Odaklanma zamanı! ({0} dk)", _pomodoroWorkMin), 5.0);
                }
            }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (_overlay == null) return;
            _overlay.Dispatcher.BeginInvoke((Action)delegate
            {
                UpdateLayout();
                Schedule();
            });
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (_overlay == null) return;
            _overlay.Dispatcher.BeginInvoke((Action)delegate
            {
                if (e.Mode == PowerModes.Suspend)
                {
                    _systemSleeping = true;
                    Schedule();
                }
                else if (e.Mode == PowerModes.Resume)
                {
                    _systemSleeping = false;
                    UpdateLayout();
                    Schedule();
                }
            });
        }

        private Rect GetTargetWorkArea(double dpiScale)
        {
            string targetDevice = _preferences.DisplayDevice;
            if (!string.IsNullOrEmpty(targetDevice))
            {
                Screen[] screens = Screen.AllScreens;
                for (int i = 0; i < screens.Length; i++)
                {
                    if (string.Equals(screens[i].DeviceName, targetDevice, StringComparison.OrdinalIgnoreCase))
                    {
                        if (screens[i].Primary) return SystemParameters.WorkArea;
                        Rectangle wa = screens[i].WorkingArea;
                        double scale = dpiScale > 0 ? dpiScale : 1.0;
                        return new Rect(wa.Left / scale, wa.Top / scale, wa.Width / scale, wa.Height / scale);
                    }
                }
            }
            return SystemParameters.WorkArea;
        }

        private void UpdateLayout()
        {
            _lastLayoutCheck = _clock.Elapsed.TotalSeconds;
            if (_overlay == null)
            {
                _overlay = new PetOverlay();
                _overlay.ClickThrough = _preferences.ClickThrough;
                _overlay.PetClicked += delegate
                {
                    Change(delegate { _session.TriggerPetReaction(); });
                    if (_preferences.SoundEnabled) SoundEffects.PlayMeow();
                    _overlay.ShowBubble(_session.Player.IsSleeping ? "Mırrr..." : "♥ Miyav!", 2.5);
                };
                _overlay.PetDraggedX += delegate(double newLeft)
                {
                    if (_layout == null) return;
                    double newX = newLeft + _layout.AnchorX;
                    _session.Player.SetStage(_layout.HorizontalRange, _layout.Scale, newX);
                    Present();
                };
                _overlay.PetRightClicked += delegate
                {
                    if (_menu != null)
                    {
                        _menu.Show(Cursor.Position);
                    }
                };
            }

            double dpiScale = _overlay.CurrentDpiScale;
            Rect workArea = GetTargetWorkArea(dpiScale);
            if (workArea.Width <= 0 || workArea.Height <= 0)
            {
                _layout = null;
                if (_overlay.IsVisible) _overlay.Hide();
                return;
            }

            Rect surface = workArea;
            if (_preferences.SitOnWindows)
            {
                Rect? winSurface = WindowTracker.GetActiveWindowSurface(workArea, dpiScale);
                if (winSurface.HasValue)
                {
                    // Use the top edge of the active window as the ground line (surface.Bottom = winTop).
                    surface = new Rect(winSurface.Value.Left, workArea.Top, winSurface.Value.Width,
                        Math.Max(1.0, winSurface.Value.Top - workArea.Top));
                }
            }

            OverlayLayout newLayout = new OverlayLayout(_library, _preferences.Height, surface, dpiScale, _preferences.GroundOffset);
            if (_layout != null && _layout.Equals(newLayout))
            {
                return;
            }

            bool isInitial = (_layout == null);
            _layout = newLayout;
            double? initialX = isInitial ? (double?)(surface.Left + surface.Width / 2.0) : null;
            _session.Player.SetStage(_layout.HorizontalRange, _layout.Scale, initialX);
            Present();
        }

        private void Present()
        {
            if (_layout == null || _overlay == null || _session.Hidden)
            {
                if (_overlay != null && _overlay.IsVisible) _overlay.Hide();
                return;
            }

            string currentClip = _session.Player.ClipId;
            if (currentClip != _lastClipForSound)
            {
                _lastClipForSound = currentClip;
                if (_preferences.SoundEnabled)
                {
                    if (currentClip == "yawn" || currentClip == "wake-up") SoundEffects.PlayMeow();
                    else if (currentClip == "seated-to-loaf" || currentClip == "lie-down") SoundEffects.PlayPurr();
                }
                if (currentClip == "sleeping-idle" && !_batterySleepTriggered)
                {
                    _overlay.ShowBubble("Zzz...", 3.0);
                }
            }

            _overlay.Present(_session.Player, _layout);
            if (!_overlay.IsVisible) _overlay.Show();
        }

        private void AdvancePlayback()
        {
            if (_timer == null || _systemSleeping || _layout == null) return;
            double now = _clock.Elapsed.TotalSeconds;
            double delta = PlaybackClock.Elapsed(_previousTick, now, _scheduledDelay);
            _session.Advance(delta);
            _previousTick = now;
        }

        private void Schedule()
        {
            if (_timer != null)
            {
                _timer.Stop();
                _timer = null;
            }
            double? next = _session.NextUpdate;
            if (_layout == null || _systemSleeping || !next.HasValue) return;

            double delay = Math.Max(next.Value, 0.016);
            _previousTick = _clock.Elapsed.TotalSeconds;
            _scheduledDelay = delay;

            _timer = new DispatcherTimer(DispatcherPriority.Normal);
            _timer.Interval = TimeSpan.FromSeconds(delay);
            _timer.Tick += delegate
            {
                if (_clock.Elapsed.TotalSeconds - _lastLayoutCheck >= 1.0)
                {
                    UpdateLayout();
                }
                AdvancePlayback();
                Present();
                Schedule();
            };
            _timer.Start();
        }

        private void Change(Action action)
        {
            AdvancePlayback();
            action();
            UpdateLayout();
            Present();
            Schedule();
        }

        private void InstallTrayMenu()
        {
            _menu = new ContextMenuStrip();
            _menu.Opening += delegate { RefreshMenuState(); };

            _autonomousItem = new ToolStripMenuItem("Otonom Mod");
            _autonomousItem.Click += delegate
            {
                Change(delegate
                {
                    _preferences.Autonomous = !_session.Autonomous;
                    _session.SetAutonomous(_preferences.Autonomous);
                });
            };
            _menu.Items.Add(_autonomousItem);

            ToolStripMenuItem nextNowItem = new ToolStripMenuItem("Şimdi Hareket Et");
            nextNowItem.Click += delegate
            {
                Change(delegate
                {
                    _preferences.Autonomous = true;
                    _session.TriggerNextNow();
                });
            };
            _menu.Items.Add(nextNowItem);

            _pauseItem = new ToolStripMenuItem("Duraklat");
            _pauseItem.Click += delegate
            {
                Change(delegate { _session.Paused = !_session.Paused; });
            };
            _menu.Items.Add(_pauseItem);

            _visibilityItem = new ToolStripMenuItem("Kediyi Gizle (Ctrl+Alt+D)");
            _visibilityItem.Click += delegate
            {
                Change(delegate
                {
                    _session.Hidden = !_session.Hidden;
                    _preferences.Hidden = _session.Hidden;
                });
            };
            _menu.Items.Add(_visibilityItem);

            _menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem animMenu = new ToolStripMenuItem("Animasyon");
            KeyValuePair<string, Activity>[] choices = new KeyValuePair<string, Activity>[] {
                new KeyValuePair<string, Activity>("Oturuş (Idle)", Activity.Seated),
                new KeyValuePair<string, Activity>("Ekmek (Loaf)", Activity.Loaf),
                new KeyValuePair<string, Activity>("Sola Yürü", Activity.Walk(Direction.Left)),
                new KeyValuePair<string, Activity>("Sağa Yürü", Activity.Walk(Direction.Right)),
                new KeyValuePair<string, Activity>("Uyku", Activity.Sleep),
                new KeyValuePair<string, Activity>("Gerinme", Activity.Stretch),
                new KeyValuePair<string, Activity>("Esneme", Activity.Yawn)
            };
            for (int i = 0; i < choices.Length; i++)
            {
                Activity act = choices[i].Value;
                if (!_session.Player.Supports(act)) continue;
                ToolStripMenuItem item = new ToolStripMenuItem(choices[i].Key);
                item.Click += delegate { Change(delegate { _session.Select(act); }); };
                _animationItems.Add(new KeyValuePair<ToolStripMenuItem, Activity>(item, act));
                animMenu.DropDownItems.Add(item);
            }
            _menu.Items.Add(animMenu);

            _demoItem = new ToolStripMenuItem("Demo Modu");
            _demoItem.Click += delegate
            {
                Change(delegate { _session.ToggleDemo(); });
            };
            _menu.Items.Add(_demoItem);

            ToolStripMenuItem levelMenu = new ToolStripMenuItem("Aktivite Seviyesi");
            KeyValuePair<string, ActivityLevel>[] levels = new KeyValuePair<string, ActivityLevel>[] {
                new KeyValuePair<string, ActivityLevel>("Sakin", ActivityLevel.Calm),
                new KeyValuePair<string, ActivityLevel>("Normal", ActivityLevel.Normal),
                new KeyValuePair<string, ActivityLevel>("Aktif", ActivityLevel.Active)
            };
            for (int i = 0; i < levels.Length; i++)
            {
                ActivityLevel lvl = levels[i].Value;
                ToolStripMenuItem item = new ToolStripMenuItem(levels[i].Key);
                item.Click += delegate
                {
                    Change(delegate
                    {
                        _preferences.Level = lvl;
                        _session.SetLevel(lvl);
                    });
                };
                _activityItems.Add(new KeyValuePair<ToolStripMenuItem, ActivityLevel>(item, lvl));
                levelMenu.DropDownItems.Add(item);
            }
            _menu.Items.Add(levelMenu);

            ToolStripMenuItem sizeMenu = new ToolStripMenuItem("Karakter Boyutu");
            for (int i = 0; i < PetPreferences.Sizes.Length; i++)
            {
                int pts = PetPreferences.Sizes[i];
                ToolStripMenuItem item = new ToolStripMenuItem(pts + " px");
                item.Click += delegate { Change(delegate { _preferences.Height = pts; }); };
                _sizeItems.Add(new KeyValuePair<ToolStripMenuItem, int>(item, pts));
                sizeMenu.DropDownItems.Add(item);
            }
            _menu.Items.Add(sizeMenu);

            _groundMenu = new ToolStripMenuItem("Zemin Hizası");
            KeyValuePair<string, int>[] groundChoices = new KeyValuePair<string, int>[] {
                new KeyValuePair<string, int>("1 px Yukarı", 1),
                new KeyValuePair<string, int>("1 px Aşağı", -1),
                new KeyValuePair<string, int>("Varsayılana Sıfırla", 0)
            };
            for (int i = 0; i < groundChoices.Length; i++)
            {
                int adj = groundChoices[i].Value;
                ToolStripMenuItem item = new ToolStripMenuItem(groundChoices[i].Key);
                item.Click += delegate
                {
                    Change(delegate
                    {
                        _preferences.GroundOffset = adj == 0
                            ? PetPreferences.DefaultGroundOffset
                            : _preferences.GroundOffset + adj;
                    });
                };
                _groundItems.Add(new KeyValuePair<ToolStripMenuItem, int>(item, adj));
                _groundMenu.DropDownItems.Add(item);
            }
            _menu.Items.Add(_groundMenu);

            _displayMenu = new ToolStripMenuItem("Monitör");
            _menu.Items.Add(_displayMenu);

            _menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem featuresMenu = new ToolStripMenuItem("Masaüstü Özellikleri");

            _sitOnWindowsItem = new ToolStripMenuItem("Pencere Üstünde Yürü");
            _sitOnWindowsItem.Click += delegate
            {
                Change(delegate { _preferences.SitOnWindows = !_preferences.SitOnWindows; });
            };
            featuresMenu.DropDownItems.Add(_sitOnWindowsItem);

            _followMouseItem = new ToolStripMenuItem("Fareyi Takip Et");
            _followMouseItem.Click += delegate
            {
                _preferences.FollowMouse = !_preferences.FollowMouse;
            };
            featuresMenu.DropDownItems.Add(_followMouseItem);

            _batterySleepItem = new ToolStripMenuItem("Pil Düşükse (%20) Uyu");
            _batterySleepItem.Click += delegate
            {
                _preferences.BatterySleep = !_preferences.BatterySleep;
            };
            featuresMenu.DropDownItems.Add(_batterySleepItem);

            _soundItem = new ToolStripMenuItem("Ses Efektleri");
            _soundItem.Click += delegate
            {
                _preferences.SoundEnabled = !_preferences.SoundEnabled;
            };
            featuresMenu.DropDownItems.Add(_soundItem);

            _clickThroughItem = new ToolStripMenuItem("Tıklama Geçir (Kilitle)");
            _clickThroughItem.Click += delegate
            {
                _preferences.ClickThrough = !_preferences.ClickThrough;
                if (_overlay != null) _overlay.ClickThrough = _preferences.ClickThrough;
            };
            featuresMenu.DropDownItems.Add(_clickThroughItem);

            _menu.Items.Add(featuresMenu);

            ToolStripMenuItem pomodoroMenu = new ToolStripMenuItem("Pomodoro Zamanlayıcı");
            _pomodoroStatusItem = new ToolStripMenuItem("Durum: Kapalı");
            _pomodoroStatusItem.Enabled = false;
            pomodoroMenu.DropDownItems.Add(_pomodoroStatusItem);
            pomodoroMenu.DropDownItems.Add(new ToolStripSeparator());

            ToolStripMenuItem p25Item = new ToolStripMenuItem("25 dk Odak / 5 dk Mola");
            p25Item.Click += delegate { StartPomodoro(25, 5); };
            pomodoroMenu.DropDownItems.Add(p25Item);

            ToolStripMenuItem p50Item = new ToolStripMenuItem("50 dk Odak / 10 dk Mola");
            p50Item.Click += delegate { StartPomodoro(50, 10); };
            pomodoroMenu.DropDownItems.Add(p50Item);

            _pomodoroStopItem = new ToolStripMenuItem("Zamanlayıcıyı Durdur");
            _pomodoroStopItem.Click += delegate { StopPomodoro(); };
            pomodoroMenu.DropDownItems.Add(_pomodoroStopItem);
            _menu.Items.Add(pomodoroMenu);

            ToolStripMenuItem multiMenu = new ToolStripMenuItem("Çoklu Karakter");
            ToolStripMenuItem spawnYokoItem = new ToolStripMenuItem("İkinci Bir Yoko Ekle");
            spawnYokoItem.Click += delegate
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                Process.Start(exePath, "--instance " + (_extraInstanceCounter++));
            };
            multiMenu.DropDownItems.Add(spawnYokoItem);

            ToolStripMenuItem addCharItem = new ToolStripMenuItem("Yeni Karakter Ekle (runtime.json)...");
            addCharItem.Click += delegate { LoadCharacterFromDialog(false); };
            multiMenu.DropDownItems.Add(addCharItem);

            ToolStripMenuItem replaceCharItem = new ToolStripMenuItem("Karakter Değiştir (runtime.json)...");
            replaceCharItem.Click += delegate { LoadCharacterFromDialog(true); };
            multiMenu.DropDownItems.Add(replaceCharItem);
            _menu.Items.Add(multiMenu);

            _startupItem = new ToolStripMenuItem("Windows Başlangıcında Çalıştır");
            _startupItem.Click += delegate { ToggleWindowsStartup(); };
            _menu.Items.Add(_startupItem);

            _menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem quitItem = new ToolStripMenuItem("DeskLoaf'tan Çık");
            quitItem.Click += delegate
            {
                if (System.Windows.Application.Current != null)
                {
                    System.Windows.Application.Current.Shutdown();
                }
            };
            _menu.Items.Add(quitItem);

            _trayIconHandle = CreateTrayIconFromSprite();
            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = _trayIconHandle;
            _trayIcon.Text = "DeskLoaf";
            _trayIcon.ContextMenuStrip = _menu;
            _trayIcon.Visible = true;
            _trayIcon.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    MethodInfo mi = typeof(NotifyIcon).GetMethod("ShowContextMenu",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    if (mi != null) mi.Invoke(_trayIcon, null);
                }
            };
        }

        private void RefreshDisplayMenu()
        {
            _displayMenu.DropDownItems.Clear();
            Screen[] screens = Screen.AllScreens;
            ToolStripMenuItem primaryItem = new ToolStripMenuItem("Ana Ekran");
            primaryItem.Checked = string.IsNullOrEmpty(_preferences.DisplayDevice);
            primaryItem.Click += delegate { Change(delegate { _preferences.DisplayDevice = ""; }); };
            _displayMenu.DropDownItems.Add(primaryItem);

            if (screens.Length > 1)
            {
                _displayMenu.DropDownItems.Add(new ToolStripSeparator());
                for (int i = 0; i < screens.Length; i++)
                {
                    Screen scr = screens[i];
                    string devName = scr.DeviceName;
                    string label = string.Format("Monitör {0}{1} ({2}x{3})",
                        i + 1, scr.Primary ? " [Ana]" : "", scr.Bounds.Width, scr.Bounds.Height);
                    ToolStripMenuItem item = new ToolStripMenuItem(label);
                    item.Checked = string.Equals(_preferences.DisplayDevice, devName, StringComparison.OrdinalIgnoreCase);
                    item.Click += delegate { Change(delegate { _preferences.DisplayDevice = devName; }); };
                    _displayMenu.DropDownItems.Add(item);
                }
            }
        }

        private bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(StartupRegKey, false))
                {
                    if (key == null) return false;
                    return key.GetValue(StartupValueName) != null;
                }
            }
            catch { return false; }
        }

        private void ToggleWindowsStartup()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(StartupRegKey, true))
                {
                    if (key == null) return;
                    if (key.GetValue(StartupValueName) != null)
                    {
                        key.DeleteValue(StartupValueName, false);
                    }
                    else
                    {
                        string exePath = Assembly.GetExecutingAssembly().Location;
                        key.SetValue(StartupValueName, "\"" + exePath + "\"");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("Başlangıç ayarı güncellenemedi: " + ex.Message, "DeskLoaf",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void LoadCharacterFromDialog(bool replaceCurrent)
        {
            using (System.Windows.Forms.OpenFileDialog dlg = new System.Windows.Forms.OpenFileDialog())
            {
                dlg.Title = "DeskLoaf runtime.json seçin";
                dlg.Filter = "DeskLoaf Runtime (runtime.json)|runtime.json|JSON Dosyaları (*.json)|*.json";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    string exePath = Assembly.GetExecutingAssembly().Location;
                    Process.Start(exePath, "--runtime \"" + dlg.FileName + "\"");
                    if (replaceCurrent && System.Windows.Application.Current != null)
                    {
                        System.Windows.Application.Current.Shutdown();
                    }
                }
            }
        }

        private void RefreshMenuState()
        {
            for (int i = 0; i < _animationItems.Count; i++)
            {
                _animationItems[i].Key.Checked = _session.ManualActivity.HasValue &&
                    _animationItems[i].Value == _session.ManualActivity.Value;
            }
            for (int i = 0; i < _sizeItems.Count; i++)
            {
                _sizeItems[i].Key.Checked = _sizeItems[i].Value == _preferences.Height;
            }
            for (int i = 0; i < _activityItems.Count; i++)
            {
                _activityItems[i].Key.Checked = _activityItems[i].Value == _session.Level;
            }
            int offset = _preferences.GroundOffset;
            _groundMenu.Text = offset == 0
                ? "Zemin Hizası"
                : string.Format("Zemin Hizası ({0}{1} px)", offset > 0 ? "+" : "", offset);
            for (int i = 0; i < _groundItems.Count; i++)
            {
                int adj = _groundItems[i].Value;
                _groundItems[i].Key.Enabled = adj == 0 ||
                    (offset + adj >= PetPreferences.MinGroundOffset && offset + adj <= PetPreferences.MaxGroundOffset);
            }
            _autonomousItem.Checked = _session.Autonomous;
            _pauseItem.Text = _session.Paused ? "Devam Et" : "Duraklat";
            _visibilityItem.Text = _session.Hidden ? "Kediyi Göster (Ctrl+Alt+D)" : "Kediyi Gizle (Ctrl+Alt+D)";
            _demoItem.Checked = _session.Player.IsDemo;
            _clickThroughItem.Checked = _preferences.ClickThrough;
            _sitOnWindowsItem.Checked = _preferences.SitOnWindows;
            _followMouseItem.Checked = _preferences.FollowMouse;
            _batterySleepItem.Checked = _preferences.BatterySleep;
            _soundItem.Checked = _preferences.SoundEnabled;
            _startupItem.Checked = IsStartupEnabled();

            if (_pomodoroActive)
            {
                int mins = (int)Math.Ceiling(_pomodoroRemainingSec / 60.0);
                _pomodoroStatusItem.Text = string.Format("Durum: {0} (~{1} dk)",
                    _pomodoroBreak ? "Mola" : "Odak", Math.Max(1, mins));
                _pomodoroStopItem.Enabled = true;
            }
            else
            {
                _pomodoroStatusItem.Text = "Durum: Kapalı";
                _pomodoroStopItem.Enabled = false;
            }

            RefreshDisplayMenu();
        }

        private Icon CreateTrayIconFromSprite()
        {
            try
            {
                SpriteClip seated = _library.Clips["seated-idle"];
                int idx = _library.SeatedIdle != null ? _library.SeatedIdle.Neutral : 0;
                BitmapSource src = seated.Frames[idx].Image;

                int w = src.PixelWidth;
                int h = src.PixelHeight;
                int stride = w * 4;
                byte[] pixels = new byte[h * stride];
                src.CopyPixels(pixels, stride, 0);

                int minX = w, minY = h, maxX = -1, maxY = -1;
                for (int y = 0; y < h; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        if (pixels[row + x * 4 + 3] > 10)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                if (maxX >= minX && maxY >= minY)
                {
                    int cw = maxX - minX + 1;
                    int ch = maxY - minY + 1;
                    using (Bitmap full = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                    {
                        System.Drawing.Imaging.BitmapData data = full.LockBits(
                            new Rectangle(0, 0, w, h),
                            System.Drawing.Imaging.ImageLockMode.WriteOnly,
                            System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                        Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
                        full.UnlockBits(data);

                        using (Bitmap iconBmp = new Bitmap(32, 32))
                        using (Graphics g = Graphics.FromImage(iconBmp))
                        {
                            g.InterpolationMode = InterpolationMode.NearestNeighbor;
                            g.PixelOffsetMode = PixelOffsetMode.Half;
                            int side = Math.Max(cw, ch);
                            float scale = 28.0f / side;
                            float dw = cw * scale;
                            float dh = ch * scale;
                            float dx = (32 - dw) / 2.0f;
                            float dy = (32 - dh) / 2.0f;
                            g.DrawImage(full, new RectangleF(dx, dy, dw, dh), new RectangleF(minX, minY, cw, ch), GraphicsUnit.Pixel);
                            IntPtr hIcon = iconBmp.GetHicon();
                            Icon created = (Icon)Icon.FromHandle(hIcon).Clone();
                            DestroyIcon(hIcon);
                            return created;
                        }
                    }
                }
            }
            catch
            {
                // Fall back to system icon.
            }
            return SystemIcons.Application;
        }

        public void Dispose()
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            if (_timer != null) _timer.Stop();
            if (_featureTimer != null) _featureTimer.Stop();
            if (_hotkey != null) _hotkey.Dispose();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            if (_trayIconHandle != null && _trayIconHandle != SystemIcons.Application)
            {
                _trayIconHandle.Dispose();
            }
            if (_menu != null) _menu.Dispose();
            if (_overlay != null) _overlay.Close();
        }
    }
}
