using System;
using UnityEngine;

/// <summary>
/// 하이브리드 실감형 VR 커튼 물리 시뮬레이터 (물리 커튼링 + 호 길이 보존 3D 원통 주름 + 중량 펜듈럼 드레이프).
/// - 2D 평면 격자 스프링의 '종이 구김/떨림' 문제를 구조적으로 완전히 제거했습니다.
/// - 상단 커튼봉 위 12개 물리 링이 질량·레일 마찰·링 간 연쇄 충돌/장력으로 미끄러집니다.
/// - 인접 링 간격이 좁아질수록 남는 천 길이(호 길이)가 정확히 계산되어 깊고 둥근 3D S-커브 원통 주름으로 말립니다.
/// - 각 주름 기둥은 중량 펜듈럼 관성을 가져, 커튼을 젖힐 때 아랫단이 묵직하게 한 박자 늦게 따라오다 부드럽게 안착합니다.
/// - 양손 3D 소프트 그랩(놓을 때 자연스러운 중력 스윙 감쇠 포함)과 손·어깨 스침 곡면 변형을 지원합니다.
/// - 완전 자유 물리 모드: 자동 열림/닫힘 없이 밀어 둔 위치에 레일 마찰로 차분히 멈춥니다.
/// </summary>
[RequireComponent(typeof(ProceduralCurtainMesh), typeof(MeshFilter))]
public class CurtainClothPhysics : MonoBehaviour
{
    [Header("상단 물리 커튼링 (1D 레일 물리)")]
    [Range(6, 18)] public int ringCount = 12;
    [Tooltip("좌측으로 끝까지 모였을 때 남는 최소 가로 폭 비율")]
    [Range(0.10f, 0.30f)] public float minStackedWidthRatio = 0.15f;
    [Tooltip("레일 정지 마찰력 (손을 놓았을 때 미끄러지지 않고 차분히 멈추는 힘)")]
    [Range(0.2f, 6.0f)] public float railStaticFriction = 1.6f;
    [Tooltip("레일 슬라이드 점성 감쇠 (묵직한 드래그 감각)")]
    [Range(2f, 18f)] public float railDrag = 8.5f;

    [Header("3D 원통 주름 (호 길이 보존 S-커브)")]
    [Tooltip("닫혀 있을 때도 유지되는 은은한 기본 수직 주름 깊이 (m)")]
    [Range(0.005f, 0.05f)] public float basePleatDepth = 0.022f;
    [Tooltip("완전히 접혔을 때 앞뒤로 말려 들어가는 최대 원통 주름 깊이 (m)")]
    [Range(0.04f, 0.18f)] public float maxPleatDepth = 0.115f;
    [Tooltip("주름 기둥의 둥근 원통형 수평 모임 강도")]
    [Range(0f, 0.45f)] public float pleatRoundness = 0.24f;

    [Header("묵직한 천 관성 & 펜듈럼 흔들림")]
    [Tooltip("상단 링이 이동할 때 아랫단이 뒤처지며 끌려오는 관성 비율")]
    [Range(0.1f, 1.5f)] public float hemInertiaLag = 0.52f;
    [Tooltip("펜듈럼 복원 강성 (낮을수록 묵직하고 천천히 흔들림)")]
    [Range(6f, 40f)] public float pendulumStiffness = 15.0f;
    [Tooltip("펜듈럼 감쇠 (높을수록 팔락이지 않고 차분히 가라앉음)")]
    [Range(2f, 12f)] public float pendulumDamping = 5.8f;

    [Header("3D 손 잡기 & 스침 충돌")]
    [Tooltip("손으로 잡았을 때 부드럽게 끌려오는 수평 영향 범위 (UV 0~1)")]
    [Range(0.08f, 0.35f)] public float grabHorizontalSpread = 0.20f;
    [Tooltip("손으로 잡았을 때 부드럽게 끌려오는 수직 영향 범위 (UV 0~1)")]
    [Range(0.15f, 0.65f)] public float grabVerticalSpread = 0.42f;
    [Tooltip("손으로 당길 때 상단 커튼링이 따라오는 스프링 강성")]
    [Range(10f, 80f)] public float handToRingSpring = 42.0f;
    [Tooltip("바닥 보호 높이 (m)")]
    public float floorY = 0.015f;
    public float handColliderRadius = 0.105f;
    public float bodyColliderRadius = 0.21f;

