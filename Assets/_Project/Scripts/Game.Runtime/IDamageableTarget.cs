using UnityEngine;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative damageable entity contract in the greybox runtime layer.
    /// </summary>
    public interface IDamageableTarget
    {
        bool IsAlive { get; }
        Vector3 WorldPosition { get; }
        bool ApplyHostDamage(int damage, Vector3 hitPoint);
    }
}
