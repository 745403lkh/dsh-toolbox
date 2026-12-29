using System;
using System.IO;
using System.Text;

namespace DshExternalTools
{
    // Shared by the WPF shell, legacy WinForms entry and standalone bridge installer.
    internal static class ProfileLocations
    {
        internal static string ResolveProfile(string explicitDir)
        {
            if (!string.IsNullOrEmpty(explicitDir))
            {
                return Path.GetFullPath(explicitDir);
            }

            string saved = LoadSavedProfile();
            if (!string.IsNullOrEmpty(saved) && File.Exists(Path.Combine(saved, "package.json")))
            {
                return saved;
            }

            string environment = Environment.GetEnvironmentVariable("DSH_PROFILE_DIR");
            if (!string.IsNullOrWhiteSpace(environment))
            {
                return Path.GetFullPath(environment);
            }

            string home = Environment.GetEnvironmentVariable("DSH_HOME");
            if (string.IsNullOrEmpty(home))
            {
                home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh");
            }
            string profile = Environment.GetEnvironmentVariable("DSH_PROFILE");
            if (string.IsNullOrEmpty(profile))
            {
                profile = "desktop";
            }
            return Path.GetFullPath(Path.Combine(home, "profiles", profile));
        }

        private static string SettingsPath
        {
            get
            {
                string state = Environment.GetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR");
                if (!string.IsNullOrWhiteSpace(state)) return Path.Combine(Path.GetFullPath(state), "profile.txt");
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "dsh-external-tools",
                    "profile.txt");
            }
        }

        internal static void SaveProfile(string directory)
        {
            string parent = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }
            File.WriteAllText(SettingsPath, directory, new UTF8Encoding(false));
        }

        private static string LoadSavedProfile()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    return File.ReadAllText(SettingsPath).Trim();
                }
            }
            catch
            {
            }
            return null;
        }
    }
}