    public bool SimulationActive { get; private set; }
    public float OpenProgress { get; private set; }
    public float CurrentRightEdgeX => _initialized ? _ringX[_ringCount - 1] : transform.position.x;
    public float LeftAnchorX => _rodMinX;
    public float InitialRightEdgeX => _rodMaxX;

    private struct GrabSlot
    {
        public bool active;
        public float grabU;
        public float grabV;
        public Vector3 handPos;
        public Vector3 smoothedHandPos;
        public Vector3 grabOffset;
        // Released smooth spring-damper state so fabric swings down heavily after letting go
        public Vector3 currentPull;
        public Vector3 pullVel;
        public float lastRingX;
        public float hapticAccum;
    }

    private ProceduralCurtainMesh _pcm;
    private Mesh _mesh;
    private int _cols;
    private int _rows;
    private int _stride;
    private int _vertCount;

    private int _ringCount;
    private float[] _ringX;
    private float[] _ringVelX;
    private float[] _ringPrevVelX;
    private float[] _swayX;
    private float[] _swayVelX;
    private float[] _swayZ;
    private float[] _swayVelZ;

    private float _rodMinX;
    private float _rodMaxX;
    private float _rodY;
    private float _rodZ;
    private float _curtainHeight;
    private float _restRingSpacing;
    private float _minRingSpacing;

    private float[] _colU;
    private float[] _rowV;
    private float[] _colTopSag;
    private float[] _colBottomRipple;

    private Vector3[] _worldPosBuffer;
    private Vector3[] _localPosBuffer;
    private Vector3[] _localNormalBuffer;

    private GrabSlot[] _grabs;
    private bool _initialized;

    private bool _hasLeftHandCol;
    private Vector3 _leftHandColPos;
    private bool _hasRightHandCol;
    private Vector3 _rightHandColPos;
    private bool _hasBodyCol;
    private Vector3 _bodyTopPos;
    private Vector3 _bodyBotPos;

    private bool _editorAutoPulling;

    private void Awake()
    {
        _pcm = GetComponent<ProceduralCurtainMesh>();
        EnsureGrabSlots();
    }

    private void EnsureGrabSlots()
    {
        if (_grabs != null && _grabs.Length == 3) return;
        _grabs = new GrabSlot[3];
    }

    private void Start()
    {
        InitializeCloth();
    }

