using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative damageable entity contract in the greybox runtime layer.
    /// </summary>
    public interface IDamageableTarget
    {
        bool IsAlive { get; }
        Vector3 WorldPosition { get; }
        Vector3 HeadWorldPosition { get; }
        float HeadHitRadiusMeters { get; }
        bool ApplyHostDamage(int damage, Vector3 hitPoint);
        bool ApplyHostDamage(int damage, Vector3 hitPoint, Vector3 attackDirection, float knockbackImpulseMeters, CombatHitZone hitZone);
    }
}
