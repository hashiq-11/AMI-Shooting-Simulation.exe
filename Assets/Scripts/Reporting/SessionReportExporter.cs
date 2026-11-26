using System;
using System.Globalization;
using System.IO;
using System.Text;
using AMIShootingSimulation.Analysis;
using AMIShootingSimulation.Core;
using UnityEngine;

namespace AMIShootingSimulation.Reporting
{
    /// <summary>
    /// Exports completed session results to editable CSV and printable HTML formats.
    /// Keeps trajectory and replay data local and ensures numbers match the simulation UI.
    /// </summary>
    public static class SessionReportExporter
    {
        public static string GetReportsDirectory()
        {
            string dir = Path.Combine(Application.persistentDataPath, "Reports");
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            return dir;
        }

        public static string ExportCsv(SessionRecord session, SessionAnalysisSummary summary, string customDirectory = null)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            summary ??= ShotAnalyzer.Analyze(session);

            string dir = string.IsNullOrWhiteSpace(customDirectory) ? GetReportsDirectory() : customDirectory;
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

            string fileName = $"ShootingReport_{session.sessionId}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.csv";
            string fullPath = Path.Combine(dir, fileName);

            var sb = new StringBuilder();
            sb.AppendLine("Section,Field,Value");
            sb.AppendLine($"Session,Session ID,{EscapeCsv(session.sessionId)}");
            sb.AppendLine($"Session,Shooter Name,{EscapeCsv(session.shooterName)}");
            sb.AppendLine($"Session,Scenario,{EscapeCsv(session.scenarioName)}");
            sb.AppendLine($"Session,Target,{EscapeCsv(session.targetName)}");
            sb.AppendLine($"Session,Started At (UTC),{EscapeCsv(session.startedAtUtc)}");
            sb.AppendLine($"Session,Ended At (UTC),{EscapeCsv(session.endedAtUtc)}");
            sb.AppendLine($"Session,Duration (s),{session.durationSeconds.ToString("F2", CultureInfo.InvariantCulture)}");
            sb.AppendLine($"Session,Completion Status,{EscapeCsv(session.endReason.ToString())}");
            sb.AppendLine($"Summary,Total Score,{session.totalScore}");
            sb.AppendLine($"Summary,Shot Count,{session.shotCount}");
            sb.AppendLine($"Summary,Hits,{summary.hitCount}");
            sb.AppendLine($"Summary,Misses,{summary.missCount}");
            sb.AppendLine($"Summary,Accuracy (%),{summary.accuracyPercent.ToString("F1", CultureInfo.InvariantCulture)}");
            sb.AppendLine($"Summary,Average Score / Shot,{summary.averageScorePerShot.ToString("F2", CultureInfo.InvariantCulture)}");
            sb.AppendLine($"Summary,Best Shot,#{summary.bestShotOrder} ({summary.bestShotPoints} pts)");
            sb.AppendLine($"Summary,Mean Radial Error (m),{summary.meanRadialErrorMeters.ToString("F3", CultureInfo.InvariantCulture)}");
            sb.AppendLine($"Summary,Group Spread,{EscapeCsv(summary.groupSpreadLabel)}");
            sb.AppendLine($"Summary,Score Verification (Sum == Total),{summary.scoreMatchesSum}");
            sb.AppendLine();
            sb.AppendLine("ShotOrder,ShotID,TimestampUTC,ElapsedSeconds,TargetLocalX_m,TargetLocalY_m,RadialDistance_m,Result,Zone,Points");

            foreach (var shot in session.shots)
            {
                string resultLabel = shot.isHit ? "Hit" : "Miss";
                string lx = shot.hasTargetPlaneImpact ? shot.targetLocalPosition.x.ToString("F3", CultureInfo.InvariantCulture) : "N/A";
                string ly = shot.hasTargetPlaneImpact ? shot.targetLocalPosition.y.ToString("F3", CultureInfo.InvariantCulture) : "N/A";
                string rad = shot.hasTargetPlaneImpact ? shot.radialDistanceFromCenter.ToString("F3", CultureInfo.InvariantCulture) : "N/A";

                sb.AppendLine(string.Join(",",
                    shot.shotOrder.ToString(CultureInfo.InvariantCulture),
                    EscapeCsv(shot.shotId),
                    EscapeCsv(shot.timestampUtc),
                    shot.elapsedSeconds.ToString("F2", CultureInfo.InvariantCulture),
                    lx,
                    ly,
                    rad,
                    resultLabel,
                    EscapeCsv(shot.zoneName),
                    shot.points.ToString(CultureInfo.InvariantCulture)));
            }

