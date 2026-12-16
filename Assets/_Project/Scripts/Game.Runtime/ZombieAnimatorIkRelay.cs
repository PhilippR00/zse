using UnityEngine;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Lightweight zero-GC relay attached to the child GameObject hosting a Zombie's <see cref="Animator"/>.
    /// Unity only invokes <c>OnAnimatorIK</c> on MonoBehaviours residing on the same GameObject as the Animator,
    /// so this component forwards IK callbacks cleanly to the parent <see cref="ZombieEnemyController"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZombieAnimatorIkRelay : MonoBehaviour
    {
        [SerializeField] private ZombieEnemyController _controller;

        public void Bind(ZombieEnemyController controller)
        {
            _controller = controller;
        }

        private void Awake()
        {
            if (_controller == null)
            {
                _controller = GetComponentInParent<ZombieEnemyController>();
            }
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (_controller != null)
            {
                _controller.HandleAnimatorIK(layerIndex);
            }
        }
    }
}
