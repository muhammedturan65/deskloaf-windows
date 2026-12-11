using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskLoaf
{
    public enum PlaybackMode
    {
        Loop,
        Once
    }

    public sealed class SpriteFrame
    {
        public readonly BitmapSource Image;
        public readonly double Duration;

        public SpriteFrame(BitmapSource image, double duration)
        {
            Image = image;
            Duration = duration;
        }
    }

    public sealed class SpriteClip
    {
        public readonly List<SpriteFrame> Frames;
        public readonly PlaybackMode Playback;
        private readonly double[] _frameEnds;

        public SpriteClip(List<SpriteFrame> frames, PlaybackMode playback)
        {
            Frames = frames;
            Playback = playback;
            _frameEnds = new double[frames.Count];
            double end = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                end += frames[i].Duration;
                _frameEnds[i] = end;
            }
        }

        public double Duration
        {
            get { return _frameEnds[_frameEnds.Length - 1]; }
        }

        public int FrameIndex(double elapsed)
        {
            double time = Playback == PlaybackMode.Loop ? (elapsed % Duration) : elapsed;
            for (int i = 0; i < _frameEnds.Length; i++)
            {
                if (time < _frameEnds[i]) return i;
            }
            return Frames.Count - 1;
        }

        public double TimeToNextFrame(double elapsed)
        {
            double time = Playback == PlaybackMode.Loop ? (elapsed % Duration) : elapsed;
            for (int i = 0; i < _frameEnds.Length; i++)
            {
                if (time < _frameEnds[i]) return _frameEnds[i] - time;
            }
            return Duration - time;
        }
    }

    public sealed class SeatedIdleMeta
    {
        public readonly int Neutral;
        public readonly List<int> Blink;
        public readonly DoubleRange Interval;

        public SeatedIdleMeta(int neutral, List<int> blink, DoubleRange interval)
        {
            Neutral = neutral;
            Blink = blink;
            Interval = interval;
        }
    }

    public sealed class SpriteLibrary
    {
        public readonly int CanvasWidth;
        public readonly int CanvasHeight;
        public readonly double AnchorX;
        public readonly double AnchorY;
        public readonly double ReferenceHeight;
        public readonly Dictionary<string, SpriteClip> Clips;
        public readonly SeatedIdleMeta SeatedIdle;

        private SpriteLibrary(int canvasWidth, int canvasHeight, double anchorX, double anchorY,
                              double referenceHeight, Dictionary<string, SpriteClip> clips,
                              SeatedIdleMeta seatedIdle)
        {
            CanvasWidth = canvasWidth;
            CanvasHeight = canvasHeight;
            AnchorX = anchorX;
            AnchorY = anchorY;
            ReferenceHeight = referenceHeight;
            Clips = clips;
            SeatedIdle = seatedIdle;
        }

        public static SpriteLibrary LoadFromFile(string metadataPath)
        {
            string fullPath = Path.GetFullPath(metadataPath);
            string baseDir = Path.GetDirectoryName(fullPath);
            string json = File.ReadAllText(fullPath);
            return Load(json, delegate(string relativePath)
            {
                if (Path.IsPathRooted(relativePath))
                {
                    throw new InvalidDataException("Sheet path escapes runtime directory: " + relativePath);
                }
                string combined = Path.GetFullPath(Path.Combine(baseDir, relativePath.Replace('/', Path.DirectorySeparatorChar)));
                string prefix = baseDir.EndsWith(Path.DirectorySeparatorChar.ToString())
                    ? baseDir
                    : baseDir + Path.DirectorySeparatorChar;
                if (!combined.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("Sheet path escapes runtime directory: " + relativePath);
                }
                if (!File.Exists(combined))
                {
                    throw new FileNotFoundException("Missing sheet file: " + relativePath, combined);
                }
                return File.OpenRead(combined);
            });
        }

        public static SpriteLibrary LoadFromEmbedded(Assembly assembly, string resourcePrefix)
        {
            string runtimeName = resourcePrefix + "runtime.json";
            using (Stream s = assembly.GetManifestResourceStream(runtimeName))
            {
                if (s == null)
                {
                    throw new InvalidDataException("Missing embedded runtime.json resource: " + runtimeName);
                }
                using (StreamReader reader = new StreamReader(s))
                {
                    string json = reader.ReadToEnd();
                    return Load(json, delegate(string relativePath)
                    {
                        string normalized = relativePath.Replace('\\', '/');
                        string resName = resourcePrefix + normalized;
                        Stream sheetStream = assembly.GetManifestResourceStream(resName);
                        if (sheetStream == null)
                        {
                            throw new InvalidDataException("Missing embedded sheet resource: " + resName);
                        }
                        return sheetStream;
                    });
                }
            }
        }

        private delegate Stream StreamOpener(string relativePath);

        private static SpriteLibrary Load(string json, StreamOpener openStream)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(json);
            if (root == null)
            {
                throw new InvalidDataException("Invalid runtime.json");
            }

            ArrayList canvasArr = root["canvas_size"] as ArrayList;
            ArrayList anchorArr = root["anchor"] as ArrayList;
            Dictionary<string, object> animDict = root["animations"] as Dictionary<string, object>;
            if (canvasArr == null || canvasArr.Count != 2 || anchorArr == null || anchorArr.Count != 2 || animDict == null)
            {
                throw new InvalidDataException("Invalid runtime canvas, anchor, or animations.");
            }

            int width = Convert.ToInt32(canvasArr[0]);
            int height = Convert.ToInt32(canvasArr[1]);
            int anchorX = Convert.ToInt32(anchorArr[0]);
            int anchorY = Convert.ToInt32(anchorArr[1]);
            if (width <= 0 || height <= 0 || anchorX < 0 || anchorX > width || anchorY < 0 || anchorY > height)
            {
                throw new InvalidDataException("Invalid runtime canvas or anchor.");
            }

            Dictionary<string, SpriteClip> clips = new Dictionary<string, SpriteClip>();
            Dictionary<string, object> seatedIdleRaw = null;

            foreach (KeyValuePair<string, object> kv in animDict)
            {
                string clipId = kv.Key;
                Dictionary<string, object> anim = kv.Value as Dictionary<string, object>;
                if (anim == null) throw new InvalidDataException("Invalid animation entry: " + clipId);

                string path = anim["path"] as string;
                string playbackStr = anim["playback"] as string;
                ArrayList framesArr = anim["frames"] as ArrayList;
                if (string.IsNullOrEmpty(path) || framesArr == null || framesArr.Count == 0)
                {
                    throw new InvalidDataException("Missing sheet or frames for " + clipId);
                }

                PlaybackMode playback;
                if (playbackStr == "loop") playback = PlaybackMode.Loop;
                else if (playbackStr == "once") playback = PlaybackMode.Once;
                else throw new InvalidDataException("Invalid playback mode for " + clipId);

                if (clipId == "seated-idle" && anim.ContainsKey("idle"))
                {
                    seatedIdleRaw = anim["idle"] as Dictionary<string, object>;
                }

                BitmapSource sheet;
                using (Stream sheetStream = openStream(path))
                {
                    BitmapDecoder decoder = BitmapDecoder.Create(sheetStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    BitmapSource rawSheet = decoder.Frames[0];
                    if (rawSheet.Format != PixelFormats.Pbgra32)
                    {
                        FormatConvertedBitmap converted = new FormatConvertedBitmap(rawSheet, PixelFormats.Pbgra32, null, 0);
                        converted.Freeze();
                        sheet = converted;
                    }
                    else
                    {
                        rawSheet.Freeze();
                        sheet = rawSheet;
                    }
                }

                List<SpriteFrame> frames = new List<SpriteFrame>(framesArr.Count);
                for (int i = 0; i < framesArr.Count; i++)
                {
                    Dictionary<string, object> frameObj = framesArr[i] as Dictionary<string, object>;
                    ArrayList rectArr = frameObj["rect"] as ArrayList;
                    int durationMs = Convert.ToInt32(frameObj["duration_ms"]);
                    if (rectArr == null || rectArr.Count != 4 || durationMs <= 0)
                    {
                        throw new InvalidDataException("Invalid frame in " + path);
                    }
                    int left = Convert.ToInt32(rectArr[0]);
                    int top = Convert.ToInt32(rectArr[1]);
                    int right = Convert.ToInt32(rectArr[2]);
                    int bottom = Convert.ToInt32(rectArr[3]);
                    if (left < 0 || top < 0 || right > sheet.PixelWidth || bottom > sheet.PixelHeight ||
                        right - left != width || bottom - top != height)
                    {
                        throw new InvalidDataException("Invalid frame rect in " + path);
                    }

                    CroppedBitmap cropped = new CroppedBitmap(sheet, new Int32Rect(left, top, width, height));
                    cropped.Freeze();
                    frames.Add(new SpriteFrame(cropped, durationMs / 1000.0));
                }

                clips[clipId] = new SpriteClip(frames, playback);
            }

            SpriteClip seated;
            if (!clips.TryGetValue("seated-idle", out seated))
            {
                throw new InvalidDataException("The runtime needs a seated-idle clip for size calibration.");
            }

            SeatedIdleMeta seatedIdle = null;
            if (seatedIdleRaw != null)
            {
                int neutralFrame = Convert.ToInt32(seatedIdleRaw["neutral_frame"]);
                ArrayList blinkArr = seatedIdleRaw["blink_frames"] as ArrayList;
                ArrayList intervalArr = seatedIdleRaw["blink_interval_ms"] as ArrayList;
                if (neutralFrame < 1 || neutralFrame > seated.Frames.Count ||
                    blinkArr == null || intervalArr == null || intervalArr.Count != 2)
                {
                    throw new InvalidDataException("Invalid seated idle timing.");
                }
                int lowMs = Convert.ToInt32(intervalArr[0]);
                int highMs = Convert.ToInt32(intervalArr[1]);
                if (lowMs <= 0 || highMs < lowMs)
                {
                    throw new InvalidDataException("Invalid seated idle blink interval.");
                }
                int neutral = neutralFrame - 1;
                List<int> blink = new List<int>(blinkArr.Count);
                for (int i = 0; i < blinkArr.Count; i++)
                {
                    int idx = Convert.ToInt32(blinkArr[i]);
                    if (idx < 1 || idx > seated.Frames.Count)
                    {
                        throw new InvalidDataException("Invalid blink frame index.");
                    }
                    blink.Add(idx - 1);
                }
                if (blink.Count > 0 && blink[blink.Count - 1] == neutral)
                {
                    blink.RemoveAt(blink.Count - 1);
                }
                seatedIdle = new SeatedIdleMeta(neutral, blink, new DoubleRange(lowMs / 1000.0, highMs / 1000.0));
            }

            BitmapSource reference = seated.Frames[seatedIdle != null ? seatedIdle.Neutral : 0].Image;
            int? visibleHeight = ComputeVisibleHeight(reference);
            if (!visibleHeight.HasValue)
            {
                throw new InvalidDataException("The neutral seated frame is empty.");
            }

            return new SpriteLibrary(width, height, anchorX, anchorY, visibleHeight.Value, clips, seatedIdle);
        }

        private static int? ComputeVisibleHeight(BitmapSource image)
        {
            int w = image.PixelWidth;
            int h = image.PixelHeight;
            int stride = w * 4;
            byte[] pixels = new byte[h * stride];
            image.CopyPixels(pixels, stride, 0);

            int first = -1;
            int last = -1;
            for (int y = 0; y < h; y++)
            {
                int rowOffset = y * stride;
                bool hasOpaque = false;
                for (int x = 0; x < w; x++)
                {
                    if (pixels[rowOffset + x * 4 + 3] != 0)
                    {
                        hasOpaque = true;
                        break;
                    }
                }
                if (hasOpaque)
                {
                    if (first == -1) first = y;
                    last = y;
                }
            }
            if (first == -1) return null;
            return last - first + 1;
        }
    }
}
