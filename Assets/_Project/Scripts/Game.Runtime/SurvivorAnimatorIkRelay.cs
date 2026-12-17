using UnityEngine;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Lightweight zero-GC relay attached to the child GameObject hosting a remote Survivor's <see cref="Animator"/>.
    /// Unity only invokes <c>OnAnimatorIK</c> on MonoBehaviours residing on the same GameObject as the Animator,
    /// so this component forwards IK callbacks cleanly to the parent <see cref="CoopRemotePlayerAvatar"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SurvivorAnimatorIkRelay : MonoBehaviour
    {
        [SerializeField] private CoopRemotePlayerAvatar _avatar;

        public void Bind(CoopRemotePlayerAvatar avatar)
        {
            _avatar = avatar;
        }

        private void Awake()
        {
            if (_avatar == null)
            {
                _avatar = GetComponentInParent<CoopRemotePlayerAvatar>();
            }
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (_avatar != null)
            {
                _avatar.HandleAnimatorIK(layerIndex);
            }
        }
    }
}
