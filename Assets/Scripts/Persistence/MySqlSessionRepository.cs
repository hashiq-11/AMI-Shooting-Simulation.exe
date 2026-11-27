using System;
using System.Globalization;
using System.Threading.Tasks;
using AMIShootingSimulation.Core;
using MySqlConnector;
using UnityEngine;

namespace AMIShootingSimulation.Persistence
{
    public struct DatabaseSaveResult
    {
        public bool Success;
        public string Message;
    }

    /// <summary>
    /// Persists session metadata and per-shot scoring results to MySQL.
    /// Trajectory and replay data remain strictly local and are never sent to MySQL.
    /// </summary>
    public class MySqlSessionRepository
    {
        public async Task<DatabaseSaveResult> TestConnectionAsync(DatabaseConfig overrideConfig = null)
        {
            string configSource;
            DatabaseConfig config;
            if (overrideConfig != null)
            {
                config = overrideConfig;
                configSource = "In-app DB Settings";
            }
            else
            {
                config = DatabaseConfigLoader.Load(out configSource);
            }

            string targetLabel = $"{SafeHost(config)}:{SafePort(config)}/{SafeDb(config)}";
            try
            {
                await EnsureDatabaseAndTablesAsync(config);

                using (var connection = new MySqlConnection(BuildConnectionString(config, includeDatabase: true)))
                {
                    await connection.OpenAsync();
                    using (var cmd = new MySqlCommand("SELECT 1 FROM shooting_sessions LIMIT 1;", connection))
                    {
                        await cmd.ExecuteScalarAsync();
                    }
                }

                return new DatabaseSaveResult
                {
                    Success = true,
                    Message = $"Connected to MySQL ({targetLabel}) [{configSource}]."
                };
            }
            catch (Exception ex)
            {
                string detail = FormatExceptionDetail(ex);
                Debug.LogWarning($"[MySqlSessionRepository] Test connection failed ({targetLabel}, {configSource}): {detail}");
                return new DatabaseSaveResult
                {
                    Success = false,
                    Message = $"Connection failed ({targetLabel} | {configSource}): {detail}"
                };
            }
        }

