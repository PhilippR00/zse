using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Normalized road-, trail-, and bridge-following route waypoints from Bunker 04
    /// to each deployment sector on <c>T_SectorMap_Suburb.png</c>, plus dashed segment
    /// generation for both 3D tactical map table rendering and 2D UI Toolkit fallback rendering.
    /// Zero static mutable or static readonly reference fields (Unity 6.7 LTS UAL0010/UAL0013 safe).
    /// </summary>
    public static class TacticalMapRoutePlanner
    {
        public readonly struct RouteDashSegment
        {
            public readonly Vector2 StartUv;
            public readonly Vector2 EndUv;

            public RouteDashSegment(Vector2 startUv, Vector2 endUv)
            {
                StartUv = startUv;
                EndUv = endUv;
            }
        }

        /// <summary>
        /// Populates <paramref name="outWaypoints"/> with normalized (u, vTopDown) coordinates
        /// tracing the roads, dirt trails, and river bridges from Bunker 04 to <paramref name="sectorId"/>.
        /// </summary>
        public static void GetRouteWaypoints(
            string sectorId,
            Vector2 homeBaseUv,
            Vector2 targetSectorUv,
            List<Vector2> outWaypoints)
        {
            if (outWaypoints == null)
            {
                return;
            }

            outWaypoints.Clear();
            string key = string.IsNullOrWhiteSpace(sectorId) ? string.Empty : sectorId.Trim().ToLowerInvariant();

            switch (key)
            {
                case "sector_01_lindenstrasse":
                    AddBunkerNorthApproach(outWaypoints, homeBaseUv);
                    outWaypoints.Add(new Vector2(0.195f, 0.365f));
                    outWaypoints.Add(new Vector2(0.205f, 0.415f));
                    outWaypoints.Add(new Vector2(0.220f, 0.460f));
                    outWaypoints.Add(new Vector2(0.240f, 0.505f));
                    outWaypoints.Add(targetSectorUv);
                    break;

                case "sector_02_altstadt":
                    AddBunkerNorthApproach(outWaypoints, homeBaseUv);
                    outWaypoints.Add(new Vector2(0.250f, 0.295f));
                    outWaypoints.Add(new Vector2(0.315f, 0.295f));
                    outWaypoints.Add(new Vector2(0.375f, 0.305f));
                    outWaypoints.Add(new Vector2(0.412f, 0.308f));
                    outWaypoints.Add(targetSectorUv);
                    break;

                case "sector_03_klaerwerk":
                    AddBunkerSouthApproach(outWaypoints, homeBaseUv);
                    outWaypoints.Add(new Vector2(0.232f, 0.665f));
                    outWaypoints.Add(new Vector2(0.254f, 0.662f));
                    outWaypoints.Add(new Vector2(0.282f, 0.700f));
                    outWaypoints.Add(new Vector2(0.315f, 0.738f));
                    outWaypoints.Add(new Vector2(0.342f, 0.768f));
                    outWaypoints.Add(new Vector2(0.368f, 0.745f));
                    outWaypoints.Add(new Vector2(0.405f, 0.744f));
                    outWaypoints.Add(new Vector2(0.435f, 0.768f));
                    outWaypoints.Add(new Vector2(0.468f, 0.805f));
                    outWaypoints.Add(targetSectorUv);
                    break;

                case "sector_04_klinik":
                    AddBunkerNorthApproach(outWaypoints, homeBaseUv);
                    outWaypoints.Add(new Vector2(0.250f, 0.295f));
                    outWaypoints.Add(new Vector2(0.315f, 0.295f));
                    outWaypoints.Add(new Vector2(0.375f, 0.305f));
                    outWaypoints.Add(new Vector2(0.412f, 0.308f));
                    outWaypoints.Add(new Vector2(0.440f, 0.305f));
                    outWaypoints.Add(new Vector2(0.468f, 0.285f));
                    outWaypoints.Add(new Vector2(0.515f, 0.260f));
                    outWaypoints.Add(new Vector2(0.558f, 0.246f)); // North river bridge
                    outWaypoints.Add(new Vector2(0.595f, 0.236f)); // Highway overpass
                    outWaypoints.Add(new Vector2(0.635f, 0.228f));
                    outWaypoints.Add(new Vector2(0.675f, 0.194f));
                    outWaypoints.Add(new Vector2(0.715f, 0.148f));
                    outWaypoints.Add(new Vector2(0.758f, 0.122f));
                    outWaypoints.Add(new Vector2(0.808f, 0.114f));
                    outWaypoints.Add(new Vector2(0.848f, 0.155f));
                    outWaypoints.Add(new Vector2(0.832f, 0.222f));
                    outWaypoints.Add(targetSectorUv);
                    break;

                case "sector_05_bahnhof":
                    AddMiddleBridgeRoute(outWaypoints, homeBaseUv);
                    outWaypoints.Add(targetSectorUv);
                    break;

                case "sector_06_chemiepark":
                    AddMiddleBridgeRoute(outWaypoints, homeBaseUv);
                    outWaypoints.Add(new Vector2(0.690f, 0.510f));
                    outWaypoints.Add(new Vector2(0.742f, 0.484f));
                    outWaypoints.Add(new Vector2(0.805f, 0.460f));
                    outWaypoints.Add(new Vector2(0.848f, 0.452f));
                    outWaypoints.Add(new Vector2(0.864f, 0.505f));
                    outWaypoints.Add(new Vector2(0.866f, 0.595f));
                    outWaypoints.Add(new Vector2(0.858f, 0.678f));
                    outWaypoints.Add(targetSectorUv);
                    break;

                default:
                    outWaypoints.Add(homeBaseUv);
                    outWaypoints.Add(targetSectorUv);
                    break;
            }
        }

        /// <summary>
        /// Splits a normalized polyline into evenly spaced Google-Maps-style dashed segments in aspect-corrected space.
        /// </summary>
        public static void BuildDashedSegments(
            IReadOnlyList<Vector2> waypoints,
            float aspectRatio,
            float dashLengthNormalizedHeight,
            float gapLengthNormalizedHeight,
            List<RouteDashSegment> outSegments)
        {
            if (outSegments == null)
            {
                return;
            }

            outSegments.Clear();
            if (waypoints == null || waypoints.Count < 2)
            {
                return;
            }

            float aspect = Mathf.Max(0.25f, aspectRatio);
            float dashLen = Mathf.Max(0.004f, dashLengthNormalizedHeight);
            float gapLen = Mathf.Max(0.003f, gapLengthNormalizedHeight);

            const int MaxTotalSegments = 256;
            const float MinStepEpsilon = 1e-4f;

            bool inDash = true;
            float phaseRemaining = dashLen;

            for (int i = 0; i < waypoints.Count - 1 && outSegments.Count < MaxTotalSegments; i++)
            {
                Vector2 a = waypoints[i];
                Vector2 b = waypoints[i + 1];
                Vector2 abScaled = new Vector2((b.x - a.x) * aspect, b.y - a.y);
                float segLen = abScaled.magnitude;
                if (segLen < MinStepEpsilon)
                {
                    continue;
                }

                float localPos = 0f;
                int guard = 0;
                while (localPos + MinStepEpsilon < segLen && outSegments.Count < MaxTotalSegments && guard++ < 512)
                {
                    float remainingInSeg = segLen - localPos;
                    float step = Mathf.Min(phaseRemaining, remainingInSeg);
                    if (step < MinStepEpsilon)
                    {
                        inDash = !inDash;
                        phaseRemaining = inDash ? dashLen : gapLen;
                        continue;
                    }

                    if (inDash)
                    {
                        float t0 = localPos / segLen;
                        float t1 = Mathf.Min(1f, (localPos + step) / segLen);
                        outSegments.Add(new RouteDashSegment(
                            Vector2.Lerp(a, b, t0),
                            Vector2.Lerp(a, b, t1)));
                    }

                    localPos += step;
                    phaseRemaining -= step;
                    if (phaseRemaining <= MinStepEpsilon)
                    {
                        inDash = !inDash;
                        phaseRemaining = inDash ? dashLen : gapLen;
                    }
                }
            }
        }

        private static void AddBunkerNorthApproach(List<Vector2> pts, Vector2 homeUv)
        {
            pts.Add(homeUv);
            pts.Add(new Vector2(0.120f, 0.500f));
            pts.Add(new Vector2(0.145f, 0.498f));
            pts.Add(new Vector2(0.140f, 0.450f));
            pts.Add(new Vector2(0.106f, 0.402f));
            pts.Add(new Vector2(0.092f, 0.340f));
            pts.Add(new Vector2(0.096f, 0.298f));
            pts.Add(new Vector2(0.125f, 0.275f));
            pts.Add(new Vector2(0.155f, 0.280f));
            pts.Add(new Vector2(0.195f, 0.295f));
        }

        private static void AddBunkerSouthApproach(List<Vector2> pts, Vector2 homeUv)
        {
            pts.Add(homeUv);
            pts.Add(new Vector2(0.120f, 0.500f));
            pts.Add(new Vector2(0.145f, 0.498f));
            pts.Add(new Vector2(0.150f, 0.545f));
            pts.Add(new Vector2(0.162f, 0.605f));
            pts.Add(new Vector2(0.174f, 0.655f));
            pts.Add(new Vector2(0.192f, 0.692f));
        }

        private static void AddMiddleBridgeRoute(List<Vector2> pts, Vector2 homeUv)
        {
            AddBunkerSouthApproach(pts, homeUv);
            pts.Add(new Vector2(0.235f, 0.658f));
            pts.Add(new Vector2(0.292f, 0.622f));
            pts.Add(new Vector2(0.345f, 0.576f));
            pts.Add(new Vector2(0.376f, 0.532f));
            pts.Add(new Vector2(0.430f, 0.548f));
            pts.Add(new Vector2(0.490f, 0.552f));
            pts.Add(new Vector2(0.532f, 0.552f)); // Middle river bridge
            pts.Add(new Vector2(0.585f, 0.544f)); // Highway overpass
            pts.Add(new Vector2(0.636f, 0.522f)); // Rail crossing
        }
    }
}
