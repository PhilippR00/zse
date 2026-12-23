using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Fair per-segment capsule radii (meters at visual scale 1.0) for bone-following body hitboxes.
    /// Sized to sit just inside the v2 mesh silhouettes (no aim-assist inflation).
    /// </summary>
    public readonly struct BoneHitboxRadii
    {
        public readonly float Torso;
        public readonly float Shoulders;
        public readonly float UpperArm;
        public readonly float ForeArm;
        public readonly float Thigh;
        public readonly float Shin;

        public BoneHitboxRadii(float torso, float shoulders, float upperArm, float foreArm, float thigh, float shin)
        {
            Torso = Mathf.Clamp(torso, 0.08f, 0.32f);
            Shoulders = Mathf.Clamp(shoulders, 0.05f, 0.18f);
            UpperArm = Mathf.Clamp(upperArm, 0.03f, 0.12f);
            ForeArm = Mathf.Clamp(foreArm, 0.03f, 0.11f);
            Thigh = Mathf.Clamp(thigh, 0.04f, 0.14f);
            Shin = Mathf.Clamp(shin, 0.03f, 0.12f);
        }

        public static BoneHitboxRadii ForZombie(EnemyArchetype archetype)
        {
            switch (archetype)
            {
                case EnemyArchetype.Runner:
                    return new BoneHitboxRadii(0.160f, 0.090f, 0.060f, 0.052f, 0.080f, 0.062f);
                case EnemyArchetype.Howler:
                    return new BoneHitboxRadii(0.150f, 0.088f, 0.058f, 0.050f, 0.078f, 0.060f);
                case EnemyArchetype.Riot:
                    // Riot vest + shoulder pads add bulk around chest/shoulders (helmet handled by HeadHitbox radius).
                    return new BoneHitboxRadii(0.205f, 0.112f, 0.068f, 0.058f, 0.088f, 0.068f);
                case EnemyArchetype.Crawler:
                    return new BoneHitboxRadii(0.160f, 0.090f, 0.060f, 0.052f, 0.080f, 0.062f);
                case EnemyArchetype.Bruiser:
                    // Broad-shouldered heavy: wider torso/shoulders and thicker limbs.
                    return new BoneHitboxRadii(0.225f, 0.125f, 0.082f, 0.070f, 0.100f, 0.078f);
                default:
                    return new BoneHitboxRadii(0.170f, 0.095f, 0.064f, 0.054f, 0.084f, 0.064f);
            }
        }

        public static BoneHitboxRadii ForRaider(bool isLeader)
        {
            return isLeader
                ? new BoneHitboxRadii(0.195f, 0.110f, 0.068f, 0.058f, 0.088f, 0.068f)
                : new BoneHitboxRadii(0.180f, 0.100f, 0.064f, 0.055f, 0.085f, 0.065f);
        }
    }

    /// <summary>
    /// Issue #92: Bone-following body hitboxes (torso spine, shoulder line, upper/fore arms, thighs/shins) for
    /// Humanoid enemies. Each segment is a child CapsuleCollider of the enemy root aligned between two animated
    /// Humanoid bones every LateUpdate, so leaning/hunched Mixamo poses, crouched Crawlers, broad Bruisers and
    /// reaching arms stay hittable while the dedicated HeadHitbox remains the only Head zone.
    /// Owned per enemy instance (no static mutable state, UAL0010/UAL0013 safe), 0-GC after binding.
    /// </summary>
    public sealed class CharacterBoneHitboxRig
    {
        public const int SegmentCount = 10;
        public const int TorsoSegment = 0;
        public const int ShouldersSegment = 1;
        public const string HitboxNamePrefix = "Hitbox_";

        private const float RadiusChangeEpsilon = 0.002f;
        private const float HeightChangeEpsilon = 0.01f;

        private readonly Transform _root;
        private readonly CapsuleCollider[] _capsules = new CapsuleCollider[SegmentCount];
        private readonly Transform[] _capsuleTransforms = new Transform[SegmentCount];
        private readonly Transform[] _boneA = new Transform[SegmentCount];
        private readonly Transform[] _boneB = new Transform[SegmentCount];
        private readonly bool[] _segmentActive = new bool[SegmentCount];
        private readonly float[] _baseRadius = new float[SegmentCount];

        private Animator _boundAnimator;
        private bool _hasBindAttempt;
        private bool _isBound;
        private bool _collidersEnabled = true;

        public CharacterBoneHitboxRig(Transform root)
        {
            _root = root;
            SetRadii(BoneHitboxRadii.ForZombie(EnemyArchetype.Walker));
        }

        public bool IsBound => _isBound;
        public Animator BoundAnimator => _boundAnimator;

        public int ActiveSegmentCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < SegmentCount; i++)
                {
                    if (_segmentActive[i])
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public CapsuleCollider GetCapsule(int segment)
        {
            return segment >= 0 && segment < SegmentCount ? _capsules[segment] : null;
        }

        public bool IsSegmentActive(int segment)
        {
            return segment >= 0 && segment < SegmentCount && _segmentActive[segment];
        }

        public bool OwnsCollider(Collider collider)
        {
            if (collider == null)
            {
                return false;
            }

            for (int i = 0; i < SegmentCount; i++)
            {
                if (ReferenceEquals(_capsules[i], collider))
                {
                    return true;
                }
            }

            return false;
        }

        public static string GetSegmentName(int segment)
        {
            switch (segment)
            {
                case 0: return "Hitbox_Torso";
                case 1: return "Hitbox_Shoulders";
                case 2: return "Hitbox_UpperArm_L";
                case 3: return "Hitbox_ForeArm_L";
                case 4: return "Hitbox_UpperArm_R";
                case 5: return "Hitbox_ForeArm_R";
                case 6: return "Hitbox_Thigh_L";
                case 7: return "Hitbox_Shin_L";
                case 8: return "Hitbox_Thigh_R";
                case 9: return "Hitbox_Shin_R";
                default: return "Hitbox_Unknown";
            }
        }

        public void SetRadii(in BoneHitboxRadii radii)
        {
            _baseRadius[0] = radii.Torso;
            _baseRadius[1] = radii.Shoulders;
            _baseRadius[2] = radii.UpperArm;
            _baseRadius[3] = radii.ForeArm;
            _baseRadius[4] = radii.UpperArm;
            _baseRadius[5] = radii.ForeArm;
            _baseRadius[6] = radii.Thigh;
            _baseRadius[7] = radii.Shin;
            _baseRadius[8] = radii.Thigh;
            _baseRadius[9] = radii.Shin;
        }

        /// <summary>
        /// Binds (or re-binds) the rig to a Humanoid Animator, creating/reusing named child capsules under the root.
        /// Segments whose bones are missing (or non-humanoid rigs) are deactivated so they never linger at stale poses.
        /// </summary>
        public void Bind(Animator animator)
        {
            _boundAnimator = animator;
            _hasBindAttempt = true;
            _isBound = false;
            if (_root == null)
            {
                return;
            }

            bool humanoid = animator != null && animator.isHuman && animator.avatar != null && animator.avatar.isValid;
            for (int i = 0; i < SegmentCount; i++)
            {
                _boneA[i] = null;
                _boneB[i] = null;
            }

            if (humanoid)
            {
                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck);
                if (neck == null) neck = animator.GetBoneTransform(HumanBodyBones.UpperChest);
                if (neck == null) neck = animator.GetBoneTransform(HumanBodyBones.Chest);

                Transform upperArmL = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                Transform lowerArmL = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                Transform handL = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                Transform upperArmR = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                Transform lowerArmR = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                Transform handR = animator.GetBoneTransform(HumanBodyBones.RightHand);
                Transform upperLegL = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                Transform lowerLegL = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                Transform footL = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                Transform upperLegR = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                Transform lowerLegR = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                Transform footR = animator.GetBoneTransform(HumanBodyBones.RightFoot);

                AssignSegment(0, hips, neck);
                AssignSegment(1, upperArmL, upperArmR);
                AssignSegment(2, upperArmL, lowerArmL);
                AssignSegment(3, lowerArmL, handL);
                AssignSegment(4, upperArmR, lowerArmR);
                AssignSegment(5, lowerArmR, handR);
                AssignSegment(6, upperLegL, lowerLegL);
                AssignSegment(7, lowerLegL, footL);
                AssignSegment(8, upperLegR, lowerLegR);
                AssignSegment(9, lowerLegR, footR);
            }

            bool anyActive = false;
            for (int i = 0; i < SegmentCount; i++)
            {
                bool valid = _boneA[i] != null && _boneB[i] != null;
                _segmentActive[i] = valid;
                if (valid)
                {
                    EnsureCapsule(i);
                    if (!_capsuleTransforms[i].gameObject.activeSelf)
                    {
                        _capsuleTransforms[i].gameObject.SetActive(true);
                    }

                    _capsules[i].enabled = _collidersEnabled;
                    anyActive = true;
                }
                else
                {
                    if (_capsuleTransforms[i] == null)
                    {
                        Transform existing = _root.Find(GetSegmentName(i));
                        if (existing != null)
                        {
                            _capsuleTransforms[i] = existing;
                            _capsules[i] = existing.GetComponent<CapsuleCollider>();
                        }
                    }

                    if (_capsuleTransforms[i] != null && _capsuleTransforms[i].gameObject.activeSelf)
                    {
                        _capsuleTransforms[i].gameObject.SetActive(false);
                    }
                }
            }

            _isBound = anyActive;
        }

        /// <summary>
        /// Aligns all active capsules to the current animated bone pose. Returns true when the rig (re)bound this call
        /// so the owner can refresh cached collider arrays (death disable / respawn enable).
        /// </summary>
        public bool Sync(Animator animator, float visualScaleFactor)
        {
            bool rebound = false;
            if (!_hasBindAttempt || !ReferenceEquals(animator, _boundAnimator))
            {
                Bind(animator);
                rebound = true;
            }

            if (!_isBound || _root == null)
            {
                return rebound;
            }

            float rootScale = Mathf.Max(0.0001f, Mathf.Abs(_root.lossyScale.y));
            float radiusScale = Mathf.Clamp(visualScaleFactor, 0.5f, 2.0f) / rootScale;
            for (int i = 0; i < SegmentCount; i++)
            {
                if (!_segmentActive[i])
                {
                    continue;
                }

                Transform a = _boneA[i];
                Transform b = _boneB[i];
                if (a == null || b == null)
                {
                    continue;
                }

                Vector3 pa = a.position;
                Vector3 pb = b.position;
                Vector3 axis = pb - pa;
                float len = axis.magnitude;
                Quaternion rot = len > 0.0001f
                    ? Quaternion.FromToRotation(Vector3.up, axis / len)
                    : Quaternion.identity;

                Transform t = _capsuleTransforms[i];
                t.SetPositionAndRotation((pa + pb) * 0.5f, rot);

                float radius = _baseRadius[i] * radiusScale;
                // Torso extends half a radius beyond hips/neck (pelvis + lower neck); limbs/shoulders cover full joint caps.
                float capExtension = i == TorsoSegment ? 1.0f : 2.0f;
                float height = (len / rootScale) + (radius * capExtension);

                CapsuleCollider capsule = _capsules[i];
                if (Mathf.Abs(capsule.radius - radius) > RadiusChangeEpsilon)
                {
                    capsule.radius = radius;
                }

                if (Mathf.Abs(capsule.height - height) > HeightChangeEpsilon)
                {
                    capsule.height = height;
                }
            }

            return rebound;
        }

        public void SetCollidersEnabled(bool enabled)
        {
            _collidersEnabled = enabled;
            for (int i = 0; i < SegmentCount; i++)
            {
                if (_capsules[i] != null)
                {
                    _capsules[i].enabled = enabled && _segmentActive[i];
                }
            }
        }

        private void AssignSegment(int index, Transform a, Transform b)
        {
            if (a == null || b == null || ReferenceEquals(a, b))
            {
                return;
            }

            _boneA[index] = a;
            _boneB[index] = b;
        }

        private void EnsureCapsule(int index)
        {
            if (_capsuleTransforms[index] != null && _capsules[index] != null)
            {
                return;
            }

            string segmentName = GetSegmentName(index);
            Transform existing = _root.Find(segmentName);
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject(segmentName);
                go.transform.SetParent(_root, false);
            }

            go.layer = _root.gameObject.layer;
            go.transform.localScale = Vector3.one;
            CapsuleCollider capsule = go.GetComponent<CapsuleCollider>();
            if (capsule == null)
            {
                capsule = go.AddComponent<CapsuleCollider>();
            }

            capsule.isTrigger = false;
            capsule.direction = 1;
            capsule.center = Vector3.zero;
            capsule.radius = _baseRadius[index];
            capsule.height = Mathf.Max(capsule.radius * 2f, 0.2f);
            _capsuleTransforms[index] = go.transform;
            _capsules[index] = capsule;
        }
    }
}
