using System;
using System.IO;
using System.Reflection;
using System.Windows;

namespace DeskLoaf
{
    public static class Program
    {
        private const string EmbeddedPrefix = "DeskLoaf.runtime.";

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--validate-character")
            {
                try
                {
                    string runtimePath = args[1];
                    SpriteLibrary library = SpriteLibrary.LoadFromFile(runtimePath);
                    BehaviorProfile profile = BehaviorProfile.LoadBesideRuntime(runtimePath);
                    new PetPlayer(library, profile.WalkSourcePixelsPerSecond, 1);
                    Console.WriteLine("PASS: native character runtime loaded");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Native character validation failed: " + ex.Message);
                    return 1;
                }
            }

            try
            {
                SpriteLibrary library = null;
                BehaviorProfile profile = null;
                string characterId = "yoko";
                string customRuntime = null;
                string instanceSuffix = null;

                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--runtime" && i + 1 < args.Length)
                    {
                        customRuntime = args[++i];
                    }
                    else if (args[i] == "--instance" && i + 1 < args.Length)
                    {
                        instanceSuffix = args[++i];
                    }
                }

                if (!string.IsNullOrEmpty(customRuntime))
                {
                    library = SpriteLibrary.LoadFromFile(customRuntime);
                    profile = BehaviorProfile.LoadBesideRuntime(customRuntime);
                    string dirName = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(customRuntime)));
                    if (!string.IsNullOrEmpty(dirName)) characterId = "custom-" + dirName;
                }
                else
                {
                    Assembly asm = Assembly.GetExecutingAssembly();
                    library = SpriteLibrary.LoadFromEmbedded(asm, EmbeddedPrefix);
                    profile = LoadEmbeddedBehavior(asm);
                    string exeName = Path.GetFileNameWithoutExtension(asm.Location);
                    if (!string.IsNullOrEmpty(exeName) && exeName.StartsWith("DeskLoaf-", StringComparison.OrdinalIgnoreCase))
                    {
                        characterId = exeName.Substring("DeskLoaf-".Length).ToLowerInvariant();
                    }
                }

                if (!string.IsNullOrEmpty(instanceSuffix))
                {
                    characterId = characterId + "-" + instanceSuffix;
                }

                PetPreferences preferences = new PetPreferences(characterId);
                PetPlayer player = new PetPlayer(library, profile.WalkSourcePixelsPerSecond);
                PetSession session = new PetSession(
                    player,
                    new BehaviorScheduler(profile, player.Capabilities),
                    preferences.Autonomous,
                    preferences.Level
                );

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                using (DeskLoafApp host = new DeskLoafApp(library, session, preferences))
                {
                    app.Startup += delegate { host.Start(); };
                    return app.Run();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "DeskLoaf karakteri yüklenemedi", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }

        private static BehaviorProfile LoadEmbeddedBehavior(Assembly asm)
        {
            using (Stream s = asm.GetManifestResourceStream(EmbeddedPrefix + "behavior.json"))
            {
                if (s == null) return BehaviorProfile.CreateStandard();
                using (StreamReader reader = new StreamReader(s))
                {
                    return BehaviorProfile.LoadFromJson(reader.ReadToEnd(), "embedded behavior.json");
                }
            }
        }
    }
}
