using System;
using System.IO;
using AMIShootingSimulation.Core;
using UnityEngine;

namespace AMIShootingSimulation.Persistence
{
    /// <summary>
    /// Loads MySQL configuration from environment variables or a local non-committed config file.
    /// Avoids storing production credentials or secrets in source control.
    /// </summary>
    public static class DatabaseConfigLoader
    {
        private const string ConfigFileName = "db_config.json";

        public static DatabaseConfig Load(out string sourceDescription)
        {
            var config = new DatabaseConfig();
            sourceDescription = "Default local settings (127.0.0.1:3306 / ami_shooting_sim)";

            string streamingPath = Path.Combine(Application.streamingAssetsPath, ConfigFileName);
            string persistentPath = Path.Combine(Application.persistentDataPath, ConfigFileName);

            if (File.Exists(persistentPath))
            {
                TryApplyJsonFile(persistentPath, config, ref sourceDescription);
            }
            else if (File.Exists(streamingPath))
            {
                TryApplyJsonFile(streamingPath, config, ref sourceDescription);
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

            if (usedEnv)
            {
                sourceDescription = "Environment variables (AMI_DB_*)";
            }

            return config;
        }

        private static void TryApplyJsonFile(string path, DatabaseConfig target, ref string sourceDescription)
        {
            try
            {
                string json = File.ReadAllText(path);
                var loaded = JsonUtility.FromJson<DatabaseConfig>(json);
                if (loaded != null)
                {
                    if (!string.IsNullOrWhiteSpace(loaded.host)) target.host = loaded.host;
                    if (loaded.port > 0) target.port = loaded.port;
                    if (!string.IsNullOrWhiteSpace(loaded.database)) target.database = loaded.database;
                    if (!string.IsNullOrWhiteSpace(loaded.username)) target.username = loaded.username;
                    target.password = loaded.password ?? string.Empty;
                    if (loaded.connectionTimeoutSeconds > 0) target.connectionTimeoutSeconds = loaded.connectionTimeoutSeconds;
                    sourceDescription = path;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DatabaseConfigLoader] Failed to parse {path}: {ex.Message}");
            }
        }
    }
}