        public async Task<DatabaseSaveResult> SaveSessionAsync(SessionRecord session)
        {
            if (session == null)
            {
                return new DatabaseSaveResult { Success = false, Message = "No session data to save." };
            }

            DatabaseConfig config = DatabaseConfigLoader.Load(out string configSource);
            string targetLabel = $"{SafeHost(config)}:{SafePort(config)}/{SafeDb(config)}";
            string connStr = BuildConnectionString(config, includeDatabase: true);

            try
            {
                await EnsureDatabaseAndTablesAsync(config);

                using (var connection = new MySqlConnection(connStr))
                {
                    await connection.OpenAsync();
                    using (var transaction = await connection.BeginTransactionAsync())
                    {
                        const string insertSessionSql = @"
INSERT INTO shooting_sessions
    (session_id, shooter_name, scenario_name, target_name, started_at_utc, ended_at_utc, duration_seconds, end_reason, total_score, shot_count)
VALUES
    (@session_id, @shooter_name, @scenario_name, @target_name, @started_at_utc, @ended_at_utc, @duration_seconds, @end_reason, @total_score, @shot_count)
ON DUPLICATE KEY UPDATE
    ended_at_utc = VALUES(ended_at_utc),
    duration_seconds = VALUES(duration_seconds),
    end_reason = VALUES(end_reason),
    total_score = VALUES(total_score),
    shot_count = VALUES(shot_count);";

                        using (var cmd = new MySqlCommand(insertSessionSql, connection, transaction))
                        {
                            cmd.Parameters.AddWithValue("@session_id", session.sessionId);
                            cmd.Parameters.AddWithValue("@shooter_name", session.shooterName ?? "Shooter_01");
                            cmd.Parameters.AddWithValue("@scenario_name", session.scenarioName ?? "Standard Range");
                            cmd.Parameters.AddWithValue("@target_name", session.targetName ?? "Circle Target");
                            cmd.Parameters.AddWithValue("@started_at_utc", ParseUtcOrNow(session.startedAtUtc));
                            cmd.Parameters.AddWithValue("@ended_at_utc", ParseUtcOrNow(session.endedAtUtc));
                            cmd.Parameters.AddWithValue("@duration_seconds", session.durationSeconds);
                            cmd.Parameters.AddWithValue("@end_reason", session.endReason.ToString());
                            cmd.Parameters.AddWithValue("@total_score", session.totalScore);
                            cmd.Parameters.AddWithValue("@shot_count", session.shotCount);
                            await cmd.ExecuteNonQueryAsync();
                        }

                        const string deleteOldShotsSql = "DELETE FROM session_shots WHERE session_id = @session_id;";
                        using (var delCmd = new MySqlCommand(deleteOldShotsSql, connection, transaction))
                        {
                            delCmd.Parameters.AddWithValue("@session_id", session.sessionId);
                            await delCmd.ExecuteNonQueryAsync();
                        }

                        const string insertShotSql = @"
INSERT INTO session_shots
    (shot_id, session_id, shot_order, shot_timestamp_utc, elapsed_seconds, is_hit, zone_name, points)
VALUES
    (@shot_id, @session_id, @shot_order, @shot_timestamp_utc, @elapsed_seconds, @is_hit, @zone_name, @points);";

                        using (var shotCmd = new MySqlCommand(insertShotSql, connection, transaction))
                        {
                            var pShotId = shotCmd.Parameters.Add("@shot_id", MySqlDbType.VarChar, 48);
                            var pSessionId = shotCmd.Parameters.Add("@session_id", MySqlDbType.VarChar, 32);
                            var pOrder = shotCmd.Parameters.Add("@shot_order", MySqlDbType.Int32);
                            var pTimestamp = shotCmd.Parameters.Add("@shot_timestamp_utc", MySqlDbType.DateTime);
                            var pElapsed = shotCmd.Parameters.Add("@elapsed_seconds", MySqlDbType.Float);
                            var pIsHit = shotCmd.Parameters.Add("@is_hit", MySqlDbType.Byte);
                            var pZone = shotCmd.Parameters.Add("@zone_name", MySqlDbType.VarChar, 64);
                            var pPoints = shotCmd.Parameters.Add("@points", MySqlDbType.Int32);

                            pSessionId.Value = session.sessionId;
                            foreach (var shot in session.shots)
                            {
                                pShotId.Value = shot.shotId;
                                pOrder.Value = shot.shotOrder;
                                pTimestamp.Value = ParseUtcOrNow(shot.timestampUtc);
                                pElapsed.Value = shot.elapsedSeconds;
                                pIsHit.Value = shot.isHit ? 1 : 0;
                                pZone.Value = shot.zoneName ?? "Miss";
                                pPoints.Value = shot.points;
                                await shotCmd.ExecuteNonQueryAsync();
                            }
                        }

                        await transaction.CommitAsync();
                    }
                }

                return new DatabaseSaveResult
                {
                    Success = true,
                    Message = $"Saved to MySQL ({targetLabel}, {session.shotCount} shots)."
                };
            }
            catch (MySqlException ex)
            {
                string detail = FormatExceptionDetail(ex);
                Debug.LogWarning($"[MySqlSessionRepository] MySQL error ({targetLabel} | {configSource}): {detail}");
                return new DatabaseSaveResult
                {
                    Success = false,
                    Message = $"MySQL Save Failed ({targetLabel} | {configSource}): {detail} (In-memory results preserved)"
                };
            }
            catch (Exception ex)
            {
                string detail = FormatExceptionDetail(ex);
                Debug.LogWarning($"[MySqlSessionRepository] Unexpected DB error ({targetLabel} | {configSource}): {detail}");
                return new DatabaseSaveResult
                {
                    Success = false,
                    Message = $"DB Save Failed ({targetLabel} | {configSource}): {detail} (In-memory results preserved)"
                };
            }
        }

        private static async Task EnsureDatabaseAndTablesAsync(DatabaseConfig config)
        {
            string dbName = SafeDb(config).Replace("`", "");
            // Try creating the database if user has privilege (ignore if user is scoped to pre-created DB)
            try
            {
                using (var serverConn = new MySqlConnection(BuildConnectionString(config, includeDatabase: false)))
                {
                    await serverConn.OpenAsync();
                    using (var createDbCmd = new MySqlCommand(
                        $"CREATE DATABASE IF NOT EXISTS `{dbName}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;",
                        serverConn))
                    {
                        await createDbCmd.ExecuteNonQueryAsync();
                    }
                }
            }
            catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DatabaseAccessDenied || ex.ErrorCode == MySqlErrorCode.AccessDenied)
            {
                // User only has rights on pre-created DB; continue to connect directly to database
            }

