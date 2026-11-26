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
        public async Task<DatabaseSaveResult> SaveSessionAsync(SessionRecord session)
        {
            if (session == null)
            {
                return new DatabaseSaveResult { Success = false, Message = "No session data to save." };
            }

            DatabaseConfig config = DatabaseConfigLoader.Load(out string configSource);
            var connBuilder = new MySqlConnectionStringBuilder
            {
                Server = string.IsNullOrWhiteSpace(config.host) ? "127.0.0.1" : config.host.Trim(),
                Port = (uint)Mathf.Clamp(config.port, 1, 65535),
                Database = string.IsNullOrWhiteSpace(config.database) ? "ami_shooting_sim" : config.database.Trim(),
                UserID = string.IsNullOrWhiteSpace(config.username) ? "root" : config.username.Trim(),
                Password = config.password ?? string.Empty,
                ConnectionTimeout = (uint)Mathf.Clamp(config.connectionTimeoutSeconds, 1, 60),
                SslMode = MySqlSslMode.Preferred
            };
            string connStr = connBuilder.ConnectionString;

            try
            {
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
                    Message = $"Saved to MySQL ({config.host}:{config.port}/{config.database}, {session.shotCount} shots)."
                };
            }
            catch (MySqlException ex)
            {
                Debug.LogWarning($"[MySqlSessionRepository] MySQL error ({configSource}): {ex.Message}");
                return new DatabaseSaveResult
                {
                    Success = false,
                    Message = $"MySQL Save Failed: {ex.Message} (In-memory results preserved)"
                };
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MySqlSessionRepository] Unexpected DB error ({configSource}): {ex.Message}");
                return new DatabaseSaveResult
                {
                    Success = false,
                    Message = $"DB Save Failed: {ex.Message} (In-memory results preserved)"
                };
            }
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
