using UnityEngine;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Lightweight zero-GC relay attached to the child GameObject hosting a Raider's <see cref="Animator"/>.
    /// Unity only invokes <c>OnAnimatorIK</c> on MonoBehaviours residing on the same GameObject as the Animator,
    /// so this component forwards IK callbacks cleanly to the parent <see cref="RaiderEnemyController"/>.
    /// Zero static fields (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RaiderAnimatorIkRelay : MonoBehaviour
    {
        [SerializeField] private RaiderEnemyController _raider;

        public void Bind(RaiderEnemyController raider)
        {
            _raider = raider;
        }

        private void Awake()
        {
            if (_raider == null)
            {
                _raider = GetComponentInParent<RaiderEnemyController>();
            }
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (_raider != null)
            {
                _raider.HandleAnimatorIK(layerIndex);
            }
        }
    }
}