            File.WriteAllText(fullPath, sb.ToString(), Encoding.UTF8);
            return fullPath;
        }

        public static string ExportPrintableHtml(SessionRecord session, SessionAnalysisSummary summary, TargetController target = null, string customDirectory = null)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            summary ??= ShotAnalyzer.Analyze(session);

            string dir = string.IsNullOrWhiteSpace(customDirectory) ? GetReportsDirectory() : customDirectory;
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

            string fileName = $"ShootingReport_{session.sessionId}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.html";
            string fullPath = Path.Combine(dir, fileName);

            float maxRadius = target != null ? target.TargetRadiusMeters : 0.75f;
            var svg = BuildTargetSvg(session, maxRadius);

            var rows = new StringBuilder();
            foreach (var shot in session.shots)
            {
                string lx = shot.hasTargetPlaneImpact ? shot.targetLocalPosition.x.ToString("F3", CultureInfo.InvariantCulture) : "Off-Target";
                string ly = shot.hasTargetPlaneImpact ? shot.targetLocalPosition.y.ToString("F3", CultureInfo.InvariantCulture) : "Off-Target";
                string rad = shot.hasTargetPlaneImpact ? shot.radialDistanceFromCenter.ToString("F3", CultureInfo.InvariantCulture) + " m" : "N/A";
                string badgeClass = shot.isHit ? "hit" : "miss";
                string resultLabel = shot.isHit ? "Hit" : "Miss";

                rows.AppendLine($@"<tr>
                    <td>#{shot.shotOrder}</td>
                    <td>{shot.elapsedSeconds.ToString("F2", CultureInfo.InvariantCulture)}s</td>
                    <td>({lx}, {ly})</td>
                    <td>{rad}</td>
                    <td><span class=""badge {badgeClass}"">{resultLabel}</span></td>
                    <td>{EscapeHtml(shot.zoneName)}</td>
                    <td><strong>{shot.points}</strong></td>
                </tr>");
            }

            string templatePath = Path.Combine(Application.streamingAssetsPath, "Templates", "session_report_template.html");
            string template = File.Exists(templatePath)
                ? File.ReadAllText(templatePath, Encoding.UTF8)
                : throw new FileNotFoundException("Report HTML template not found.", templatePath);

            string html = template
                .Replace("{{SESSION_ID}}", EscapeHtml(session.sessionId))
                .Replace("{{SHOOTER_NAME}}", EscapeHtml(session.shooterName))
                .Replace("{{SCENARIO_NAME}}", EscapeHtml(session.scenarioName))
                .Replace("{{TARGET_NAME}}", EscapeHtml(session.targetName))
                .Replace("{{STARTED_AT_UTC}}", EscapeHtml(session.startedAtUtc))
                .Replace("{{ENDED_AT_UTC}}", EscapeHtml(session.endedAtUtc))
                .Replace("{{DURATION_SECONDS}}", session.durationSeconds.ToString("F2", CultureInfo.InvariantCulture))
                .Replace("{{TIME_LIMIT_SECONDS}}", session.timeLimitSeconds.ToString("F0", CultureInfo.InvariantCulture))
                .Replace("{{END_REASON}}", EscapeHtml(session.endReason.ToString()))
                .Replace("{{TOTAL_SCORE}}", session.totalScore.ToString(CultureInfo.InvariantCulture))
                .Replace("{{VERIFIED_SUM}}", summary.verifiedSumOfShotScores.ToString(CultureInfo.InvariantCulture))
                .Replace("{{SCORE_MATCH}}", summary.scoreMatchesSum.ToString())
                .Replace("{{SHOT_COUNT}}", session.shotCount.ToString(CultureInfo.InvariantCulture))
                .Replace("{{MAX_SHOTS}}", session.maxShots.ToString(CultureInfo.InvariantCulture))
                .Replace("{{HIT_COUNT}}", summary.hitCount.ToString(CultureInfo.InvariantCulture))
                .Replace("{{MISS_COUNT}}", summary.missCount.ToString(CultureInfo.InvariantCulture))
                .Replace("{{ACCURACY_PERCENT}}", summary.accuracyPercent.ToString("F1", CultureInfo.InvariantCulture))
                .Replace("{{AVG_SCORE}}", summary.averageScorePerShot.ToString("F2", CultureInfo.InvariantCulture))
                .Replace("{{BEST_SHOT_ORDER}}", summary.bestShotOrder.ToString(CultureInfo.InvariantCulture))
                .Replace("{{BEST_SHOT_POINTS}}", summary.bestShotPoints.ToString(CultureInfo.InvariantCulture))
                .Replace("{{MEAN_RADIAL_ERROR}}", summary.meanRadialErrorMeters.ToString("F3", CultureInfo.InvariantCulture))
                .Replace("{{GROUP_SPREAD}}", EscapeHtml(summary.groupSpreadLabel))
                .Replace("{{TARGET_SVG}}", svg)
                .Replace("{{SHOT_ROWS}}", rows.ToString());

            File.WriteAllText(fullPath, html, Encoding.UTF8);
            return fullPath;
        }

