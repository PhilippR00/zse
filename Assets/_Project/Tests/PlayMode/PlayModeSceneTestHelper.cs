using System.Collections;
using Unity.Netcode;
using UnityEngine;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Shared cleanup helper ensuring NGO NetworkManager shuts down and releases UDP sockets cleanly between scene PlayMode tests.
    /// </summary>
    internal static class PlayModeSceneTestHelper
    {
        public static IEnumerator ShutdownNetworkManagers()
        {
            SceneLoadingOverlayController.DestroySingletonForTests();
            NetworkManager[] managers = Object.FindObjectsByType<NetworkManager>(FindObjectsInactive.Include);
            for (int i = 0; i < managers.Length; i++)
            {
                NetworkManager nm = managers[i];
                if (nm != null && nm.IsListening)
                {
                    nm.Shutdown();
                }
            }

            float deadline = Time.realtimeSinceStartup + 2.0f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool anyBusy = false;
                for (int i = 0; i < managers.Length; i++)
                {
                    if (managers[i] != null && (managers[i].ShutdownInProgress || managers[i].IsListening))
                    {
                        anyBusy = true;
                        break;
                    }
                }

                if (!anyBusy)
                {
                    break;
                }

                yield return null;
            }

            for (int i = 0; i < managers.Length; i++)
            {
                if (managers[i] != null)
                {
                    Object.Destroy(managers[i].gameObject);
                }
            }

            yield return null;
        }
    }
}
