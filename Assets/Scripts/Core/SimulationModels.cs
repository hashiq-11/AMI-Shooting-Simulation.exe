using System;
using System.Collections.Generic;
using UnityEngine;

namespace AMIShootingSimulation.Core
{
    public enum SessionState
    {
        Ready,
        Active,
        Paused,
        Ended
    }

    public enum SessionEndReason
    {
        None,
        UserEnded,
        TimeExpired,
        ShotLimitReached
    }

    [Serializable]
    public struct TargetZone
    {
        public string zoneName;
        public float maxRadiusMeters;
        public int points;
        public Color color;
    }

    [Serializable]
    public class ShotRecord
    {
        public string shotId;
        public string sessionId;
        public int shotOrder;
        public string timestampUtc;
        public float elapsedSeconds;
        public Vector2 mouseScreenPosition;

        // Local-only trajectory & spatial data (not sent to MySQL)
        public Vector3 firingOrigin;
        public Vector3 impactWorldPosition;
        public List<Vector3> trajectoryPoints = new List<Vector3>();
        public bool hasTargetPlaneImpact;
        public Vector2 targetLocalPosition;
        public float radialDistanceFromCenter;

        // Scoring data
        public bool isHit;
        public string zoneName;
        public int points;
    }

    [Serializable]
    public class SessionRecord
    {
        public string sessionId;
        public string shooterName;
        public string scenarioName;
        public string targetName;
        public string startedAtUtc;
        public string endedAtUtc;
        public float durationSeconds;
        public float timeLimitSeconds;
        public int maxShots;
        public SessionEndReason endReason;
        public int totalScore;
        public int shotCount;
        public List<ShotRecord> shots = new List<ShotRecord>();
    }

    [Serializable]
    public class SessionAnalysisSummary
    {
        public int totalShots;
        public int hitCount;
        public int missCount;
        public float accuracyPercent;
        public int totalScore;
        public int verifiedSumOfShotScores;
        public bool scoreMatchesSum;
        public float averageScorePerShot;
        public int bestShotPoints;
        public int bestShotOrder;
        public float meanRadialErrorMeters;
        public float minRadialErrorMeters;
        public float maxRadialErrorMeters;
        public string groupSpreadLabel;
    }

    [Serializable]
    public class DatabaseConfig
    {
        public string host = "127.0.0.1";
        public int port = 3306;
        public string database = "ami_shooting_sim";
        public string username = "root";
        public string password = "";
        public int connectionTimeoutSeconds = 5;
        public bool allowPublicKeyRetrieval = true;
        public string sslMode = "Preferred";

        public string BuildConnectionString()
        {
            return $"Server={host};Port={port};Database={database};Uid={username};Pwd={password};ConnectionTimeout={connectionTimeoutSeconds};SslMode={sslMode};AllowPublicKeyRetrieval={allowPublicKeyRetrieval};";
        }
    }

    public struct UdpMessageEvent
    {
        public int port;
        public string remoteEndPoint;
        public string rawPayload;
        public string command;
        public string detail;
        public string receivedAtUtc;
        public bool isError;
        public bool isMalformed;
        public bool isOutgoing;
    }
}
