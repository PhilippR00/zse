using UnityEngine;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Shared lightweight combat tracer LineRenderer helper with leak-free runtime material disposal.
    /// Used by both PlayerCombatBridge and RaiderEnemyController.
    /// </summary>
    public sealed class CombatTracerPresenter
    {
        private readonly string _objectName;
        private LineRenderer _line;
        private Material _runtimeMaterial;
        private float _remainingSeconds;

        public CombatTracerPresenter(string objectName = "CombatTracerLine")
        {
            _objectName = string.IsNullOrEmpty(objectName) ? "CombatTracerLine" : objectName;
        }

        public void Show(Transform parent, Vector3 start, Vector3 end, Color color, float width, float durationSeconds)
        {
            EnsureRenderer(parent);
            if (_line == null)
            {
                return;
            }

            _line.startWidth = width;
            _line.endWidth = width * 0.5f;
            _line.startColor = color;
            _line.endColor = color;
            if (_runtimeMaterial != null)
            {
                _runtimeMaterial.color = color;
            }

            _line.positionCount = 2;
            _line.SetPosition(0, start);
            _line.SetPosition(1, end);
            _line.enabled = true;
            _remainingSeconds = Mathf.Max(0.01f, durationSeconds);
        }

        public void ShowPath(Vector3[] points, int pointCount, float durationSeconds, Color color, float width)
        {
            ShowPath(null, points, pointCount, durationSeconds, color, width);
        }

        public void ShowPath(Transform parent, Vector3[] points, int pointCount, float durationSeconds, Color color, float width)
        {
            if (points == null || pointCount < 2)
            {
                return;
            }

            int clampedCount = Mathf.Min(pointCount, points.Length);
            if (clampedCount < 2)
            {
                return;
            }

            EnsureRenderer(parent);
            if (_line == null)
            {
                return;
            }

            _line.startWidth = width;
            _line.endWidth = width * 0.5f;
            _line.startColor = color;
            _line.endColor = color;
            if (_runtimeMaterial != null)
            {
                _runtimeMaterial.color = color;
            }

            _line.positionCount = clampedCount;
            for (int i = 0; i < clampedCount; i++)
            {
                _line.SetPosition(i, points[i]);
            }

            _line.enabled = true;
            _remainingSeconds = Mathf.Max(0.01f, durationSeconds);
        }

        public void Tick(float deltaTime)
        {
            if (_remainingSeconds <= 0f)
            {
                return;
            }

            _remainingSeconds -= deltaTime;
            if (_remainingSeconds <= 0f && _line != null)
            {
                _line.enabled = false;
            }
        }

        public void Hide()
        {
            _remainingSeconds = 0f;
            if (_line != null)
            {
                _line.enabled = false;
            }
        }

        public void Dispose()
        {
            if (_runtimeMaterial != null)
            {
                Object.Destroy(_runtimeMaterial);
                _runtimeMaterial = null;
            }

            _line = null;
            _remainingSeconds = 0f;
        }

        private void EnsureRenderer(Transform parent)
        {
            if (_line != null)
            {
                return;
            }

            var tracerGo = new GameObject(_objectName);
            if (parent != null)
            {
                tracerGo.transform.SetParent(parent, false);
            }

            _line = tracerGo.AddComponent<LineRenderer>();
            _line.positionCount = 2;
            _line.useWorldSpace = true;
            _line.enabled = false;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader != null)
            {
                _runtimeMaterial = new Material(shader);
                _line.sharedMaterial = _runtimeMaterial;
            }
        }
    }
}
