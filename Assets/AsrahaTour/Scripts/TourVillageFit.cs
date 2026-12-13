using UnityEngine;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Computes real-world bounds, ground height, and area-scaled flight limits directly from the
    /// imported village scan meshes so roaming and flying fit the physical model size naturally.
    /// </summary>
    public class TourVillageFit : MonoBehaviour
    {
        [SerializeField] private float horizontalMargin = 0f;
        [SerializeField] private float skyCeilingAboveModel = 12f;
        [SerializeField] private float groundPaddingBelowMin = 0.1f;
        [SerializeField] private bool usePlayableBoundsOverride;
        [SerializeField] private Vector3 playableMinBounds;
        [SerializeField] private Vector3 playableMaxBounds;
        [SerializeField] private Transform[] extraCaptureRoots;
        [SerializeField] private Collider walkableFloorCollider;

        private Bounds cachedWorldBounds;
        private bool hasBounds;
        private readonly RaycastHit[] groundHitBuffer = new RaycastHit[32];

        public Bounds WorldBounds
        {
            get
            {
                if (!hasBounds) RecalculateBounds();
                return cachedWorldBounds;
            }
        }

        public Vector2 AreaSizeXZ => new Vector2(WorldBounds.size.x, WorldBounds.size.z);

        public Vector3 RecommendedMinBounds
        {
            get
            {
                if (usePlayableBoundsOverride) return playableMinBounds;
                Bounds b = WorldBounds;
                return new Vector3(b.min.x - horizontalMargin, b.min.y - groundPaddingBelowMin, b.min.z - horizontalMargin);
            }
        }

        public Vector3 RecommendedMaxBounds
        {
            get
            {
                if (usePlayableBoundsOverride) return playableMaxBounds;
                Bounds b = WorldBounds;
                return new Vector3(b.max.x + horizontalMargin, b.max.y + skyCeilingAboveModel, b.max.z + horizontalMargin);
            }
        }

        public void SetPlayableBounds(Vector3 minBounds, Vector3 maxBounds)
        {
            usePlayableBoundsOverride = true;
            playableMinBounds = minBounds;
            playableMaxBounds = maxBounds;
        }

        public float RecommendedCruiseSpeed
        {
            get
            {
                float span = Mathf.Max(AreaSizeXZ.x, AreaSizeXZ.y);
                return Mathf.Clamp(span * 0.18f, 5.2f, 10f);
            }
        }

        public float RecommendedBoostSpeed
        {
            get
            {
                float span = Mathf.Max(AreaSizeXZ.x, AreaSizeXZ.y);
                return Mathf.Clamp(span * 0.34f, 10f, 17f);
            }
        }

        public void SetCapturesAndFloor(Transform[] extraRoots, Collider floorCollider)
        {
            extraCaptureRoots = extraRoots;
            walkableFloorCollider = floorCollider;
            hasBounds = false;
            InvalidateGroundSample();
            RecalculateBounds();
        }

        public void RecalculateBounds()
        {
            InvalidateGroundSample();
            Bounds combined = new Bounds(transform.position, Vector3.zero);
            bool foundAny = false;

            EncapsulateTransformBounds(transform, ref combined, ref foundAny);
            if (walkableFloorCollider != null)
            {
                EncapsulateCollider(walkableFloorCollider, ref combined, ref foundAny);
            }
            if (extraCaptureRoots != null)
            {
                for (int i = 0; i < extraCaptureRoots.Length; i++)
                {
                    if (extraCaptureRoots[i] != null)
                    {
                        EncapsulateTransformBounds(extraCaptureRoots[i], ref combined, ref foundAny);
                    }
                }
            }

            if (!foundAny)
            {
                cachedWorldBounds = new Bounds(transform.position, new Vector3(30f, 10f, 30f));
                hasBounds = true;
                return;
            }

            cachedWorldBounds = combined;
            hasBounds = true;
        }

        private static void EncapsulateTransformBounds(Transform root, ref Bounds combined, ref bool foundAny)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null || !renderers[i].enabled) continue;
                if (!foundAny)
                {
                    combined = renderers[i].bounds;
                    foundAny = true;
                }
                else
                {
                    combined.Encapsulate(renderers[i].bounds);
                }
            }

            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                EncapsulateCollider(colliders[i], ref combined, ref foundAny);
            }
        }

        private static void EncapsulateCollider(Collider col, ref Bounds combined, ref bool foundAny)
        {
            if (col == null || !col.enabled) return;
            Bounds b = col.bounds;
            if (b.size == Vector3.zero) return;
            if (!foundAny)
            {
                combined = b;
                foundAny = true;
            }
            else
            {
                combined.Encapsulate(b);
            }
        }

        // Ground height is sampled every frame by locomotion and VFX, but the floor
        // under a player who has barely moved cannot have changed. Cache the result
        // and only re-raycast after the sample point moves far enough to matter.
        // shortcut: floor is assumed static; a moved/edited collider needs a 30 cm step to be seen.
        private const float GroundSampleTolerance = 0.3f;

        private Vector3 lastGroundSampleXZ;
        private float lastGroundFallbackY;
        private float lastGroundResultY;
        private bool hasGroundSampleCache;

        private void InvalidateGroundSample()
        {
            hasGroundSampleCache = false;
        }

        /// <summary>
        /// Finds the walkable floor height at the given XZ coordinate using the mapped floor collider
        /// when available, falling back to upward-facing capture surfaces or fallbackY.
        /// </summary>
        public float SampleGroundY(Vector3 worldXZ, float fallbackY = 0f)
        {
            if (hasGroundSampleCache
                && Mathf.Abs(fallbackY - lastGroundFallbackY) < 0.01f
                && (worldXZ.x - lastGroundSampleXZ.x) * (worldXZ.x - lastGroundSampleXZ.x)
                   + (worldXZ.z - lastGroundSampleXZ.z) * (worldXZ.z - lastGroundSampleXZ.z)
                   < GroundSampleTolerance * GroundSampleTolerance)
            {
                return lastGroundResultY;
            }

            float sampled = SampleGroundYUncached(worldXZ, fallbackY);
            lastGroundSampleXZ = worldXZ;
            lastGroundFallbackY = fallbackY;
            lastGroundResultY = sampled;
            hasGroundSampleCache = true;
            return sampled;
        }

        private float SampleGroundYUncached(Vector3 worldXZ, float fallbackY)
        {
            float chestStartY = Mathf.Max(fallbackY, worldXZ.y) + 1.35f;
            if (walkableFloorCollider != null)
            {
                Ray chestRay = new Ray(new Vector3(worldXZ.x, chestStartY, worldXZ.z), Vector3.down);
                if (walkableFloorCollider.Raycast(chestRay, out RaycastHit chestHit, 8f) && chestHit.normal.y >= 0.35f)
                {
                    return chestHit.point.y;
                }
            }

            Bounds b = WorldBounds;
            float rayTop = b.max.y + 5f;
            float rayDist = b.size.y + 20f;
            Ray downRay = new Ray(new Vector3(worldXZ.x, rayTop, worldXZ.z), Vector3.down);

            int hitCount = Physics.RaycastNonAlloc(downRay, groundHitBuffer, rayDist, ~0, QueryTriggerInteraction.Ignore);
            return SelectGroundY(groundHitBuffer, hitCount, chestStartY, fallbackY);
        }

        private float SelectGroundY(RaycastHit[] hits, int hitCount, float chestStartY, float fallbackY)
        {
            float bestFloorY = float.MinValue;
            float bestCaptureY = float.MinValue;

            for (int i = 0; i < hitCount; i++)
            {
                if (hits[i].normal.y < 0.35f) continue;
                float hitY = hits[i].point.y;

                if (walkableFloorCollider != null && hits[i].collider == walkableFloorCollider)
                {
                    // Prefer highest walkable hit at or below chest height; otherwise lowest upward surface.
                    if (bestFloorY == float.MinValue ||
                        (hitY <= chestStartY && (bestFloorY > chestStartY || hitY > bestFloorY)) ||
                        (bestFloorY > chestStartY && hitY < bestFloorY))
                    {
                        bestFloorY = hitY;
                    }
                    continue;
                }

                if (IsPartOfCaptures(hits[i].transform) && hitY > bestCaptureY)
                {
                    bestCaptureY = hitY;
                }
            }

            if (bestFloorY > float.MinValue) return bestFloorY;
            return bestCaptureY > float.MinValue ? bestCaptureY : fallbackY;
        }

        private bool IsPartOfCaptures(Transform t)
        {
            if (t == null) return false;
            if (t == transform || t.IsChildOf(transform)) return true;
            if (extraCaptureRoots != null)
            {
                for (int i = 0; i < extraCaptureRoots.Length; i++)
                {
                    Transform extra = extraCaptureRoots[i];
                    if (extra != null && (t == extra || t.IsChildOf(extra))) return true;
                }
            }
            return false;
        }
    }
}
