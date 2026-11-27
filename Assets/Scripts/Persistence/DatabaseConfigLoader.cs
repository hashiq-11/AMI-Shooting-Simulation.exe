using System;
using System.IO;
using AMIShootingSimulation.Core;
using UnityEngine;

namespace AMIShootingSimulation.Persistence
{
    /// <summary>
    /// Loads MySQL configuration from environment variables, the in-app user config,
    /// StreamingAssets, or a db_config.json file placed next to the executable.
    /// Avoids storing production credentials or secrets in source control.
    /// </summary>
    public static class DatabaseConfigLoader
    {
        private const string ConfigFileName = "db_config.json";

        public static string GetUserConfigPath()
        {
            return Path.Combine(Application.persistentDataPath, ConfigFileName);
        }

        public static DatabaseConfig Load(out string sourceDescription)
        {
            var config = new DatabaseConfig();
            sourceDescription = "Default local (127.0.0.1:3306 / ami_shooting_sim)";

            string exeDir = GetExecutableDirectory();
            string exeAdjacentPath = !string.IsNullOrEmpty(exeDir) ? Path.Combine(exeDir, ConfigFileName) : null;
            string streamingPath = Path.Combine(Application.streamingAssetsPath, ConfigFileName);
            string persistentPath = GetUserConfigPath();

            // Priority (lowest -> highest before env vars):
            // 1) StreamingAssets  2) next to .exe  3) persistentDataPath (in-app DB Settings)
            if (!string.IsNullOrEmpty(streamingPath))
            {
                TryApplyJsonOrTxtAlias(streamingPath, config, ref sourceDescription, "StreamingAssets/db_config.json");
            }
            if (!string.IsNullOrEmpty(exeAdjacentPath))
            {
                TryApplyJsonOrTxtAlias(exeAdjacentPath, config, ref sourceDescription, "ExeDir/db_config.json");
            }
            if (!string.IsNullOrEmpty(persistentPath))
            {
                TryApplyJsonOrTxtAlias(persistentPath, config, ref sourceDescription, "UserSettings/db_config.json");
            }

            // Environment variables override file settings
            bool usedEnv = false;
            string envHost = Environment.GetEnvironmentVariable("AMI_DB_HOST");
            if (!string.IsNullOrWhiteSpace(envHost)) { config.host = envHost.Trim(); usedEnv = true; }

            string envPort = Environment.GetEnvironmentVariable("AMI_DB_PORT");
            if (int.TryParse(envPort, out int parsedPort) && parsedPort > 0) { config.port = parsedPort; usedEnv = true; }

            string envDb = Environment.GetEnvironmentVariable("AMI_DB_NAME");
            if (!string.IsNullOrWhiteSpace(envDb)) { config.database = envDb.Trim(); usedEnv = true; }

            string envUser = Environment.GetEnvironmentVariable("AMI_DB_USER");
            if (!string.IsNullOrWhiteSpace(envUser)) { config.username = envUser.Trim(); usedEnv = true; }

            string envPass = Environment.GetEnvironmentVariable("AMI_DB_PASSWORD");
            if (envPass != null) { config.password = envPass; usedEnv = true; }

            string envSsl = Environment.GetEnvironmentVariable("AMI_DB_SSL_MODE");
            if (!string.IsNullOrWhiteSpace(envSsl)) { config.sslMode = envSsl.Trim(); usedEnv = true; }

            if (usedEnv)
            {
                sourceDescription = "Environment variables (AMI_DB_*)";
            }

            return config;
        }

        public static bool SaveUserConfig(DatabaseConfig config, out string savedPath, out string error)
        {
            savedPath = GetUserConfigPath();
            error = null;
            if (config == null)
            {
                error = "Config is null.";
                return false;
            }

            try
            {
                string dir = Path.GetDirectoryName(savedPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = JsonUtility.ToJson(config, true);
                File.WriteAllText(savedPath, json);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Debug.LogWarning($"[DatabaseConfigLoader] Failed to save {savedPath}: {ex.Message}");
                return false;
            }
        }

        private static string GetExecutableDirectory()
        {
            try
            {
                if (!Application.isEditor && !string.IsNullOrEmpty(Application.dataPath))
                {
                    return Directory.GetParent(Application.dataPath)?.FullName;
                }
                return Directory.GetCurrentDirectory();
            }
            catch
            {
                return null;
            }
        }

        private static void TryApplyJsonOrTxtAlias(string path, DatabaseConfig target, ref string sourceDescription, string labelPrefix)
        {
            if (File.Exists(path))
            {
                TryApplyJsonFile(path, target, ref sourceDescription, labelPrefix);
                return;
            }

            // Helpful safeguard if a user saved via Windows Notepad with hidden .txt extension
            string txtAlias = path + ".txt";
            if (File.Exists(txtAlias))
            {
                TryApplyJsonFile(txtAlias, target, ref sourceDescription, labelPrefix + ".txt");
            }
        }

        private static void TryApplyJsonFile(string path, DatabaseConfig target, ref string sourceDescription, string label)
        {
            try
            {
                string json = File.ReadAllText(path);
                var loaded = JsonUtility.FromJson<DatabaseConfig>(json);
                if (loaded != null)
                {
                    if (!string.IsNullOrWhiteSpace(loaded.host)) target.host = loaded.host.Trim();
                    if (loaded.port > 0) target.port = loaded.port;
                    if (!string.IsNullOrWhiteSpace(loaded.database)) target.database = loaded.database.Trim();
                    if (!string.IsNullOrWhiteSpace(loaded.username)) target.username = loaded.username.Trim();
                    target.password = loaded.password ?? string.Empty;
                    if (loaded.connectionTimeoutSeconds > 0) target.connectionTimeoutSeconds = loaded.connectionTimeoutSeconds;
                    target.allowPublicKeyRetrieval = loaded.allowPublicKeyRetrieval;
                    if (!string.IsNullOrWhiteSpace(loaded.sslMode)) target.sslMode = loaded.sslMode.Trim();
                    sourceDescription = label;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DatabaseConfigLoader] Failed to parse {path}: {ex.Message}");
            }
        }
    }
}
