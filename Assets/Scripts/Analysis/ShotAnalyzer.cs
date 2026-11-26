using AMIShootingSimulation.Core;
using UnityEngine;

namespace AMIShootingSimulation.Analysis
{
    /// <summary>
    /// Computes local shot analysis metrics from a completed or in-progress SessionRecord.
    /// </summary>
    public static class ShotAnalyzer
    {
        public static SessionAnalysisSummary Analyze(SessionRecord session)
        {
            var summary = new SessionAnalysisSummary();
            if (session == null || session.shots == null || session.shots.Count == 0)
            {
                summary.scoreMatchesSum = session == null || session.totalScore == 0;
                summary.groupSpreadLabel = "N/A";
                return summary;
            }

            summary.totalShots = session.shots.Count;
            int sumPoints = 0;
            int hits = 0;
            int bestPts = -1;
            int bestOrder = 0;
            float radialSum = 0f;
            int radialCount = 0;
            float minRadial = float.MaxValue;
            float maxRadial = 0f;

            for (int i = 0; i < session.shots.Count; i++)
            {
                var shot = session.shots[i];
                sumPoints += shot.points;

                if (shot.isHit)
                {
                    hits++;
                }

                if (shot.points > bestPts)
                {
                    bestPts = shot.points;
                    bestOrder = shot.shotOrder;
                }

                if (shot.hasTargetPlaneImpact)
                {
                    radialCount++;
                    radialSum += shot.radialDistanceFromCenter;
                    if (shot.radialDistanceFromCenter < minRadial) minRadial = shot.radialDistanceFromCenter;
                    if (shot.radialDistanceFromCenter > maxRadial) maxRadial = shot.radialDistanceFromCenter;
                }
            }

            summary.hitCount = hits;
            summary.missCount = summary.totalShots - hits;
            summary.accuracyPercent = (hits / (float)summary.totalShots) * 100f;
            summary.totalScore = session.totalScore;
            summary.verifiedSumOfShotScores = sumPoints;
            summary.scoreMatchesSum = (sumPoints == session.totalScore);
            summary.averageScorePerShot = sumPoints / (float)summary.totalShots;
            summary.bestShotPoints = Mathf.Max(0, bestPts);
            summary.bestShotOrder = bestOrder;

            if (radialCount > 0)
            {
                summary.meanRadialErrorMeters = radialSum / radialCount;
                summary.minRadialErrorMeters = minRadial;
                summary.maxRadialErrorMeters = maxRadial;

                if (summary.meanRadialErrorMeters <= 0.15f)
                    summary.groupSpreadLabel = "Tight";
                else if (summary.meanRadialErrorMeters <= 0.35f)
                    summary.groupSpreadLabel = "Moderate";
                else
                    summary.groupSpreadLabel = "Wide";
            }
            else
            {
                summary.groupSpreadLabel = "No Target Impacts";
            }

            return summary;
        }
    }
}
