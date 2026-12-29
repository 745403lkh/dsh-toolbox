using System;
using System.IO;
using System.Windows;
using DshExternalTools;

namespace WpfShell
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
#if ISOLATED_PREVIEW
            var sandbox = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "sandbox"));
            var home = Path.Combine(sandbox, "dsh");
            var profile = Path.Combine(home, "profiles", "desktop");
            var state = Path.Combine(sandbox, "state");
            if (!File.Exists(Path.Combine(profile, "package.json")) || File.Exists(Path.Combine(state, "profile.txt")))
            {
                MessageBox.Show("预览配置缺失或已重定向，请检查 sandbox。 / Missing or redirected preview profile.");
                Shutdown(1);
                return;
            }
            Environment.SetEnvironmentVariable("DSH_HOME", home);
            Environment.SetEnvironmentVariable("DSH_PROFILE_DIR", profile);
            Environment.SetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR", state);
#endif
            base.OnStartup(e);
            FrameworkElement.LanguageProperty.OverrideMetadata(
                typeof(FrameworkElement),
                new FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN")));
            ApplyLanguageDictionary();
            DisplayOptions.LoadEffects();
            Theme.Load();
            try { NativeNotifications.Initialize(); } catch { }
            try { BridgeService.EnsureStarted(); } catch { }

            try
            {
                if (Array.IndexOf(e.Args, "--hud-settings") >= 0)
                {
                    MainWindow settingsMain = new MainWindow();
                    MainWindow = settingsMain;
                    settingsMain.Show();
                    settingsMain.OpenHudSettings();
                    return;
                }
                if (Array.IndexOf(e.Args, "--hud") >= 0)
                {
                    MainWindow = HudWindow.ShowOrActivate();
                    return;
                }
                MainWindow window = new MainWindow();
                MainWindow = window;
                window.Show();
            }
            catch (Exception error)
            {
                try
                {
                    File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "wpf-startup-error.txt"), error.ToString());
                }
                catch
                {
                }
                MessageBox.Show(error.ToString(), "WPF 启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
            }
        }

        public static void ApplyLanguageDictionary()
        {
            ResourceDictionary language = new ResourceDictionary();
            language.Source = new Uri(L.IsEnglish ? "Strings.en.xaml" : "Strings.zh.xaml", UriKind.Relative);

            ResourceDictionary resources = Current.Resources;
            for (int index = resources.MergedDictionaries.Count - 1; index >= 0; index--)
            {
                ResourceDictionary item = resources.MergedDictionaries[index];
                if (item.Source != null && item.Source.OriginalString.IndexOf("Strings.", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    resources.MergedDictionaries.RemoveAt(index);
                }
            }
            resources.MergedDictionaries.Add(language);
        }
    }
}
