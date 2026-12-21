using UnityEngine;
using UnityEngine.Rendering;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Shared lightweight combat tracer LineRenderer helper with leak-free runtime material disposal.
    /// Supports both legacy static lines and Zero-GC animated flying projectile streaks along
    /// parabolic paths for first-person weapons, co-op avatars, and raiders.
    /// </summary>
    public sealed class CombatTracerPresenter
    {
        private const int MaxPathPoints = 64;
        private const float BlendModeAdditive = 2f;
        private const float SurfaceTypeTransparent = 1f;

        private readonly string _objectName;
        private readonly Vector3[] _pathPoints = new Vector3[MaxPathPoints];
        private readonly float[] _cumulativeDistances = new float[MaxPathPoints];
        private readonly Gradient _gradient = new Gradient();
        private readonly GradientColorKey[] _colorKeys = new GradientColorKey[3];
        private readonly GradientAlphaKey[] _alphaKeys = new GradientAlphaKey[3];

        private LineRenderer _line;
        private Material _runtimeMaterial;
        private bool _usingParticleShader;
        private float _remainingSeconds;
        private float _totalDurationSeconds;
        private float _totalPathLength;
        private float _streakLengthMeters;
        private float _baseWidth;
        private int _pathPointCount;
        private bool _isAnimatedStreak;
        private Color _headColor;
        private Color _tailColor;

        public bool IsActive => _remainingSeconds > 0f && _line != null && _line.enabled;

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

            _isAnimatedStreak = false;
            _pathPointCount = 0;
            _totalPathLength = 0f;
            ApplySolidColor(color);

            _line.startWidth = width;
            _line.endWidth = width * 0.5f;
            _line.positionCount = 2;
            _line.SetPosition(0, start);
            _line.SetPosition(1, end);
            _line.enabled = true;
            _totalDurationSeconds = Mathf.Max(0.01f, durationSeconds);
            _remainingSeconds = _totalDurationSeconds;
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

            _isAnimatedStreak = false;
            _pathPointCount = 0;
            _totalPathLength = 0f;
            ApplySolidColor(color);

            _line.startWidth = width;
            _line.endWidth = width * 0.5f;
            _line.positionCount = clampedCount;
            for (int i = 0; i < clampedCount; i++)
            {
                _line.SetPosition(i, points[i]);
            }

            _line.enabled = true;
            _totalDurationSeconds = Mathf.Max(0.01f, durationSeconds);
            _remainingSeconds = _totalDurationSeconds;
        }

        public void ShowAnimatedSegment(
            Transform parent,
            Vector3 start,
            Vector3 end,
            Color headColor,
            Color tailColor,
            float width,
            float speedMps,
            float streakLengthMeters)
        {
            _pathPoints[0] = start;
            _pathPoints[1] = end;
            _cumulativeDistances[0] = 0f;
            _cumulativeDistances[1] = Vector3.Distance(start, end);
            _pathPointCount = 2;
            _totalPathLength = _cumulativeDistances[1];

            BeginAnimatedStreak(
                parent,
                headColor,
                tailColor,
                width,
                speedMps,
                streakLengthMeters,
                minDurationSeconds: 0.045f,
                maxDurationSeconds: 0.28f);
        }

        public void ShowAnimatedStreak(
            Transform parent,
            Vector3[] points,
            int pointCount,
            Color headColor,
            Color tailColor,
            float width,
            float speedMps,
            float streakLengthMeters,
            float minDurationSeconds = 0.045f,
            float maxDurationSeconds = 0.28f)
        {
            if (points == null || pointCount < 2)
            {
                return;
            }

            int clampedCount = Mathf.Min(pointCount, Mathf.Min(points.Length, MaxPathPoints));
            if (clampedCount < 2)
            {
                return;
            }

            float cumulative = 0f;
            _pathPoints[0] = points[0];
            _cumulativeDistances[0] = 0f;
            for (int i = 1; i < clampedCount; i++)
            {
                _pathPoints[i] = points[i];
                cumulative += Vector3.Distance(points[i - 1], points[i]);
                _cumulativeDistances[i] = cumulative;
            }

            _pathPointCount = clampedCount;
            _totalPathLength = cumulative;

            BeginAnimatedStreak(
                parent,
                headColor,
                tailColor,
                width,
                speedMps,
                streakLengthMeters,
                minDurationSeconds,
                maxDurationSeconds);
        }

        public void Tick(float deltaTime)
        {
            if (_remainingSeconds <= 0f)
            {
                return;
            }

            _remainingSeconds -= Mathf.Max(0f, deltaTime);
            if (_remainingSeconds <= 0f)
            {
                _remainingSeconds = 0f;
                if (_line != null)
                {
                    _line.enabled = false;
                }
                return;
            }

            if (_isAnimatedStreak && _line != null)
            {
                UpdateAnimatedStreakVisual();
            }
        }

        public void Hide()
        {
            _remainingSeconds = 0f;
            _isAnimatedStreak = false;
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

            if (_line != null)
            {
                GameObject go = _line.gameObject;
                _line = null;
                if (go != null)
                {
                    Object.Destroy(go);
                }
            }

            _remainingSeconds = 0f;
            _totalDurationSeconds = 0f;
            _pathPointCount = 0;
            _totalPathLength = 0f;
            _isAnimatedStreak = false;
        }

        private void BeginAnimatedStreak(
            Transform parent,
            Color headColor,
            Color tailColor,
            float width,
            float speedMps,
            float streakLengthMeters,
            float minDurationSeconds,
            float maxDurationSeconds)
        {
            if (_pathPointCount < 2 || _totalPathLength < 0.05f)
            {
                Hide();
                return;
            }

            EnsureRenderer(parent);
            if (_line == null)
            {
                return;
            }

            float safeSpeed = Mathf.Max(20f, speedMps);
            float minDur = Mathf.Max(0.02f, minDurationSeconds);
            float maxDur = Mathf.Max(minDur, maxDurationSeconds);
            _streakLengthMeters = Mathf.Clamp(streakLengthMeters, 0.25f, Mathf.Max(0.25f, _totalPathLength));

            float travelSpan = _totalPathLength + (_streakLengthMeters * 0.35f);
            _totalDurationSeconds = Mathf.Clamp(travelSpan / safeSpeed, minDur, maxDur);
            _remainingSeconds = _totalDurationSeconds;
            _baseWidth = Mathf.Max(0.004f, width);
            _headColor = headColor;
            _tailColor = tailColor;
            _isAnimatedStreak = true;

            if (_runtimeMaterial != null)
            {
                if (_usingParticleShader)
                {
                    _runtimeMaterial.SetColor("_BaseColor", Color.white);
                }
                else
                {
                    _runtimeMaterial.color = headColor;
                }
            }

            UpdateAnimatedStreakVisual();
            _line.enabled = true;
        }

        private void UpdateAnimatedStreakVisual()
        {
            float progress = _totalDurationSeconds > 0.0001f
                ? Mathf.Clamp01(1f - (_remainingSeconds / _totalDurationSeconds))
                : 1f;

            float travelSpan = _totalPathLength + (_streakLengthMeters * 0.35f);
            float minHead = Mathf.Min(_totalPathLength, _streakLengthMeters * 0.28f);
            float headDist = Mathf.Clamp(Mathf.Max(minHead, progress * travelSpan), 0.02f, _totalPathLength);
            float tailDist = Mathf.Max(0f, headDist - _streakLengthMeters);
            if (headDist - tailDist < 0.04f)
            {
                tailDist = Mathf.Max(0f, headDist - 0.04f);
            }

            float endFade = progress > 0.72f
                ? Mathf.Clamp01(1f - ((progress - 0.72f) / 0.28f))
                : 1f;

            // Collect tail + interior polyline vertices + head (preserving bullet drop arc)
            int writeIndex = 0;
            Vector3 tailPos = SamplePathAtDistance(tailDist);
            Vector3 headPos = SamplePathAtDistance(headDist);

            // Count vertices first to avoid resizing LineRenderer repeatedly
            int interiorCount = 0;
            for (int i = 1; i < _pathPointCount - 1; i++)
            {
                float d = _cumulativeDistances[i];
                if (d > tailDist + 0.01f && d < headDist - 0.01f)
                {
                    interiorCount++;
                }
            }

            int totalVertices = Mathf.Min(MaxPathPoints, 2 + interiorCount);
            _line.positionCount = totalVertices;
            _line.SetPosition(writeIndex++, tailPos);
            for (int i = 1; i < _pathPointCount - 1 && writeIndex < totalVertices - 1; i++)
            {
                float d = _cumulativeDistances[i];
                if (d > tailDist + 0.01f && d < headDist - 0.01f)
                {
                    _line.SetPosition(writeIndex++, _pathPoints[i]);
                }
            }
            _line.SetPosition(writeIndex, headPos);

            _line.startWidth = _baseWidth * 0.28f;
            _line.endWidth = _baseWidth;

            Color midColor = Color.Lerp(_tailColor, _headColor, 0.52f);
            _colorKeys[0] = new GradientColorKey(_tailColor, 0f);
            _colorKeys[1] = new GradientColorKey(midColor, 0.55f);
            _colorKeys[2] = new GradientColorKey(_headColor, 1f);

            _alphaKeys[0] = new GradientAlphaKey(_tailColor.a * 0.08f * endFade, 0f);
            _alphaKeys[1] = new GradientAlphaKey(Mathf.Lerp(_tailColor.a, _headColor.a, 0.62f) * 0.68f * endFade, 0.55f);
            _alphaKeys[2] = new GradientAlphaKey(_headColor.a * endFade, 1f);

            _gradient.SetKeys(_colorKeys, _alphaKeys);
            _line.colorGradient = _gradient;
        }

        private Vector3 SamplePathAtDistance(float distance)
        {
            if (_pathPointCount <= 0)
            {
                return Vector3.zero;
            }

            if (distance <= 0f || _pathPointCount == 1)
            {
                return _pathPoints[0];
            }

            if (distance >= _totalPathLength)
            {
                return _pathPoints[_pathPointCount - 1];
            }

            for (int i = 1; i < _pathPointCount; i++)
            {
                float segEnd = _cumulativeDistances[i];
                if (distance <= segEnd)
                {
                    float segStart = _cumulativeDistances[i - 1];
                    float segLen = Mathf.Max(0.0001f, segEnd - segStart);
                    float u = Mathf.Clamp01((distance - segStart) / segLen);
                    return Vector3.Lerp(_pathPoints[i - 1], _pathPoints[i], u);
                }
            }

            return _pathPoints[_pathPointCount - 1];
        }

        private void ApplySolidColor(Color color)
        {
            _colorKeys[0] = new GradientColorKey(color, 0f);
            _colorKeys[1] = new GradientColorKey(color, 0.5f);
            _colorKeys[2] = new GradientColorKey(color, 1f);

            _alphaKeys[0] = new GradientAlphaKey(color.a, 0f);
            _alphaKeys[1] = new GradientAlphaKey(color.a, 0.5f);
            _alphaKeys[2] = new GradientAlphaKey(color.a, 1f);

            _gradient.SetKeys(_colorKeys, _alphaKeys);
            _line.colorGradient = _gradient;
            _line.startColor = color;
            _line.endColor = color;

            if (_runtimeMaterial != null)
            {
                if (_usingParticleShader)
                {
                    _runtimeMaterial.SetColor("_BaseColor", Color.white);
                }
                else
                {
                    _runtimeMaterial.color = color;
                }
            }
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
            _line.shadowCastingMode = ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _line.textureMode = LineTextureMode.Stretch;
            _line.numCapVertices = 2;

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader != null)
            {
                _usingParticleShader = true;
                _runtimeMaterial = new Material(shader);
                _runtimeMaterial.SetColor("_BaseColor", Color.white);
                _runtimeMaterial.SetFloat("_Surface", SurfaceTypeTransparent);
                _runtimeMaterial.SetFloat("_Blend", BlendModeAdditive);
                _runtimeMaterial.SetFloat("_ColorMode", 0f);
                _runtimeMaterial.SetFloat("_ZWrite", 0f);
                _runtimeMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                _runtimeMaterial.SetFloat("_DstBlend", (float)BlendMode.One);
                _runtimeMaterial.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                _runtimeMaterial.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
                _runtimeMaterial.SetFloat("_Cull", (float)CullMode.Off);
                _runtimeMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _runtimeMaterial.SetOverrideTag("RenderType", "Transparent");
                _runtimeMaterial.renderQueue = (int)RenderQueue.Transparent;
                _line.sharedMaterial = _runtimeMaterial;
                return;
            }

            _usingParticleShader = false;
            shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader != null)
            {
                _runtimeMaterial = new Material(shader);
                _line.sharedMaterial = _runtimeMaterial;
            }
        }
    }
}
