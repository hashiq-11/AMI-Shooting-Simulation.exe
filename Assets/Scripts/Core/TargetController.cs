using System.Collections.Generic;
using UnityEngine;

namespace AMIShootingSimulation.Core
{
    /// <summary>
    /// Represents the 3D circular target with concentric point zones.
    /// Evaluates hits in the target's local XY plane and manages 3D bullet impact markers.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class TargetController : MonoBehaviour
    {
        [Header("Target Dimensions & Zones")]
        [SerializeField] private float targetRadiusMeters = 0.75f;
        [SerializeField] private List<TargetZone> zones = new List<TargetZone>
        {
            new TargetZone { zoneName = "Bullseye (10)", maxRadiusMeters = 0.12f, points = 10, color = new Color(0.92f, 0.18f, 0.18f, 1f) },
            new TargetZone { zoneName = "Inner (8)",     maxRadiusMeters = 0.27f, points = 8,  color = new Color(0.95f, 0.78f, 0.15f, 1f) },
            new TargetZone { zoneName = "Middle (6)",    maxRadiusMeters = 0.43f, points = 6,  color = new Color(0.15f, 0.55f, 0.88f, 1f) },
            new TargetZone { zoneName = "Outer (4)",     maxRadiusMeters = 0.59f, points = 4,  color = new Color(0.16f, 0.18f, 0.22f, 1f) },
            new TargetZone { zoneName = "Edge (2)",      maxRadiusMeters = 0.75f, points = 2,  color = new Color(0.92f, 0.93f, 0.95f, 1f) }
        };

        [Header("Visuals & Markers")]
        [SerializeField] private Renderer targetFaceRenderer;
        [SerializeField] private Transform markersContainer;
        [SerializeField] private GameObject shotMarkerPrefab;
        [SerializeField] private Material markerHitMaterial;
        [SerializeField] private Material markerMissMaterial;
        [SerializeField] private Material markerReplayMaterial;

        private readonly List<GameObject> _activeMarkers = new List<GameObject>();
        private readonly Queue<GameObject> _markerPool = new Queue<GameObject>();

        public float TargetRadiusMeters => targetRadiusMeters;
        public IReadOnlyList<TargetZone> Zones => zones;

        private void Awake()
        {
            if (markersContainer == null)
            {
                var containerGo = new GameObject("BulletMarkers");
                containerGo.transform.SetParent(transform, false);
                markersContainer = containerGo.transform;
            }
        }

        /// <summary>
        /// Converts a world hit point into local target coordinates (meters) and evaluates the scoring zone.
        /// Shots outside the outermost zone radius score 0 and are treated as misses.
        /// </summary>
        public void EvaluateWorldHit(
            Vector3 worldHitPoint,
            out Vector2 localXY,
            out float radialDistance,
            out bool isHit,
            out string zoneName,
            out int points)
        {
            Vector3 localPos = transform.InverseTransformPoint(worldHitPoint);
            // Target face is oriented in local XY plane (Z is normal/depth).
            // Multiply by lossyScale so localXY is in real meters even if the target transform is scaled.
            Vector3 scale = transform.lossyScale;
            localXY = new Vector2(localPos.x * Mathf.Abs(scale.x), localPos.y * Mathf.Abs(scale.y));
            radialDistance = localXY.magnitude;

            for (int i = 0; i < zones.Count; i++)
            {
                if (radialDistance <= zones[i].maxRadiusMeters)
                {
                    isHit = true;
                    zoneName = zones[i].zoneName;
                    points = zones[i].points;
                    return;
                }
            }

            isHit = false;
            zoneName = "Miss (0)";
            points = 0;
        }

        /// <summary>
        /// Spawns (or reuses from pool) a numbered 3D bullet mark on the target at the recorded world position.
        /// </summary>
        public GameObject SpawnImpactMarker(Vector3 worldPosition, int shotOrder, bool isHit, bool isReplayHighlight = false)
        {
            if (shotMarkerPrefab == null) return null;

            GameObject markerRoot = _markerPool.Count > 0
                ? _markerPool.Dequeue()
                : Instantiate(shotMarkerPrefab, markersContainer);

            markerRoot.name = $"ShotMarker_{shotOrder}";
            markerRoot.transform.SetParent(markersContainer, true);
            Vector3 faceOffset = -transform.forward * 0.015f;
            markerRoot.transform.position = worldPosition + faceOffset;
            markerRoot.transform.rotation = Quaternion.LookRotation(transform.forward, Vector3.up);
            markerRoot.SetActive(true);

            var rend = markerRoot.GetComponentInChildren<Renderer>(true);
            if (rend != null)
            {
                rend.transform.localScale = isReplayHighlight
                    ? new Vector3(0.055f, 0.055f, 0.015f)
                    : new Vector3(0.042f, 0.042f, 0.012f);

                if (isReplayHighlight && markerReplayMaterial != null)
                    rend.sharedMaterial = markerReplayMaterial;
                else if (isHit && markerHitMaterial != null)
                    rend.sharedMaterial = markerHitMaterial;
                else if (!isHit && markerMissMaterial != null)
                    rend.sharedMaterial = markerMissMaterial;
            }

            var textMesh = markerRoot.GetComponentInChildren<TextMesh>(true);
            if (textMesh != null)
            {
                textMesh.text = $"#{shotOrder}";
                textMesh.color = isHit ? Color.yellow : new Color(0.85f, 0.85f, 0.85f, 1f);
            }

            _activeMarkers.Add(markerRoot);
            return markerRoot;
        }

        public void ClearMarkers()
        {
            for (int i = 0; i < _activeMarkers.Count; i++)
            {
                if (_activeMarkers[i] != null)
                {
                    _activeMarkers[i].SetActive(false);
                    _markerPool.Enqueue(_activeMarkers[i]);
                }
            }
            _activeMarkers.Clear();
        }

        /// <summary>
        /// Generates a crisp procedural concentric ring texture matching the configured target zones.
        /// </summary>
        public Texture2D GenerateTargetTexture(int resolution = 1024)
        {
            var tex = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float half = resolution * 0.5f;
            Color bg = new Color(0f, 0f, 0f, 0f);

            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float distMeters = Mathf.Sqrt(nx * nx + ny * ny) * targetRadiusMeters;

                    Color pixel = bg;
                    for (int z = 0; z < zones.Count; z++)
                    {
                        if (distMeters <= zones[z].maxRadiusMeters)
                        {
                            // Subtle ring border for visual clarity
                            float borderDist = Mathf.Abs(distMeters - zones[z].maxRadiusMeters);
                            if (borderDist < 0.008f)
                            {
                                pixel = Color.Lerp(zones[z].color, Color.black, 0.45f);
                            }
                            else
                            {
                                pixel = zones[z].color;
                            }
                            break;
                        }
                    }

                    // Crosshair lines through center
                    if (Mathf.Abs(x - half) < 1.5f || Mathf.Abs(y - half) < 1.5f)
                    {
                        pixel = Color.Lerp(pixel, new Color(0f, 0f, 0f, 0.35f), 0.25f);
                    }

                    tex.SetPixel(x, y, pixel);
                }
            }

            tex.Apply();
            return tex;
        }
    }
}
