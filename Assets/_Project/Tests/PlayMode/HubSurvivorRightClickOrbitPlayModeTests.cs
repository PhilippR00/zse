using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Verifies Hub "Ausrüstung" (Loadout) tab 3D Survivor orbit drag behavior:
    /// - Right-click drag (button == 1) on paperdoll-open-window rotates _survivorRoot smoothly and stops on release.
    /// - Left-click drag (button == 0) no longer triggers rotation.
    /// - Fallback ambience path (!drivenByAnimator) keeps _survivorOrbitYawOffset additive instead of overwriting it.
    /// </summary>
    [TestFixture]
    public sealed class HubSurvivorRightClickOrbitPlayModeTests
    {
        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_SurvivorOrbit_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);
            ZseGameApp.DestroySingletonForTests();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            if (!string.IsNullOrEmpty(_tempSaveRoot) && Directory.Exists(_tempSaveRoot))
            {
                try { Directory.Delete(_tempSaveRoot, recursive: true); } catch (IOException) { }
            }
        }

        [UnityTest]
        public IEnumerator LoadoutTab_RightClickDragRotatesSurvivor_StopsOnRelease_AndLeftClickDoesNotRotate()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();

            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);
            Assert.That(sceneCtrl.SurvivorRoot, Is.Not.Null, "SurvivorRoot must be assigned in Hub_Bunker.unity.");

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("OrbitTester");
            sceneCtrl.PushStateToUi();
            yield return null;

            ClickButton(ui.Root.Q<Button>("enter-hub-button"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("tab-loadout"));
            yield return null;
            yield return null;

            VisualElement stageWindow = ui.Root.Q("paperdoll-open-window");
            Assert.That(stageWindow, Is.Not.Null, "paperdoll-open-window missing in HubBunkerScreen.uxml.");
            Assert.That(stageWindow.pickingMode, Is.EqualTo(PickingMode.Position), "paperdoll-open-window must have picking-mode Position.");
            Assert.That(stageWindow.worldBound.width, Is.GreaterThan(100f), $"paperdoll-open-window too narrow ({stageWindow.worldBound.width:F1}px).");
            Assert.That(stageWindow.worldBound.height, Is.GreaterThan(180f), $"paperdoll-open-window too short ({stageWindow.worldBound.height:F1}px).");

            Vector2 center = stageWindow.worldBound.center;
            Quaternion initialRot = sceneCtrl.SurvivorRoot.localRotation;

            // 1. Left-click drag (button == 0) MUST NOT rotate the character
            DispatchPointerDown(stageWindow, button: 0, position: center);
            DispatchPointerMove(stageWindow, button: 0, pressedButtons: 1, position: center + new Vector2(120f, 0f));
            DispatchPointerUp(stageWindow, button: 0, position: center + new Vector2(120f, 0f));
            for (int i = 0; i < 6; i++) yield return null;

            Assert.That(sceneCtrl.SurvivorOrbitTargetYawOffset, Is.EqualTo(0f).Within(0.01f),
                "Left-click drag (button == 0) must NOT trigger survivor orbit rotation.");
            Assert.That(Quaternion.Angle(initialRot, sceneCtrl.SurvivorRoot.localRotation), Is.LessThan(2.5f),
                "Survivor root must stay unrotated after left-click drag.");

            // 2. Right-click drag (button == 1) MUST rotate _survivorRoot smoothly
            DispatchPointerDown(stageWindow, button: 1, position: center);
            DispatchPointerMove(stageWindow, button: 1, pressedButtons: 2, position: center + new Vector2(60f, 0f));
            DispatchPointerMove(stageWindow, button: 1, pressedButtons: 2, position: center + new Vector2(140f, 0f));
            for (int i = 0; i < 15; i++) yield return null;

            float targetDuringDrag = sceneCtrl.SurvivorOrbitTargetYawOffset;
            Assert.That(Mathf.Abs(targetDuringDrag), Is.GreaterThan(40f),
                $"Expected significant yaw target after right-click drag, got {targetDuringDrag:F2} deg.");
            Assert.That(Quaternion.Angle(initialRot, sceneCtrl.SurvivorRoot.localRotation), Is.GreaterThan(15f),
                "SurvivorRoot localRotation must visibly rotate during right-click drag.");

            // Left-button release while still holding right button must NOT end right-click drag
            DispatchPointerUp(stageWindow, button: 0, position: center + new Vector2(140f, 0f));
            DispatchPointerMove(stageWindow, button: 1, pressedButtons: 2, position: center + new Vector2(180f, 0f));
            yield return null;
            Assert.That(Mathf.Abs(sceneCtrl.SurvivorOrbitTargetYawOffset), Is.GreaterThan(Mathf.Abs(targetDuringDrag) + 10f),
                "Releasing left mouse button must not cancel active right-click drag.");

            // 3. Releasing right mouse button (button == 1) MUST stop rotation immediately
            DispatchPointerUp(stageWindow, button: 1, position: center + new Vector2(180f, 0f));
            float targetAtRelease = sceneCtrl.SurvivorOrbitTargetYawOffset;

            DispatchPointerMove(stageWindow, button: -1, pressedButtons: 0, position: center + new Vector2(320f, 0f));
            for (int i = 0; i < 5; i++) yield return null;

            Assert.That(sceneCtrl.SurvivorOrbitTargetYawOffset, Is.EqualTo(targetAtRelease).Within(0.01f),
                "Pointer moves after releasing right button must NOT continue rotating survivor.");

            // 4. Fallback ambience path (!drivenByAnimator) must keep orbit yaw additive, not reset it
            Animator anim = sceneCtrl.SurvivorRoot.GetComponentInChildren<Animator>();
            bool hadAnimatorEnabled = anim != null && anim.enabled;
            if (anim != null)
            {
                anim.enabled = false;
            }

            for (int i = 0; i < 6; i++) yield return null;

            float angleWithoutAnimator = Quaternion.Angle(initialRot, sceneCtrl.SurvivorRoot.localRotation);
            Assert.That(angleWithoutAnimator, Is.GreaterThan(15f),
                "Fallback ambience path (!drivenByAnimator) overwrote _survivorOrbitYawOffset instead of keeping it additive.");

            if (anim != null && hadAnimatorEnabled)
            {
                anim.enabled = true;
            }
        }

        private static void DispatchPointerDown(VisualElement target, int button, Vector2 position)
        {
            using var evt = PointerDownEvent.GetPooled();
            evt.target = target;
            SetPointerEventFields(evt, PointerId.mousePointerId, button, button == 1 ? 2 : 1, position);
            target.SendEvent(evt);
        }

        private static void DispatchPointerMove(VisualElement target, int button, int pressedButtons, Vector2 position)
        {
            using var evt = PointerMoveEvent.GetPooled();
            evt.target = target;
            SetPointerEventFields(evt, PointerId.mousePointerId, button, pressedButtons, position);
            target.SendEvent(evt);
        }

        private static void DispatchPointerUp(VisualElement target, int button, Vector2 position)
        {
            using var evt = PointerUpEvent.GetPooled();
            evt.target = target;
            SetPointerEventFields(evt, PointerId.mousePointerId, button, 0, position);
            target.SendEvent(evt);
        }

        private static void SetPointerEventFields<T>(PointerEventBase<T> evt, int pointerId, int button, int pressedButtons, Vector2 position)
            where T : PointerEventBase<T>, new()
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            typeof(PointerEventBase<T>).GetProperty("pointerId", flags)?.SetValue(evt, pointerId);
            typeof(PointerEventBase<T>).GetProperty("button", flags)?.SetValue(evt, button);
            typeof(PointerEventBase<T>).GetProperty("pressedButtons", flags)?.SetValue(evt, pressedButtons);
            typeof(PointerEventBase<T>).GetProperty("position", flags)?.SetValue(evt, (Vector3)position);
            typeof(PointerEventBase<T>).GetProperty("localPosition", flags)?.SetValue(evt, (Vector3)position);
        }

        private static void ClickButton(Button btn)
        {
            Assert.That(btn, Is.Not.Null);
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = btn;
            btn.SendEvent(evt);
        }
    }
}