    public void InitializeCloth()
    {
        EnsureGrabSlots();
        if (_pcm == null) _pcm = GetComponent<ProceduralCurtainMesh>();
        if (_pcm == null) return;

        if (_pcm.RuntimeMesh == null) _pcm.Rebuild();
        _mesh = _pcm.RuntimeMesh;
        if (_mesh == null) return;

        _cols = _pcm.Columns;
        _rows = _pcm.Rows;
        _stride = _cols + 1;
        _vertCount = (_cols + 1) * (_rows + 1);

        Vector3[] srcVerts = _mesh.vertices;
        if (srcVerts == null || srcVerts.Length != _vertCount)
        {
            _pcm.Rebuild();
            _mesh = _pcm.RuntimeMesh;
            srcVerts = _mesh.vertices;
        }

        _worldPosBuffer = new Vector3[_vertCount];
        _localPosBuffer = new Vector3[_vertCount];
        _localNormalBuffer = new Vector3[_vertCount];
        _colU = new float[_stride];
        _rowV = new float[_rows + 1];
        _colTopSag = new float[_stride];
        _colBottomRipple = new float[_stride];

        for (int c = 0; c <= _cols; c++) _colU[c] = (float)c / _cols;
        for (int r = 0; r <= _rows; r++) _rowV[r] = (float)r / _rows;

        // Read world-space curtain bounds directly from initial ProceduralCurtainMesh
        int topLeftIdx = _rows * _stride;
        int topRightIdx = _rows * _stride + _cols;
        Vector3 wTL = transform.TransformPoint(srcVerts[topLeftIdx]);
        Vector3 wTR = transform.TransformPoint(srcVerts[topRightIdx]);
        Vector3 wBL = transform.TransformPoint(srcVerts[0]);

        _rodMinX = Mathf.Min(wTL.x, wTR.x);
        _rodMaxX = Mathf.Max(wTL.x, wTR.x);
        _rodY = 0.5f * (wTL.y + wTR.y);
        _rodZ = transform.position.z;
        _curtainHeight = Mathf.Max(0.2f, _rodY - wBL.y);

        // Preserve organic subtle top catenary & bottom hem wave from ProceduralCurtainMesh
        for (int c = 0; c <= _cols; c++)
        {
            Vector3 wTop = transform.TransformPoint(srcVerts[_rows * _stride + c]);
            Vector3 wBot = transform.TransformPoint(srcVerts[c]);
            _colTopSag[c] = Mathf.Clamp(_rodY - wTop.y, 0f, 0.10f);
            _colBottomRipple[c] = Mathf.Clamp(wBot.y - wBL.y, -0.04f, 0.04f);
        }

        // Initialize physical sliding curtain rings along the top rod
        _ringCount = Mathf.Clamp(ringCount, 6, 20);
        _ringX = new float[_ringCount];
        _ringVelX = new float[_ringCount];
        _ringPrevVelX = new float[_ringCount];
        _swayX = new float[_ringCount];
        _swayVelX = new float[_ringCount];
        _swayZ = new float[_ringCount];
        _swayVelZ = new float[_ringCount];

        float totalWidth = Mathf.Max(0.1f, _rodMaxX - _rodMinX);
        _restRingSpacing = totalWidth / (_ringCount - 1);
        _minRingSpacing = (totalWidth * minStackedWidthRatio) / (_ringCount - 1);

        for (int k = 0; k < _ringCount; k++)
        {
            _ringX[k] = _rodMinX + _restRingSpacing * k;
            _ringVelX[k] = 0f;
            _ringPrevVelX[k] = 0f;
            _swayX[k] = 0f;
            _swayVelX[k] = 0f;
            _swayZ[k] = 0f;
            _swayVelZ[k] = 0f;
        }

        // Reset grabs
        for (int g = 0; g < _grabs.Length; g++)
        {
            _grabs[g].active = false;
            _grabs[g].currentPull = Vector3.zero;
            _grabs[g].pullVel = Vector3.zero;
        }

        // Evaluate initial world positions cleanly so raycast/grab queries work immediately
        EvaluateCurtainGeometry(applyToMesh: false);
        _mesh.MarkDynamic();
        OpenProgress = 0f;
        _initialized = true;
    }

    public void SetSimulationActive(bool active)
    {
        if (!_initialized) InitializeCloth();
        SimulationActive = active;
        if (_pcm != null)
        {
            _pcm.SetShaderWindAmplitude(active ? 0f : 0.012f);
        }
        if (active)
        {
            EvaluateCurtainGeometry(applyToMesh: true);
        }
    }

    public void StartEditorPhysicalAutoOpen()
    {
        if (!SimulationActive) SetSimulationActive(true);
        _editorAutoPulling = true;
    }

    public void SetExternalColliders(
        bool hasLeftHand, Vector3 leftHandPos,
        bool hasRightHand, Vector3 rightHandPos,
        bool hasBody, Vector3 headWorldPos)
    {
        _hasLeftHandCol = hasLeftHand;
        _leftHandColPos = leftHandPos;
        _hasRightHandCol = hasRightHand;
        _rightHandColPos = rightHandPos;
        _hasBodyCol = hasBody;
        if (hasBody)
        {
            _bodyTopPos = new Vector3(headWorldPos.x, Mathf.Max(floorY + 0.25f, headWorldPos.y - 0.05f), headWorldPos.z);
            _bodyBotPos = new Vector3(headWorldPos.x, floorY + 0.12f, headWorldPos.z);
        }
    }

    public bool FindClosestVertex(Vector3 worldPos, out int closestIndex, out float closestDist)
    {
        closestIndex = -1;
        closestDist = float.MaxValue;
        if (!_initialized) return false;

        float bestSqr = float.MaxValue;
        for (int i = 0; i < _vertCount; i++)
        {
            float d2 = (_worldPosBuffer[i] - worldPos).sqrMagnitude;
            if (d2 < bestSqr)
            {
                bestSqr = d2;
                closestIndex = i;
            }
        }
        closestDist = Mathf.Sqrt(bestSqr);
        return closestIndex >= 0;
    }