        private static string BuildTargetSvg(SessionRecord session, float maxRadius)
        {
            const int size = 280;
            const float center = size * 0.5f;
            float scale = (size * 0.44f) / Mathf.Max(0.1f, maxRadius);

            var sb = new StringBuilder();
            sb.AppendLine($"<svg width=\"{size}\" height=\"{size}\" viewBox=\"0 0 {size} {size}\" xmlns=\"http://www.w3.org/2000/svg\">");
            sb.AppendLine($"<rect width=\"{size}\" height=\"{size}\" fill=\"#f1f5f9\" rx=\"8\" />");

            // Concentric zones matching TargetController defaults
            (float r, string fill)[] rings =
            {
                (0.75f, "#e2e8f0"),
                (0.59f, "#334155"),
                (0.43f, "#2563eb"),
                (0.27f, "#eab308"),
                (0.12f, "#dc2626")
            };

            foreach (var ring in rings)
            {
                float px = ring.r * scale;
                sb.AppendLine($"<circle cx=\"{center}\" cy=\"{center}\" r=\"{px.ToString("F1", CultureInfo.InvariantCulture)}\" fill=\"{ring.fill}\" stroke=\"#0f172a\" stroke-width=\"1\" />");
            }

            sb.AppendLine($"<line x1=\"{center}\" y1=\"10\" x2=\"{center}\" y2=\"{size - 10}\" stroke=\"rgba(0,0,0,0.25)\" stroke-width=\"1\" />");
            sb.AppendLine($"<line x1=\"10\" y1=\"{center}\" x2=\"{size - 10}\" y2=\"{center}\" stroke=\"rgba(0,0,0,0.25)\" stroke-width=\"1\" />");

            foreach (var shot in session.shots)
            {
                if (!shot.hasTargetPlaneImpact) continue;
                float sx = center + shot.targetLocalPosition.x * scale;
                float sy = center - shot.targetLocalPosition.y * scale; // SVG Y is down
                string dotColor = shot.isHit ? "#22c55e" : "#ef4444";
                sb.AppendLine($"<circle cx=\"{sx.ToString("F1", CultureInfo.InvariantCulture)}\" cy=\"{sy.ToString("F1", CultureInfo.InvariantCulture)}\" r=\"5\" fill=\"{dotColor}\" stroke=\"#000\" stroke-width=\"1\" />");
                sb.AppendLine($"<text x=\"{(sx + 7).ToString("F1", CultureInfo.InvariantCulture)}\" y=\"{(sy + 4).ToString("F1", CultureInfo.InvariantCulture)}\" font-size=\"10\" font-weight=\"bold\" fill=\"#0f172a\">#{shot.shotOrder}</text>");
            }

            sb.AppendLine("</svg>");
            return sb.ToString();
        }

        private static string EscapeCsv(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value[0] == '=' || value[0] == '+' || value[0] == '-' || value[0] == '@')
            {
                value = "'" + value;
            }
            if (value.Contains(",") || value.Contains("\"") || value.Contains("\n") || value.Contains("\r"))
            {
                return $"\"{value.Replace("\"", "\"\"")}\"";
            }
            return value;
        }

        private static string EscapeHtml(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }
    }
}
