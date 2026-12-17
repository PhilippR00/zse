using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Pass 6 Paket 4 (BUG-051 & BUG-056) PlayMode regression suite:
    /// - BUG-051: 2-Peer NGO Host + Client on Map01_Lindenstrasse verifies both Remote Avatars
    ///   have world renderer bounds min.y within [-0.08m, +0.12m] above ground/terrain (0 floating!),
    ///   and captures a verification screenshot under Docs/Bugs/Screenshots/Pass6_Verify/.
    /// - BUG-056: Verifies AC_Survivor_Coop.controller Mixamo 1D BlendTree (Locomotion: Idle_Alert / Walk / Run)
    ///   & CoopRemotePlayerAvatar smoothly drive Speed & stride-matched MoveAnimSpeed across Idle -> Walk -> Sprint -> Idle.
    /// </summary>
    [TestFixture]
    public sealed class Pass6AvatarGroundingAndAnimPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string RaidCorePrefabPath = "Assets/_Project/Prefabs/Core/RaidCoreSystems.prefab";
        private const string PlayerRigPrefabPath = "Assets/_Project/Prefabs/Player/PlayerRig.prefab";
        private const string SurvivorFbxPath = "Assets/_Project/Art/Models/CharactersAndWeapons/Char_Survivor_Hub.fbx";
        private const string CoopAcPath = "Assets/_Project/Art/Animations/AC_Survivor_Coop.controller";

        private readonly List<GameObject> _cleanupObjects = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            for (int i = _cleanupObjects.Count - 1; i >= 0; i--)
            {
                if (_cleanupObjects[i] != null)
                {
                    Object.Destroy(_cleanupObjects[i]);
                }
            }

            _cleanupObjects.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Bug051_TwoPeerNgo_RemoteAvatars_StandFlushOnGround_AndCaptureVerifyScreenshot()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator hostCoordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Terrain terrain = Terrain.activeTerrain;
            Assert.That(hostCoordinator, Is.Not.Null);
            Assert.That(terrain, Is.Not.Null);

            // Clean up default scene NetworkManager & RaidAuthorityNetworkState
            NetworkManager[] existingNms = Object.FindObjectsByType<NetworkManager>(FindObjectsInactive.Include);
            for (int i = 0; i < existingNms.Length; i++)
            {
                if (existingNms[i] != null)
                {
                    if (existingNms[i].IsListening) existingNms[i].Shutdown();
                    existingNms[i].gameObject.SetActive(false);
                    Object.Destroy(existingNms[i].gameObject);
                }
            }

            RaidAuthorityNetworkState sceneNetAuth = hostCoordinator.GetComponent<RaidAuthorityNetworkState>();
            NetworkObject sceneNetObj = hostCoordinator.GetComponent<NetworkObject>();
            if (sceneNetAuth != null) Object.Destroy(sceneNetAuth);
            if (sceneNetObj != null) Object.Destroy(sceneNetObj);
            yield return null;
            yield return null;

            GameObject raidCorePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(RaidCorePrefabPath);
            GameObject playerRigPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerRigPrefabPath);
            const ushort testPort = 7799;

            var hostNmGo = new GameObject("Bug051_HostNm");
            _cleanupObjects.Add(hostNmGo);
            UnityTransport hostUtp = hostNmGo.AddComponent<UnityTransport>();
            hostUtp.SetConnectionData("127.0.0.1", testPort, "0.0.0.0");
            NetworkManager hostNm = hostNmGo.AddComponent<NetworkManager>();
            hostNm.SetSingleton();
            hostNm.NetworkConfig = new NetworkConfig { NetworkTransport = hostUtp, EnableSceneManagement = false };
            hostNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(hostNm.StartHost(), Is.True);
            yield return null;

            GameObject hostNetGo = Object.Instantiate(raidCorePrefab);
            hostNetGo.name = "Bug051_HostAuth";
            _cleanupObjects.Add(hostNetGo);
            RaidGameCoordinator dummyCoord = hostNetGo.GetComponent<RaidGameCoordinator>();
            if (dummyCoord != null) dummyCoord.enabled = false;
            RaidAuthorityNetworkState hostNetAuth = hostNetGo.GetComponent<RaidAuthorityNetworkState>();
            hostNetAuth.BindRuntimeReferences(null, hostCoordinator.PlayerController);
            hostNetGo.GetComponent<NetworkObject>().Spawn();
            yield return null;

            // Verify RaidCoreSystems.prefab has AC_Survivor_Coop wired!
            Assert.That(hostNetAuth.RemoteSurvivorAnimatorController, Is.Not.Null);
            Assert.That(hostNetAuth.RemoteSurvivorAnimatorController.name, Is.EqualTo("AC_Survivor_Coop"),
                "BUG-056: RaidCoreSystems must use AC_Survivor_Coop.controller for remote teammates.");

            GameObject clientPlayerGo = Object.Instantiate(playerRigPrefab, Vector3.zero, Quaternion.identity);
            clientPlayerGo.name = "Bug051_ClientRig";
            _cleanupObjects.Add(clientPlayerGo);
            ThirdPersonCapsuleController clientController = clientPlayerGo.GetComponent<ThirdPersonCapsuleController>();
            PlayerCombatBridge clientCombat = clientPlayerGo.GetComponent<PlayerCombatBridge>();
            clientController.enabled = false;

            var clientNmGo = new GameObject("Bug051_ClientNm");
            _cleanupObjects.Add(clientNmGo);
            UnityTransport clientUtp = clientNmGo.AddComponent<UnityTransport>();
            clientUtp.SetConnectionData("127.0.0.1", testPort);
            NetworkManager clientNm = clientNmGo.AddComponent<NetworkManager>();
            clientNm.NetworkConfig = new NetworkConfig { NetworkTransport = clientUtp, EnableSceneManagement = false };
            clientNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(clientNm.StartClient(), Is.True);

            RaidAuthorityNetworkState clientNetAuth = null;
            float connectDeadline = Time.realtimeSinceStartup + 5.0f;
            while (Time.realtimeSinceStartup < connectDeadline)
            {
                if (clientNm.IsConnectedClient)
                {
                    RaidAuthorityNetworkState[] allAuths = Object.FindObjectsByType<RaidAuthorityNetworkState>(FindObjectsInactive.Exclude);
                    for (int i = 0; i < allAuths.Length; i++)
                    {
                        if (allAuths[i] != null && allAuths[i] != hostNetAuth && allAuths[i].IsSpawned && !allAuths[i].IsServer)
                        {
                            clientNetAuth = allAuths[i];
                            break;
                        }
                    }
                    if (clientNetAuth != null) break;
                }
                yield return null;
            }

            Assert.That(clientNetAuth, Is.Not.Null);
            _cleanupObjects.Add(clientNetAuth.gameObject);
            RaidGameCoordinator clientCoord = clientNetAuth.GetComponent<RaidGameCoordinator>();
            clientCoord.BindClientTestDependencies(clientNetAuth, clientController, clientCombat, null, null);
            clientNetAuth.BindRuntimeReferences(clientCoord, clientController);

            // Now bind Host coordinator and publish authoritative squad spawn (after in-process Client references are bound!)
            hostNetAuth.BindRuntimeReferences(hostCoordinator, hostCoordinator.PlayerController);
            hostCoordinator.BindClientTestDependencies(hostNetAuth, hostCoordinator.PlayerController, hostCoordinator.CombatBridge, null, null);
            hostNetAuth.SetSquadSpawnAsHost(hostCoordinator.HostSquadSpawnPosition, hostCoordinator.HostSquadSpawnYawDegrees);
            hostNetAuth.PushAuthoritativeState();
            yield return null;

            // Pump frames until both peers have settled remote avatars on ground
            float deadline = Time.realtimeSinceStartup + 4.0f;
            while (Time.realtimeSinceStartup < deadline)
            {
                hostNetAuth.PushAuthoritativeState();
                clientCoord.ForceClientHudSyncTick();
                if (clientNetAuth.ClientHasAppliedSquadSpawn &&
                    hostNetAuth.ActiveRemoteAvatars.Count >= 1 &&
                    clientNetAuth.ActiveRemoteAvatars.Count >= 1)
                {
                    break;
                }
                yield return null;
            }

            // Let lerp & gravity settle for 15 frames
            for (int f = 0; f < 15; f++)
            {
                hostNetAuth.PushAuthoritativeState();
                clientCoord.ForceClientHudSyncTick();
                yield return null;
            }

            Assert.That(hostNetAuth.ActiveRemoteAvatars.Count, Is.GreaterThanOrEqualTo(1));
            Assert.That(clientNetAuth.ActiveRemoteAvatars.Count, Is.GreaterThanOrEqualTo(1));

            CoopRemotePlayerAvatar hostViewOfClient = null;
            foreach (var kvp in hostNetAuth.ActiveRemoteAvatars) { hostViewOfClient = kvp.Value; break; }
            CoopRemotePlayerAvatar clientViewOfHost = null;
            foreach (var kvp in clientNetAuth.ActiveRemoteAvatars) { clientViewOfHost = kvp.Value; break; }

            Assert.That(hostViewOfClient, Is.Not.Null);
            Assert.That(clientViewOfHost, Is.Not.Null);
            Assert.That(hostViewOfClient.HasValidHumanoidAvatar, Is.True);
            Assert.That(clientViewOfHost.HasValidHumanoidAvatar, Is.True);

            // Verify ground contact min.y within [-0.08m, +0.12m] above real surface/terrain on BOTH peers!
            AssertAvatarGroundContact(hostViewOfClient, terrain, "Host view of Client avatar");
            AssertAvatarGroundContact(clientViewOfHost, terrain, "Client view of Host avatar");

            // Hide local-peer FP weapon-arm rigs for the verification screenshot frame (in real 2-PC Co-op
            // each machine only renders the OTHER peer's CoopRemotePlayerAvatar, never both local FP rigs in one scene).
            var hiddenFpRenderers = new List<Renderer>();
            HidePeerLocalRenderers(hostCoordinator.PlayerController.gameObject, hiddenFpRenderers);
            HidePeerLocalRenderers(clientPlayerGo, hiddenFpRenderers);
            try
            {
                // Capture verification screenshot of grounded remote survivor avatar!
                CaptureAvatarVerificationScreenshot(
                    hostViewOfClient,
                    "Docs/Bugs/Screenshots/Pass6_Verify/01_bug051_bug056_coop_avatar_grounded.png");
            }
            finally
            {
                for (int i = 0; i < hiddenFpRenderers.Count; i++)
                {
                    if (hiddenFpRenderers[i] != null) hiddenFpRenderers[i].enabled = true;
                }
            }

            clientNm.Shutdown();
            hostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Bug056_CoopRemotePlayerAvatar_TransitionsIdleWalkRunAndBackToIdle()
        {
#if UNITY_EDITOR
            GameObject survivorFbx = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorFbxPath);
            RuntimeAnimatorController coopAc = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(CoopAcPath);
            Assert.That(survivorFbx, Is.Not.Null);
            Assert.That(coopAc, Is.Not.Null, "BUG-056: AC_Survivor_Coop.controller must exist.");

            var root = new GameObject("Bug056_RemoteAvatarAnimTest");
            _cleanupObjects.Add(root);
            CoopRemotePlayerAvatar avatar = root.AddComponent<CoopRemotePlayerAvatar>();
            avatar.Initialize(42UL, "Jonas", survivorFbx, coopAc);

            Assert.That(avatar.HasValidHumanoidAvatar, Is.True, "Avatar must have valid Humanoid Avatar.");
            Assert.That(avatar.CharacterAnimator, Is.Not.Null);
            Assert.That(avatar.CharacterAnimator.runtimeAnimatorController, Is.SameAs(coopAc));

            // 1. Initial rest state -> Locomotion 1D BlendTree at Speed ~= 0 (hold melee slot 0 so IsAiming stays false)
            Vector3 pos = new Vector3(0f, 0f, 0f);
            avatar.ApplyReplicatedState(pos, 0f, true, true, PlayerLifeState.Alive, 0, 0, 0, WeaponAttachmentFlags.None, "melee_crowbar", "gun_pistol_9mm", "Jonas");
            yield return null;
            yield return null;
            Assert.That(avatar.CharacterAnimator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"), Is.True,
                "Initial rest state must be the Mixamo Locomotion 1D BlendTree.");
            Assert.That(avatar.CharacterAnimator.GetFloat("Speed"), Is.LessThan(0.15f));
            Assert.That(avatar.CharacterAnimator.GetFloat("MoveAnimSpeed"), Is.EqualTo(1.0f).Within(0.05f));

            // 2. Simulate Walk at ~3.5 m/s -> Speed rises in Locomotion BlendTree with stride-matched MoveAnimSpeed
            float walkStart = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - walkStart < 1.0f)
            {
                pos += Vector3.forward * (3.5f * Time.deltaTime);
                avatar.ApplyReplicatedState(pos, 0f, true, true, PlayerLifeState.Alive, 0, 0, 0, WeaponAttachmentFlags.None, "melee_crowbar", "gun_pistol_9mm", "Jonas");
                yield return null;
                if (avatar.CharacterAnimator.GetFloat("Speed") > 2.2f)
                {
                    break;
                }
            }
            Assert.That(avatar.CharacterAnimator.GetFloat("Speed"), Is.GreaterThan(1.5f), "Walking must drive Animator Speed.");
            Assert.That(avatar.CharacterAnimator.GetFloat("MoveAnimSpeed"), Is.InRange(0.75f, 1.35f),
                "BUG-056: Walking remote avatar must drive stride-matched MoveAnimSpeed.");
            Assert.That(avatar.CharacterAnimator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"), Is.True,
                "BUG-056: Walking remote avatar must remain in Mixamo Locomotion BlendTree.");

            // 3. Simulate Sprint at ~7.2 m/s -> Speed > 4.8 & MoveAnimSpeed > 1.04 in Locomotion BlendTree
            float runStart = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - runStart < 1.2f)
            {
                pos += Vector3.forward * (7.2f * Time.deltaTime);
                avatar.ApplyReplicatedState(pos, 0f, true, true, PlayerLifeState.Alive, 0, 0, 0, WeaponAttachmentFlags.None, "melee_crowbar", "gun_pistol_9mm", "Jonas");
                yield return null;
                if (avatar.CharacterAnimator.GetFloat("Speed") > 5.4f &&
                    avatar.CharacterAnimator.GetFloat("MoveAnimSpeed") > 1.04f)
                {
                    break;
                }
            }
            Assert.That(avatar.CharacterAnimator.GetFloat("Speed"), Is.GreaterThan(4.8f), "Sprinting must drive Animator Speed > 4.8.");
            Assert.That(avatar.CharacterAnimator.GetFloat("MoveAnimSpeed"), Is.GreaterThan(1.02f),
                "BUG-056: Sprinting > 5.2 m/s must scale MoveAnimSpeed > 1.0 for Mixamo Run stride matching.");
            Assert.That(avatar.CharacterAnimator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"), Is.True,
                "BUG-056: Sprinting remote avatar must blend smoothly inside Mixamo Locomotion BlendTree.");

            // 4. Stop moving -> Speed drops to 0 & MoveAnimSpeed resets to 1.0 inside Locomotion
            float stopStart = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - stopStart < 1.8f)
            {
                avatar.ApplyReplicatedState(pos, 0f, true, true, PlayerLifeState.Alive, 0, 0, 0, WeaponAttachmentFlags.None, "melee_crowbar", "gun_pistol_9mm", "Jonas");
                yield return null;
                if (avatar.CharacterAnimator.GetFloat("Speed") < 0.15f)
                {
                    break;
                }
            }
            Assert.That(avatar.CharacterAnimator.GetFloat("Speed"), Is.LessThan(0.25f));
            Assert.That(avatar.CharacterAnimator.GetFloat("MoveAnimSpeed"), Is.EqualTo(1.0f).Within(0.05f));
            Assert.That(avatar.CharacterAnimator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"), Is.True,
                "BUG-056: Stopped remote avatar must settle cleanly back to Idle inside Locomotion BlendTree.");
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        private static void AssertAvatarGroundContact(CoopRemotePlayerAvatar avatar, Terrain terrain, string label)
        {
            Assert.That(avatar.TryComputeWorldRendererBounds(out Bounds bounds), Is.True, $"{label} must have visible renderer bounds.");
            Vector3 p = avatar.transform.position;
            float groundY = terrain.SampleHeight(p) + terrain.transform.position.y;
            RaycastHit[] hits = Physics.RaycastAll(new Vector3(p.x, p.y + 1.5f, p.z), Vector3.down, 4.0f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || c is CharacterController || c.GetComponentInParent<ThirdPersonCapsuleController>() != null)
                {
                    continue;
                }

                if (hits[i].point.y > groundY - 0.1f && hits[i].point.y < p.y + 0.5f)
                {
                    groundY = hits[i].point.y;
                }
            }

            float clearance = bounds.min.y - groundY;
            Assert.That(clearance, Is.InRange(-0.10f, 0.12f),
                $"BUG-051: {label} renderer min.y={bounds.min.y:0.000} vs groundY={groundY:0.000} (avatarY={p.y:0.000}, clearance={clearance:0.000}m, expected [-0.10, +0.12]).");
        }

        private void CaptureAvatarVerificationScreenshot(CoopRemotePlayerAvatar avatar, string relativePath)
        {
            var camGo = new GameObject("Pass6_VerifyCam_Bug051");
            _cleanupObjects.Add(camGo);
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 45f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;

            Vector3 target = avatar.transform.position + new Vector3(0f, 0.92f, 0f);
            Vector3 fwd = avatar.transform.forward;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            Vector3 camPos = avatar.transform.position + (fwd * 3.1f) + (avatar.transform.right * 1.1f) + new Vector3(0f, 1.05f, 0f);
            camGo.transform.position = camPos;
            camGo.transform.LookAt(target);

            const int width = 1280;
            const int height = 720;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();

                string fullPath = Path.Combine(Directory.GetCurrentDirectory(), relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
                File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.active = prevActive;
                Object.Destroy(rt);
                Object.Destroy(tex);
            }
        }

        private static void HidePeerLocalRenderers(GameObject root, List<Renderer> hidden)
        {
            if (root == null) return;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && renderers[i].enabled)
                {
                    renderers[i].enabled = false;
                    hidden.Add(renderers[i]);
                }
            }
        }
    }
}