    public bool FindClosestVertexToRay(Ray ray, float maxRayDist, out int closestIndex, out Vector3 hitPoint)
    {
        closestIndex = -1;
        hitPoint = Vector3.zero;
        if (!_initialized) return false;

        float bestDistToRay = maxRayDist;
        for (int i = 0; i < _vertCount; i++)
        {
            Vector3 toPt = _worldPosBuffer[i] - ray.origin;
            float proj = Vector3.Dot(toPt, ray.direction);
            if (proj <= 0.05f || proj > 8f) continue;
            Vector3 closestOnRay = ray.origin + ray.direction * proj;
            float dist = Vector3.Distance(_worldPosBuffer[i], closestOnRay);
            if (dist < bestDistToRay)
            {
                bestDistToRay = dist;
                closestIndex = i;
                hitPoint = _worldPosBuffer[i];
            }
        }
        return closestIndex >= 0;
    }

    public bool TryBeginGrab(int slotIndex, Vector3 worldHandPos, float maxGrabRadius)
    {
        if (!_initialized || slotIndex < 0 || slotIndex >= _grabs.Length) return false;
        if (!FindClosestVertex(worldHandPos, out int centerIdx, out float dist)) return false;
        if (dist > maxGrabRadius) return false;

        BeginGrabAtVertex(slotIndex, centerIdx, worldHandPos);
        return true;
    }

    public void BeginGrabAtVertex(int slotIndex, int centerIdx, Vector3 worldHandPos)
    {
        if (!_initialized || slotIndex < 0 || slotIndex >= _grabs.Length) return;
        if (centerIdx < 0 || centerIdx >= _vertCount) return;

        int c = centerIdx % _stride;
        int r = centerIdx / _stride;

        ref GrabSlot slot = ref _grabs[slotIndex];
        slot.active = true;
        slot.grabU = _colU[c];
        slot.grabV = _rowV[r];
        slot.handPos = worldHandPos;
        slot.smoothedHandPos = worldHandPos;
        slot.grabOffset = _worldPosBuffer[centerIdx] - worldHandPos;
        slot.lastRingX = SampleRingX(slot.grabU);
        slot.hapticAccum = 0f;
    }

    public float UpdateGrab(int slotIndex, Vector3 worldHandPos)
    {
        if (slotIndex < 0 || slotIndex >= _grabs.Length) return 0f;
        ref GrabSlot slot = ref _grabs[slotIndex];
        if (!slot.active) return 0f;

        slot.handPos = worldHandPos;
        float curX = SampleRingX(slot.grabU);
        float moved = Mathf.Abs(curX - slot.lastRingX);
        slot.lastRingX = curX;
        slot.hapticAccum += moved;

        if (slot.hapticAccum >= 0.045f)
        {
            float pulse = slot.hapticAccum;
            slot.hapticAccum = 0f;
            return pulse;
        }
        return 0f;
    }

