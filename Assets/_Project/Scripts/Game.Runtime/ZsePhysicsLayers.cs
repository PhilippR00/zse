using UnityEngine;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Centralized physics layer indices and bitmasks separating movement/navigation blocking geometry
    /// from ballistic and combat line-of-sight raycasts.
    ///
    /// Layer 8 (<see cref="MovementOnlyLayerName"/>) blocks <see cref="CharacterController"/>,
    /// NavMesh baking, spawning overlap probes, and grounding checks (<see cref="MovementAndGroundMask"/>),
    /// while being ignored by firearm, co-op host, raider, zombie, melee-LOS, reverse-shot-blocker,
    /// and impact-decal raycasts (<see cref="BallisticRaycastMask"/>).
    /// </summary>
    public static class ZsePhysicsLayers
    {
        public const int MovementOnlyLayer = 8;
        public const string MovementOnlyLayerName = "MovementOnly";
        public const int MovementOnlyLayerMask = 1 << MovementOnlyLayer;
        public const int BallisticRaycastMask = Physics.DefaultRaycastLayers & ~MovementOnlyLayerMask;
        public const int MovementAndGroundMask = Physics.DefaultRaycastLayers;

        public static bool IsMovementOnly(Collider collider) =>
            collider != null && collider.gameObject.layer == MovementOnlyLayer;
    }
}
