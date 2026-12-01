using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Colossal.IO.AssetDatabase;
using Colossal.Json;
using Colossal.PSI.Environment;
using Game.Modding;
using Logger = ExtraLib.Debugger.Logger;

namespace ExtraLib.Helpers
{
    public static class SettingsHelper
    {
        private static readonly FieldInfo s_SettingFragmentsField = typeof(SettingAsset).GetField("m_SettingFragments", BindingFlags.NonPublic | BindingFlags.Instance);

        /// <summary>
        /// Moves the settings section <paramref name="settingsName"/> to the file given by the <see cref="FileLocationAttribute"/>
        /// of the setting class (for example [FileLocation("ModsSettings\\MyMod")] gives &lt;UserData&gt;/ModsSettings/MyMod.coc).
        /// <para>
        /// The database indexes the .coc files at startup, before OnLoad, and LoadSettings binds to every fragment of the named
        /// setting asset, in any file: without this, the game would keep reading and writing the old section.
        /// Every fragment of that asset outside the new file is detached from it, and the new file is written (if it does not
        /// exist yet) and indexed.
        /// </para>
        /// <para>
        /// Files that only this mod used (old dedicated settings files) are given in <paramref name="legacyRelativePaths"/>,
        /// relative to &lt;UserData&gt; with or without the .coc extension, most recent first: they are deleted, with their
        /// folders when left empty. Any other old file (FallbackSettings.coc...) is shared with other mods and never deleted:
        /// the game rewrites it without the detached section on its next settings save.
        /// </para>
        /// Must be called after the setting instance is created and before <see cref="AssetDatabase.LoadSettings"/>.
        /// </summary>
        /// <param name="setting">The setting instance, used for its <see cref="FileLocationAttribute"/>.</param>
        /// <param name="settingsName">The name given to LoadSettings, which is also the section name in the .coc files.</param>
        /// <param name="logger">The mod logger; ExtraLib's one if null.</param>
        /// <param name="legacyRelativePaths">The old dedicated settings files, most recent first.</param>
        public static void MigrateSettingsFile(this ModSetting setting, string settingsName, Logger logger = null, params string[] legacyRelativePaths)
        {
            logger ??= EL.Logger;

            try
            {
                string newRelativePath = setting?.GetType().GetCustomAttribute<FileLocationAttribute>()?.fileName;
                if (string.IsNullOrEmpty(newRelativePath) || string.IsNullOrEmpty(settingsName)) return;
                // FileLocation has no extension: the database adds it, File.Exists / WriteAllText need it.
                newRelativePath = WithExtension(newRelativePath);
                string newFile = Path.GetFullPath(Path.Combine(EnvPath.kUserDataPath, newRelativePath));

                string[] legacyFiles = (legacyRelativePaths ?? Array.Empty<string>())
                    .Where(path => !string.IsNullOrEmpty(path))
                    .Select(path => Path.GetFullPath(Path.Combine(EnvPath.kUserDataPath, WithExtension(path))))
                    .Where(path => !IsSameFile(path, newFile))
                    .ToArray();

                ILocalAssetDatabase userDatabase = AssetDatabase.user;
                SettingAsset settingAsset = userDatabase.GetAssets<SettingAsset>().FirstOrDefault(asset => asset.name == settingsName);
                List<SettingAsset.Fragment> oldFragments = settingAsset?.Where(fragment => !IsSameFile(fragment.meta.path, newFile)).ToList() ?? new List<SettingAsset.Fragment>();
                List<string> existingLegacyFiles = legacyFiles.Where(File.Exists).ToList();

                if (oldFragments.Count == 0 && existingLegacyFiles.Count == 0)
                {
                    foreach (string legacyFile in legacyFiles) DeleteEmptyFolders(Path.GetDirectoryName(legacyFile));
                    return;
                }

                IEnumerable<string> oldPaths = oldFragments.Select(fragment => fragment.meta.path).Concat(existingLegacyFiles).Distinct(StringComparer.OrdinalIgnoreCase);
                logger.Info($"Migrating the {settingsName} settings from {string.Join(", ", oldPaths)} to {newFile}");

                // 1. Write the old data to the new file. If it already exists, it is the most recent one and already indexed: keep it.
                // The data comes from the legacy files first (in the given order), then from the other old fragments.
                bool newFileWritten = false;
                if (!File.Exists(newFile))
                {
                    Variant data = null;
                    foreach (string legacyFile in existingLegacyFiles)
                    {
                        data = oldFragments.FirstOrDefault(fragment => IsSameFile(fragment.meta.path, legacyFile))?.variant ?? ReadSettingsFile(legacyFile, settingsName);
                        if (data != null) break;
                    }
                    data ??= oldFragments.FirstOrDefault(fragment => fragment.variant != null)?.variant;

                    if (data != null)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(newFile));
                        File.WriteAllText(newFile, $"{settingsName}\n{data.ToJSON()}\n");
                        newFileWritten = true;
                    }
                }