            using (var dbConn = new MySqlConnection(BuildConnectionString(config, includeDatabase: true)))
            {
                await dbConn.OpenAsync();
                const string ensureTablesSql = @"
CREATE TABLE IF NOT EXISTS shooting_sessions (
    session_id       VARCHAR(32)  NOT NULL PRIMARY KEY,
    shooter_name     VARCHAR(64)  NOT NULL,
    scenario_name    VARCHAR(128) NOT NULL,
    target_name      VARCHAR(128) NOT NULL,
    started_at_utc   DATETIME(3)  NOT NULL,
    ended_at_utc     DATETIME(3)  NOT NULL,
    duration_seconds FLOAT        NOT NULL,
    end_reason       VARCHAR(32)  NOT NULL,
    total_score      INT          NOT NULL,
    shot_count       INT          NOT NULL,
    created_at       TIMESTAMP    NOT NULL DEFAULT CURRENT_TIMESTAMP
);
CREATE TABLE IF NOT EXISTS session_shots (
    shot_id            VARCHAR(48) NOT NULL PRIMARY KEY,
    session_id         VARCHAR(32) NOT NULL,
    shot_order         INT         NOT NULL,
    shot_timestamp_utc DATETIME(3) NOT NULL,
    elapsed_seconds    FLOAT       NOT NULL,
    is_hit             TINYINT(1)  NOT NULL,
    zone_name          VARCHAR(64) NOT NULL,
    points             INT         NOT NULL,
    INDEX idx_session_order (session_id, shot_order),
    CONSTRAINT fk_session_shots_session
        FOREIGN KEY (session_id) REFERENCES shooting_sessions(session_id)
        ON DELETE CASCADE
);";
                try
                {
                    using (var cmd = new MySqlCommand(ensureTablesSql, dbConn))
                    {
                        await cmd.ExecuteNonQueryAsync();
                    }
                }
                catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.TableAccessDenied)
                {
                    // Tables already created by DBA; let normal insert/select verify access
                }
            }
        }

        private static string BuildConnectionString(DatabaseConfig config, bool includeDatabase)
        {
            MySqlSslMode ssl = MySqlSslMode.Preferred;
            if (!string.IsNullOrWhiteSpace(config.sslMode) &&
                Enum.TryParse(config.sslMode.Trim(), true, out MySqlSslMode parsedSsl))
            {
                ssl = parsedSsl;
            }

            var builder = new MySqlConnectionStringBuilder
            {
                Server = SafeHost(config),
                Port = SafePort(config),
                UserID = string.IsNullOrWhiteSpace(config.username) ? "root" : config.username.Trim(),
                Password = config.password ?? string.Empty,
                ConnectionTimeout = (uint)Mathf.Clamp(config.connectionTimeoutSeconds, 1, 60),
                SslMode = ssl,
                AllowPublicKeyRetrieval = config.allowPublicKeyRetrieval
            };

            if (includeDatabase)
            {
                builder.Database = SafeDb(config);
            }

            return builder.ConnectionString;
        }

        private static string SafeHost(DatabaseConfig config) =>
            string.IsNullOrWhiteSpace(config?.host) ? "127.0.0.1" : config.host.Trim();

        private static uint SafePort(DatabaseConfig config) =>
            (uint)Mathf.Clamp(config != null ? config.port : 3306, 1, 65535);

        private static string SafeDb(DatabaseConfig config) =>
            string.IsNullOrWhiteSpace(config?.database) ? "ami_shooting_sim" : config.database.Trim();

        private static string FormatExceptionDetail(Exception ex)
        {
            if (ex == null) return "Unknown error";
            if (ex.InnerException != null && !string.IsNullOrWhiteSpace(ex.InnerException.Message))
            {
                return $"{ex.Message} [{ex.InnerException.Message}]";
            }
            return ex.Message;
        }

        private static DateTime ParseUtcOrNow(string isoString)
        {
            if (!string.IsNullOrWhiteSpace(isoString) &&
                DateTime.TryParse(isoString, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out DateTime parsed))
            {
                return parsed;
            }
            return DateTime.UtcNow;
        }
    }
}