    public void EndGrab(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= _grabs.Length) return;
        _grabs[slotIndex].active = false;
    }

    public bool IsSlotGrabbing(int slotIndex)
    {
        return slotIndex >= 0 && slotIndex < _grabs.Length && _grabs[slotIndex].active;
    }

    private void Update()
    {
        if (!_initialized || !SimulationActive) return;

        float dt = Mathf.Min(Time.deltaTime, 1f / 45f);
        if (dt <= 1e-5f) return;

        StepSimulation(dt);
        EvaluateCurtainGeometry(applyToMesh: true);
        UpdateOpenProgress();
    }

    private void StepSimulation(float dt)
    {
        // 1. Update smoothed grab hands & released pull spring-damper
        float handAlpha = 1f - Mathf.Exp(-24f * dt);
        for (int g = 0; g < _grabs.Length; g++)
        {
            ref GrabSlot slot = ref _grabs[g];
            if (slot.active)
            {
                slot.smoothedHandPos = Vector3.Lerp(slot.smoothedHandPos, slot.handPos, handAlpha);
                Vector3 desiredPoint = slot.smoothedHandPos + slot.grabOffset;
                Vector3 basePoint = EvaluateBasePoint(slot.grabU, slot.grabV);
                Vector3 targetPull = desiredPoint - basePoint;

                // Clamp pull so fabric never stretches unnaturally far from rod
                targetPull.x = Mathf.Clamp(targetPull.x, -0.32f, 0.32f);
                targetPull.y = Mathf.Clamp(targetPull.y, -0.10f, 0.26f);
                targetPull.z = Mathf.Clamp(targetPull.z, -0.45f, 0.45f);

                Vector3 prevPull = slot.currentPull;
                slot.currentPull = Vector3.Lerp(slot.currentPull, targetPull, 1f - Mathf.Exp(-20f * dt));
                slot.pullVel = (slot.currentPull - prevPull) / dt;

                // Drive physical top rings smoothly via horizontal hand pull
                float handTargetX = Mathf.Clamp(desiredPoint.x, _rodMinX, _rodMaxX);
                float anchorRingPos = slot.grabU * (_ringCount - 1);
                int centerRing = Mathf.Clamp(Mathf.RoundToInt(anchorRingPos), 1, _ringCount - 1);
                float dx = handTargetX - _ringX[centerRing];

                // When sweeping left, carry grabbed ring & trailing right rings smoothly along the rod
                int startK = Mathf.Max(1, centerRing - 2);
                int endK = dx < 0f ? (_ringCount - 1) : Mathf.Min(_ringCount - 1, centerRing + 2);
                for (int k = startK; k <= endK; k++)
                {
                    float weight;
                    if (k < centerRing)
                    {
                        weight = 1f - (centerRing - k) / 3f;
                    }
                    else if (dx < 0f)
                    {
                        float frac = (k - centerRing) / Mathf.Max(1f, (_ringCount - 1) - centerRing);
                        weight = Mathf.Lerp(1f, 0.85f, frac);
                    }
                    else
                    {
                        weight = 1f - (k - centerRing) / 3f;
                    }
                    _ringVelX[k] += dx * handToRingSpring * weight * dt;
                }
            }
            else if (slot.currentPull.sqrMagnitude > 1e-7f || slot.pullVel.sqrMagnitude > 1e-7f)
            {
                // Critically damped heavy linen return swing after releasing hand
                Vector3 acc = -slot.currentPull * (pendulumStiffness * 1.15f) - slot.pullVel * (pendulumDamping * 1.25f);
                slot.pullVel += acc * dt;
                slot.currentPull += slot.pullVel * dt;

                if (slot.currentPull.sqrMagnitude < 1e-6f && slot.pullVel.sqrMagnitude < 1e-5f)
                {
                    slot.currentPull = Vector3.zero;
                    slot.pullVel = Vector3.zero;
                }
            }
        }

        // Editor E-key physical auto-open helper
        if (_editorAutoPulling)
        {
            float targetRightX = _rodMinX + _minRingSpacing * (_ringCount - 1) + 0.05f;
            if (_ringX[_ringCount - 1] <= targetRightX)
            {
                _editorAutoPulling = false;
            }
            else
            {
                for (int k = _ringCount - 3; k < _ringCount; k++)
                {
                    if (k > 0) _ringVelX[k] -= 5.5f * dt;
                }
            }
        }

        // 2. Step physical 1D curtain rings on top rod (friction + ring stacking + max-span tension)
        int substeps = 4;
        float subDt = dt / substeps;
        float railDamp = Mathf.Exp(-railDrag * subDt);
        float staticCut = railStaticFriction * subDt;

        for (int s = 0; s < substeps; s++)
        {
            _ringX[0] = _rodMinX;
            _ringVelX[0] = 0f;

            for (int k = 1; k < _ringCount; k++)
            {
                _ringPrevVelX[k] = _ringVelX[k];
                float v = _ringVelX[k] * railDamp;

                // Coulomb static friction brings rings to a crisp, dead-calm halt when untouched
                if (Mathf.Abs(v) <= staticCut)
                {
                    v = 0f;
                }
                else
                {
                    v -= Mathf.Sign(v) * staticCut * 0.45f;
                }

                v = Mathf.Clamp(v, -2.8f, 2.8f);
                _ringVelX[k] = v;
                _ringX[k] += v * subDt;
            }

            // Enforce ring-to-ring bumper stacking (min spacing) & inextensible cloth span (max spacing)
            for (int iter = 0; iter < 4; iter++)
            {
                _ringX[0] = _rodMinX;
                // Forward pass (left -> right)
                for (int k = 1; k < _ringCount; k++)
                {
                    float minX = _ringX[k - 1] + _minRingSpacing;
                    float maxX = _ringX[k - 1] + _restRingSpacing;
                    if (_ringX[k] < minX)
                    {
                        float push = minX - _ringX[k];
                        if (k - 1 > 0)
                        {
                            _ringX[k - 1] -= push * 0.5f;
                            _ringX[k] += push * 0.5f;
                            float avgV = 0.5f * (_ringVelX[k - 1] + _ringVelX[k]);
                            _ringVelX[k - 1] = avgV;
                            _ringVelX[k] = avgV;
                        }
                        else
                        {
                            _ringX[k] = minX;
                            if (_ringVelX[k] < 0f) _ringVelX[k] = 0f;
                        }
                    }
                    else if (_ringX[k] > maxX)
                    {
                        float pull = _ringX[k] - maxX;
                        if (k - 1 > 0)
                        {
                            _ringX[k - 1] += pull * 0.5f;
                            _ringX[k] -= pull * 0.5f;
                        }
                        else
                        {
                            _ringX[k] = maxX;
                        }
                    }
                }

                // Backward pass (right -> left) so pushing right rings cascades cleanly into inner rings!
                _ringX[_ringCount - 1] = Mathf.Clamp(_ringX[_ringCount - 1], _rodMinX + _minRingSpacing * (_ringCount - 1), _rodMaxX);
                for (int k = _ringCount - 2; k >= 1; k--)
                {
                    float maxFromRight = _ringX[k + 1] - _minRingSpacing;
                    float minFromRight = _ringX[k + 1] - _restRingSpacing;
                    if (_ringX[k] > maxFromRight) _ringX[k] = maxFromRight;
                    if (_ringX[k] < minFromRight) _ringX[k] = minFromRight;
                    float absMin = _rodMinX + _minRingSpacing * k;
                    if (_ringX[k] < absMin) _ringX[k] = absMin;
                }
            }

            // 3. Step heavy vertical pendulum sway for each ring (inertial lag when rings accelerate!)
            for (int k = 0; k < _ringCount; k++)
            {
                float ringAccX = (k > 0) ? (_ringVelX[k] - _ringPrevVelX[k]) / subDt : 0f;
                // Bottom hem lags opposite to top ring acceleration (authentic heavy curtain drag)
                float swayAccX = -ringAccX * hemInertiaLag * 0.14f
                                 - _swayX[k] * pendulumStiffness
                                 - _swayVelX[k] * pendulumDamping;
                _swayVelX[k] += swayAccX * subDt;
                _swayX[k] = Mathf.Clamp(_swayX[k] + _swayVelX[k] * subDt, -0.28f, 0.28f);

                // Subtle Z billow coupling when sliding briskly
                float speedZImpulse = -Mathf.Abs(_ringVelX[k]) * 0.12f * ((k % 2 == 0) ? 1f : -0.6f);
                float swayAccZ = speedZImpulse
                                 - _swayZ[k] * pendulumStiffness
                                 - _swayVelZ[k] * pendulumDamping;
                _swayVelZ[k] += swayAccZ * subDt;
                _swayZ[k] = Mathf.Clamp(_swayZ[k] + _swayVelZ[k] * subDt, -0.26f, 0.26f);

                // Dead-calm sleep cutoff when stationary
                if (Mathf.Abs(_swayX[k]) < 1e-4f && Mathf.Abs(_swayVelX[k]) < 1e-3f)
                {
                    _swayX[k] = 0f;
                    _swayVelX[k] = 0f;
                }
                if (Mathf.Abs(_swayZ[k]) < 1e-4f && Mathf.Abs(_swayVelZ[k]) < 1e-3f)
                {
                    _swayZ[k] = 0f;
                    _swayVelZ[k] = 0f;
                }
            }
        }
    }

    private float SampleRingX(float u)
    {
        float s = Mathf.Clamp01(u) * (_ringCount - 1);
        int k = Mathf.Min(_ringCount - 2, Mathf.FloorToInt(s));
        float t = s - k;
        return Mathf.Lerp(_ringX[k], _ringX[k + 1], t);
    }

    private Vector3 EvaluateBasePoint(float u, float v)
    {
        float s = Mathf.Clamp01(u) * (_ringCount - 1);
        int k = Mathf.Min(_ringCount - 2, Mathf.FloorToInt(s));
        float t = s - k;

        float x0 = _ringX[k];
        float x1 = _ringX[k + 1];
        float d = Mathf.Max(0.004f, x1 - x0);
        float L = _restRingSpacing;

        // Exact arc-length conservation: excess fabric length blossoms smoothly into cylindrical ±Z pleats!
        float excessSq = Mathf.Max(0f, L * L - d * d);
        float arcAmp = Mathf.Sqrt(excessSq) * 0.44f;
        float pleatAmp = Mathf.Min(maxPleatDepth, basePleatDepth + arcAmp);

        // Smooth C-infinity S-curve wave across all rings (zero angular paper folds!)
        float wavePhase = s * Mathf.PI;
        float cosWave = Mathf.Cos(wavePhase);

        // Subtle cylindrical horizontal rounding so folds look plush & volumetric from every angle
        float compression = Mathf.Clamp01(1f - d / L);
        float xRounded = Mathf.Lerp(x0, x1, t) + Mathf.Sin(t * Mathf.PI * 2f) * (d * pleatRoundness * compression);

        // Vertical profile: rings stay neatly near the rod at top (v=1), lush pleats blossom down to the floor (v=0)
        float downWeight = 1f - v;
        float pleatVertScale = Mathf.Lerp(1.0f, 0.24f, v * v);
        float swayCurve = downWeight * downWeight; // Smooth parabolic pendulum hang

        float swayX = Mathf.Lerp(_swayX[k], _swayX[k + 1], t) * swayCurve;
        float swayZ = Mathf.Lerp(_swayZ[k], _swayZ[k + 1], t) * swayCurve;

        float x = xRounded + swayX;
        float z = _rodZ + cosWave * pleatAmp * pleatVertScale + swayZ;

        // Subtle hem lift when swaying laterally (pendulum arc conservation)
        float swayDistSq = swayX * swayX + swayZ * swayZ;
        float pendulumLift = Mathf.Min(0.08f, swayDistSq / (2f * _curtainHeight));
        float y = (_rodY - _curtainHeight * downWeight) + pendulumLift;

        return new Vector3(x, y, z);
    }

    private void EvaluateCurtainGeometry(bool applyToMesh)
    {
        bool leftColActive = _hasLeftHandCol && !IsSlotGrabbing(0);
        bool rightColActive = _hasRightHandCol && !IsSlotGrabbing(1);
        float invTwoU2 = 1f / (2f * grabHorizontalSpread * grabHorizontalSpread);
        float invTwoV2 = 1f / (2f * grabVerticalSpread * grabVerticalSpread);

        Matrix4x4 worldToLocal = transform.worldToLocalMatrix;

        for (int r = 0; r <= _rows; r++)
        {
            float v = _rowV[r];
            float downWeight = 1f - v;
            // Top rod row (v=1) stays pinned on the rod; pull smoothly blends in below the rod
            float rodPinMask = 1f - Mathf.Pow(v, 3.0f);

            for (int c = 0; c <= _cols; c++)
            {
                float u = _colU[c];
                int idx = r * _stride + c;

                Vector3 p = EvaluateBasePoint(u, v);

                // Preserve subtle organic top catenary sag & woven bottom hem ripple
                p.y -= _colTopSag[c] * Mathf.Pow(v, 1.4f);
                p.y += _colBottomRipple[c] * downWeight;

                // Apply silky Gaussian 3D grab pulls (supports simultaneous two-handed grabbing!)
                for (int g = 0; g < _grabs.Length; g++)
                {
                    ref GrabSlot slot = ref _grabs[g];
                    if (slot.currentPull.sqrMagnitude < 1e-7f) continue;

                    float du = u - slot.grabU;
                    float dv = v - slot.grabV;
                    float w = Mathf.Exp(-(du * du * invTwoU2 + dv * dv * invTwoV2)) * rodPinMask;
                    if (w < 0.002f) continue;

                    p += slot.currentPull * w;

                    // Cloth length conservation: pulling cloth forward/sideways gently lifts the hem directly beneath it!
                    if (v < slot.grabV)
                    {
                        float horizPull = Mathf.Sqrt(slot.currentPull.x * slot.currentPull.x + slot.currentPull.z * slot.currentPull.z);
                        float belowFactor = Mathf.Exp(-(du * du * invTwoU2)) * (1f - v / Mathf.Max(0.15f, slot.grabV));
                        p.y += Mathf.Min(0.16f, horizPull * 0.24f) * belowFactor * rodPinMask;
                    }
                }

                // Smooth C2 hand & body brush-through collision (no sharp dents!)
                if (r < _rows)
                {
                    if (leftColActive)
                    {
                        p = ApplySmoothSpherePush(p, _leftHandColPos, handColliderRadius, rodPinMask);
                    }
                    if (rightColActive)
                    {
                        p = ApplySmoothSpherePush(p, _rightHandColPos, handColliderRadius, rodPinMask);
                    }
                    if (_hasBodyCol)
                    {
                        float clampedY = Mathf.Clamp(p.y, _bodyBotPos.y, _bodyTopPos.y);
                        Vector3 axisPt = new Vector3(_bodyTopPos.x, clampedY, _bodyTopPos.z);
                        p = ApplySmoothSpherePush(p, axisPt, bodyColliderRadius, rodPinMask);
                    }
                }

                // Floor clamp (never clips through black marble floor)
                if (p.y < floorY) p.y = floorY;

                _worldPosBuffer[idx] = p;
                if (applyToMesh)
                {
                    _localPosBuffer[idx] = worldToLocal.MultiplyPoint3x4(p);
                }
            }
        }

        if (!applyToMesh) return;

        // Fast zero-GC structured grid smooth normals (silky specular & backlight gradients across every fold!)
        for (int r = 0; r <= _rows; r++)
        {
            int rDown = Mathf.Max(0, r - 1);
            int rUp = Mathf.Min(_rows, r + 1);
            for (int c = 0; c <= _cols; c++)
            {
                int cLeft = Mathf.Max(0, c - 1);
                int cRight = Mathf.Min(_cols, c + 1);

                Vector3 dx = _localPosBuffer[r * _stride + cRight] - _localPosBuffer[r * _stride + cLeft];
                Vector3 dy = _localPosBuffer[rUp * _stride + c] - _localPosBuffer[rDown * _stride + c];
                Vector3 n = Vector3.Cross(dy, dx);
                float sqr = n.sqrMagnitude;
                _localNormalBuffer[r * _stride + c] = sqr > 1e-10f ? (n / Mathf.Sqrt(sqr)) : Vector3.back;
            }
        }

        _mesh.vertices = _localPosBuffer;
        _mesh.normals = _localNormalBuffer;
        _mesh.RecalculateBounds();
    }

    private Vector3 ApplySmoothSpherePush(Vector3 pt, Vector3 center, float radius, float mask)
    {
        Vector3 d = pt - center;
        float distSq = d.sqrMagnitude;
        float outerR = radius * 1.45f;
        if (distSq >= outerR * outerR || distSq < 1e-7f) return pt;

        float dist = Mathf.Sqrt(distSq);
        if (dist < radius)
        {
            Vector3 target = center + (d / dist) * radius;
            return Vector3.Lerp(pt, target, mask);
        }
        // Smooth cubic falloff halo around sphere so fabric curves smoothly without harsh creases
        float t = 1f - (dist - radius) / (outerR - radius);
        float smoothPush = (t * t * (3f - 2f * t)) * (radius * 0.12f) * mask;
        return pt + (d / dist) * smoothPush;
    }

    private void UpdateOpenProgress()
    {
        float fullTravel = Mathf.Max(0.05f, (_rodMaxX - _rodMinX) * (1f - minStackedWidthRatio));
        float currentRightX = _ringX[_ringCount - 1];
        float movedLeft = _rodMaxX - currentRightX;
        OpenProgress = Mathf.Clamp01(movedLeft / fullTravel);
    }
}