                // 2. Detach the old fragments, so the game no longer reads or writes them. The other old files are shared
                // with other mods (FallbackSettings.coc...): the game rewrites them without this section on its next settings save.
                foreach (SettingAsset.Fragment fragment in oldFragments) GetFragments(settingAsset)?.Remove(fragment);

                // 3. Delete the dedicated files, with their folders when left empty. Any setting asset still bound to one of them
                // (an old section name) is detached from it too, otherwise the game would write the file back on save.
                // DeleteEntryFromDatabase also deletes the file from disk (with its .cid).
                foreach (string legacyFile in legacyFiles)
                {
                    foreach (SettingAsset asset in userDatabase.GetAssets<SettingAsset>().ToList())
                    {
                        foreach (SettingAsset.Fragment fragment in asset.Where(fragment => IsSameFile(fragment.meta.path, legacyFile)).ToList())
                        {
                            GetFragments(asset)?.Remove(fragment);
                            if (File.Exists(legacyFile)) userDatabase.dataSource.DeleteEntryFromDatabase(fragment.guid);
                        }
                    }
                    if (File.Exists(legacyFile)) File.Delete(legacyFile);
                    if (File.Exists(legacyFile + ".cid")) File.Delete(legacyFile + ".cid");
                    DeleteEmptyFolders(Path.GetDirectoryName(legacyFile));
                }

                // 4. Index the new file, like the game does at startup: this parses it and adds it to the setting asset,
                // so LoadSettings reads it and saves into it.
                if (newFileWritten) userDatabase.AddAsset<SettingAsset>(AssetDataPath.Create(newRelativePath, EscapeStrategy.None));

                logger.Info($"The {settingsName} settings are migrated.");
            }
            catch (Exception e)
            {
                logger.Error($"Failed to migrate the {settingsName} settings file.\n{e}");
            }
        }

        private static string WithExtension(string path)
        {
            return path.EndsWith(SettingAsset.kExtension, StringComparison.OrdinalIgnoreCase) ? path : path + SettingAsset.kExtension;
        }

        private static bool IsSameFile(string pathA, string pathB)
        {
            if (string.IsNullOrEmpty(pathA) || string.IsNullOrEmpty(pathB)) return false;
            return string.Equals(Path.GetFullPath(pathA), Path.GetFullPath(pathB), StringComparison.OrdinalIgnoreCase);
        }

        private static HashSet<SettingAsset.Fragment> GetFragments(SettingAsset settingAsset)
        {
            return settingAsset != null ? s_SettingFragmentsField?.GetValue(settingAsset) as HashSet<SettingAsset.Fragment> : null;
        }

        /// <summary>Deletes the folder and its parents while they are empty, up to &lt;UserData&gt; (excluded).</summary>
        private static void DeleteEmptyFolders(string folder)
        {
            string userDataPath = Path.GetFullPath(EnvPath.kUserDataPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            while (!string.IsNullOrEmpty(folder))
            {
                folder = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (folder.Length <= userDataPath.Length || !folder.StartsWith(userDataPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return;
                if (!Directory.Exists(folder) || Directory.EnumerateFileSystemEntries(folder).Any()) return;
                Directory.Delete(folder);
                folder = Path.GetDirectoryName(folder);
            }
        }

        /// <summary>Reads a section of a single-section .coc file ("name" line followed by a JSON object).</summary>
        private static Variant ReadSettingsFile(string path, string sectionName)
        {
            string text = File.ReadAllText(path);
            int start = text.IndexOf('{');
            if (start < 0 || !text.Substring(0, start).Trim().Equals(sectionName)) return null;
            return JSON.Load(text.Substring(start));
        }
    }
}
