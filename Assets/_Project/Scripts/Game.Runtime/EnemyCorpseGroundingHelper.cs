using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Grounds killed Humanoid (and procedural-fallback) enemy corpses onto the real surface beneath them
    /// (asphalt, sidewalks, stairs, interior floors, terrain slopes) via zero-GC raycasts in LateUpdate.
    /// Compensates for Unity Humanoid clips with locked root Y (which otherwise leave fallen bodies floating ~0.8–1.0m above ground; BUG-017).
    /// Also gates downward sink by slope-relative pose flatness (Issue #267) so upright/kneeling frames are never buried into floors.
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    internal static class EnemyCorpseGroundingHelper
    {
        private const float CorpseBodyHalfThicknessMeters = 0.095f;
        private const float MaxSlopeTiltDegrees = 28f;

        /// <summary>
        /// Samples ground height &amp; surface normal at <paramref name="worldXZ"/>, ignoring all colliders under <paramref name="ignoreRoot"/>.
        /// Falls back to <see cref="Terrain.activeTerrain"/> when no physics collider is hit.
        /// </summary>
        public static bool SampleGroundSurface(
            Vector3 worldPoint,
            Transform ignoreRoot,
            RaycastHit[] hitBuffer,
            out float groundY,
            out Vector3 groundNormal)
        {
            Vector3 rayOrigin = new Vector3(worldPoint.x, worldPoint.y + 1.35f, worldPoint.z);
            int hitCount = Physics.RaycastNonAlloc(
                rayOrigin,
                Vector3.down,
                hitBuffer,
                3.40f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float bestDist = float.MaxValue;
            int bestIdx = -1;
            for (int i = 0; i < hitCount; i++)
            {
                Collider c = hitBuffer[i].collider;
                if (c == null) continue;
                if (ignoreRoot != null && (c.transform == ignoreRoot || c.transform.IsChildOf(ignoreRoot)))
                    continue;
                if (hitBuffer[i].distance < bestDist)
                {
                    bestDist = hitBuffer[i].distance;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
            {
                groundY = hitBuffer[bestIdx].point.y;
                groundNormal = hitBuffer[bestIdx].normal;
                return true;
            }

            Terrain ter = Terrain.activeTerrain;
            if (ter != null && ter.terrainData != null)
            {
                groundY = ter.SampleHeight(new Vector3(worldPoint.x, 0f, worldPoint.z)) + ter.transform.position.y;
                Vector3 localPos = worldPoint - ter.transform.position;
                Vector3 size = ter.terrainData.size;
                float u = Mathf.Clamp01(localPos.x / Mathf.Max(0.01f, size.x));
                float v = Mathf.Clamp01(localPos.z / Mathf.Max(0.01f, size.z));
                groundNormal = ter.terrainData.GetInterpolatedNormal(u, v);
                return true;
            }

            groundY = worldPoint.y;
            groundNormal = Vector3.up;
            return false;
        }

        /// <summary>
        /// Aligns <paramref name="visualRoot"/> vertically and to the ground slope in <c>LateUpdate</c>
        /// after the Humanoid <see cref="Animator"/> evaluates the <c>Death</c> pose.
        /// </summary>
        public static void ApplyDeadCorpseGrounding(
            Transform root,
            Transform visualRoot,
            Animator animator,
            Vector3 initialVisualLocalPos,
            float fallElapsedSeconds,
            float fallDurationSeconds,
            RaycastHit[] hitBuffer)
        {
            ApplyDeadCorpseGrounding(
                root,
                visualRoot,
                animator,
                initialVisualLocalPos,
                fallElapsedSeconds,
                fallDurationSeconds,
                hitBuffer,
                forceProceduralTip: false,
                out _);
        }

        public static void ApplyDeadCorpseGrounding(
            Transform root,
            Transform visualRoot,
            Animator animator,
            Vector3 initialVisualLocalPos,
            float fallElapsedSeconds,
            float fallDurationSeconds,
            RaycastHit[] hitBuffer,
            bool forceProceduralTip,
            out float poseFlatness01)
        {
            poseFlatness01 = 1f;
            if (root == null || visualRoot == null)
            {
                return;
            }

            float rawProgress = fallDurationSeconds > 0.01f
                ? Mathf.Clamp01(fallElapsedSeconds / fallDurationSeconds)
                : 1f;
            float eased = forceProceduralTip ? 1f : (rawProgress * rawProgress * (3f - 2f * rawProgress));

            bool hasHumanoid = !forceProceduralTip &&
                               animator != null && animator.isActiveAndEnabled &&
                               animator.avatar != null && animator.avatar.isValid && animator.avatar.isHuman;

            Vector3 sampleOrigin = root.position;
            Transform hipsBone = null;
            Transform chestBone = null;
            Transform headBone = null;

            if (hasHumanoid)
            {
                hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
                chestBone = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
                headBone = animator.GetBoneTransform(HumanBodyBones.Head);
                if (hipsBone != null)
                {
                    sampleOrigin = new Vector3(hipsBone.position.x, root.position.y, hipsBone.position.z);
                }
            }

            SampleGroundSurface(sampleOrigin, root, hitBuffer, out float groundY, out Vector3 groundNormal);

            // Sample second point along torso/head so corpses on slopes & stairs rest solidly along their length
            Vector3 probe2Origin = chestBone != null
                ? new Vector3(chestBone.position.x, root.position.y, chestBone.position.z)
                : (sampleOrigin + root.forward * 0.48f);
            if ((probe2Origin - sampleOrigin).sqrMagnitude > 0.02f &&
                SampleGroundSurface(probe2Origin, root, hitBuffer, out float groundY2, out Vector3 groundNormal2))
            {
                groundY = 0.5f * (groundY + groundY2);
                groundNormal = (groundNormal + groundNormal2).normalized;
            }

            // Compute clamped local slope tilt so dead body conforms to slopes/stairs without tipping weirdly
            Vector3 clampedNormal = Vector3.RotateTowards(Vector3.up, groundNormal, MaxSlopeTiltDegrees * Mathf.Deg2Rad, 0f);
            Quaternion worldSlopeDelta = Quaternion.FromToRotation(Vector3.up, clampedNormal);
            Quaternion localSlopeRot = Quaternion.Inverse(root.rotation) * worldSlopeDelta * root.rotation;

            if (hasHumanoid && hipsBone != null)
            {
                // Remove our previous frame's local position/rotation offsets to inspect the raw animated death pose
                Quaternion prevAppliedRot = visualRoot.localRotation;

                // Evaluate raw world positions of key body landmarks before our grounding adjustment
                Vector3 rawHipsW = root.TransformPoint(initialVisualLocalPos + Quaternion.Inverse(prevAppliedRot) * (root.InverseTransformPoint(hipsBone.position) - visualRoot.localPosition));
                Vector3 rawChestW = chestBone != null
                    ? root.TransformPoint(initialVisualLocalPos + Quaternion.Inverse(prevAppliedRot) * (root.InverseTransformPoint(chestBone.position) - visualRoot.localPosition))
                    : rawHipsW;
                Vector3 rawHeadW = headBone != null
                    ? root.TransformPoint(initialVisualLocalPos + Quaternion.Inverse(prevAppliedRot) * (root.InverseTransformPoint(headBone.position) - visualRoot.localPosition))
                    : rawChestW;

                Transform leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                Transform rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                Vector3 rawFeetW = rawHipsW;
                if (leftFoot != null && rightFoot != null)
                {
                    Vector3 rawLF = root.TransformPoint(initialVisualLocalPos + Quaternion.Inverse(prevAppliedRot) * (root.InverseTransformPoint(leftFoot.position) - visualRoot.localPosition));
                    Vector3 rawRF = root.TransformPoint(initialVisualLocalPos + Quaternion.Inverse(prevAppliedRot) * (root.InverseTransformPoint(rightFoot.position) - visualRoot.localPosition));
                    rawFeetW = 0.5f * (rawLF + rawRF);
                }

                // Issue #267: Measure pose flatness along the ground normal so upright/kneeling frames
                // (e.g. while the Death clip is transitioning or culled) are never shoved waist-deep into the floor.
                Vector3 pivotW = root.TransformPoint(initialVisualLocalPos);
                float hProj = Vector3.Dot(rawHipsW - pivotW, clampedNormal);
                float cProj = Vector3.Dot(rawChestW - pivotW, clampedNormal);
                float hdProj = Vector3.Dot(rawHeadW - pivotW, clampedNormal);
                float fProj = Vector3.Dot(rawFeetW - pivotW, clampedNormal);
                float normalSpan = Mathf.Max(Mathf.Max(hProj, cProj), Mathf.Max(hdProj, fProj)) -
                                   Mathf.Min(Mathf.Min(hProj, cProj), Mathf.Min(hdProj, fProj));
                poseFlatness01 = CorpseGroundingRules.ComputePoseFlatness01(normalSpan);

                // Level out any residual nose-down / hips-up bridge angle in the death clip so head, torso, hips & legs all lie flat!
                Quaternion poseLevelLocalRot = Quaternion.identity;
                Vector3 bodySpan = rawHeadW - rawFeetW;
                float horizLen = new Vector2(bodySpan.x, bodySpan.z).magnitude;
                if (horizLen > 0.65f)
                {
                    Vector3 bodyDirFlat = new Vector3(bodySpan.x, 0f, bodySpan.z) / horizLen;
                    Vector3 bodyAxis = bodySpan.normalized;
                    Vector3 targetDirOnSlope = Vector3.ProjectOnPlane(bodyDirFlat, clampedNormal).normalized;
                    if (targetDirOnSlope.sqrMagnitude > 0.25f)
                    {
                        Quaternion worldLevelDelta = Quaternion.FromToRotation(bodyAxis, targetDirOnSlope);
                        worldLevelDelta.ToAngleAxis(out float lvlAngle, out Vector3 lvlAxis);
                        if (lvlAngle > 180f) lvlAngle -= 360f;
                        float clampedLvl = Mathf.Clamp(lvlAngle, -24f, 24f);
                        Quaternion clampedWorldLvl = Quaternion.AngleAxis(clampedLvl, lvlAxis);
                        poseLevelLocalRot = Quaternion.Inverse(root.rotation) * clampedWorldLvl * root.rotation;
                    }
                }

                float rotBlend = eased * poseFlatness01;
                Quaternion targetRot = Quaternion.Slerp(Quaternion.identity, localSlopeRot * poseLevelLocalRot, rotBlend);

                // Ground the torso/hips core (average of hips, chest & feet) solidly onto groundY + CorpseBodyHalfThicknessMeters
                Quaternion worldRotApplied = root.rotation * targetRot * Quaternion.Inverse(root.rotation);
                float rotHipsY = (pivotW + worldRotApplied * (rawHipsW - pivotW)).y;
                float rotChestY = (pivotW + worldRotApplied * (rawChestW - pivotW)).y;
                float rotHeadY = (pivotW + worldRotApplied * (rawHeadW - pivotW)).y;
                float rotFeetY = (pivotW + worldRotApplied * (rawFeetW - pivotW)).y;

                // Use torso/hips core height (not just lowest chin/hand) so pelvis & legs rest flat on asphalt
                float coreY = (rotHipsY + rotChestY) * 0.5f;
                float minLandmarkY = Mathf.Min(Mathf.Min(rotHipsY, rotChestY), Mathf.Min(rotHeadY, rotFeetY));
                float referenceY = Mathf.Lerp(coreY, minLandmarkY, 0.25f);

                float desiredY = groundY + CorpseBodyHalfThicknessMeters;
                float rawDeltaY = Mathf.Clamp(desiredY - referenceY, -1.55f, 0.35f);
                float targetDeltaY = CorpseGroundingRules.ClampVerticalDeltaForPose(rawDeltaY, poseFlatness01);

                Vector3 nextLocalPos = initialVisualLocalPos;
                nextLocalPos.y += targetDeltaY * eased;
                visualRoot.localPosition = nextLocalPos;
                visualRoot.localRotation = targetRot;
            }
            else
            {
                // Procedural fallback (no Animator or stuck-upright timeout): tip horizontal and rest directly on sampled ground surface
                poseFlatness01 = 1f;
                float targetLocalY = (groundY - root.position.y) + CorpseBodyHalfThicknessMeters;
                Vector3 nextLocalPos = initialVisualLocalPos;
                nextLocalPos.y = Mathf.Lerp(initialVisualLocalPos.y, targetLocalY, eased);
                visualRoot.localPosition = nextLocalPos;
                visualRoot.localRotation = localSlopeRot * Quaternion.Euler(Mathf.Lerp(0f, 85f, eased), 0f, 0f);
            }
        }
    }
}
