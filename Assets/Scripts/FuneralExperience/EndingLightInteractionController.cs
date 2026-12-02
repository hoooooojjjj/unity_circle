using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 엔딩 빛 인터랙션 및 애니메이션 컨트롤러 (인트로 동일 멀티 사이즈 별빛 입자감 + 큰 빛만 점진적 원형 응집 + 은은한 스티플 잔상):
/// - 배경 미세 입자 (~650개): 인트로와 동일한 크기가 다른 작은 별빛들. 엔딩 내내 360도 공간에 고요히 부유 유지.
/// - 큰 빛 입자들 (~36개):
///   1. FloatingAmbient (0~5초): 배경 입자들과 어우러져 자연스럽게 부유
///   2. GatheringToOrb (5~12.5초): 한꺼번에 모이지 않고 몇 개씩 천천히 부유에서 빠져나와 눈앞 원형/구 형태로 합류
///   3. WaitingForTouch: VR 양손 스침 충돌 판정 / 에디터 마우스 클릭(또는 E키) 대기
///   4. OrbitingHand (5초): 스친 손을 실시간 추적하며 큰 빛들이 은은한 스티플 잔상을 남기며 손 주변 회전
///   5. StreamingAway (13초): 손 주변을 돌던 실시간 위치에서 하나씩 자연스럽게 빠져나가 정면 EndingVideoSurface 방향으로 멀어짐
/// </summary>
public class EndingLightInteractionController : MonoBehaviour
{
    public enum EndingLightState
    {
        Idle,
        FloatingAmbient,
        GatheringToOrb,
        WaitingForTouch,
        OrbitingHand,
        StreamingAway,
        Finished
    }

    [Header("타임라인 설정 (초)")]
    [Tooltip("엔딩 시작 후 모든 빛이 자연스럽게 부유하는 시간")]
    public float ambientFloatDuration = 5.0f;
    [Tooltip("5초 후 큰 빛들이 몇 개씩 천천히 눈앞 원형으로 모이는 전체 시간")]
    public float gatherToOrbDuration = 7.5f;
    [Tooltip("손으로 스친 뒤 큰 빛들이 손 주변을 감싸며 도는 시간")]
    public float orbitHandDuration = 5.0f;
    [Tooltip("5초 후 손에서 하나씩 풀려 앞으로 멀어져가는 시간")]
    public float streamAwayDuration = 13.0f;

    [Header("원형(구) 배치 및 터치 판정")]
    [Tooltip("관객 눈앞 정면으로부터 원형 중심까지의 거리(m)")]
    public float orbForwardDistance = 0.50f;
    [Tooltip("관객 눈높이 기준 수직 오프셋(m, 가슴~눈 사이)")]
    public float orbVerticalOffset = -0.10f;
    [Tooltip("큰 빛들이 이루는 눈앞 원형/구 반경(m)")]
    public float orbRadius = 0.038f;
    [Tooltip("VR 손바닥 중심과 구 사이의 스침 충돌 판정 반경(m)")]
    public float handTouchRadius = 0.16f;
    [Tooltip("손 주변을 감쌀 때의 원형 반경(m)")]
    public float handOrbitRadius = 0.048f;
    [Tooltip("빛이 최종적으로 멀어져가는 정면 목표 (EndingVideoSurface)")]
    public Transform departTarget;
    [Tooltip("EndingVideoSurface를 지나 더 멀리 소실되는 추가 전방 거리(m)")]
    public float departExtraDepth = 3.8f;

    [Header("입자 개수 (배경 미세 별빛 vs 모이는 큰 빛)")]
    [Tooltip("엔딩 내내 공간에 흩뿌려져 부유를 유지하는 작은 별빛 개수 (모이지 않음)")]
    [Range(200, 1200)] public int ambientStarCount = 650;
    [Tooltip("몇 개씩 천천히 눈앞 원형으로 모여 인터랙션하는 큰 빛 개수")]
    [Range(12, 72)] public int gatheringOrbCount = 36;
    [Tooltip("멀어짐 완료 시 배경 작은 별빛들도 함께 서서히 사라지게 할지 여부")]
    public bool fadeAmbientAtEnd = false;

    [Header("입자 크기 · 잔상(트레일) 실시간 조절 (Play 중 즉시 반영)")]
    [Tooltip("배경 작은 별빛 크기 배율")]
    [Range(0.2f, 3.0f)] public float ambientSizeScale = 1.0f;
    [Tooltip("모이는 큰 빛 입자 크기 배율")]
    [Range(0.2f, 3.0f)] public float heroOrbSizeScale = 1.0f;
    [Tooltip("큰 빛 입자 중 잔상(스티플 트레일)이 생기는 비율 (0 = 잔상 끔, 0.75 = 75%)")]
    [Range(0.0f, 1.0f)] public float trailRatio = 0.75f;
    [Tooltip("잔상이 남았다가 사라지는 시간 (실제 초 단위, 예: 0.35 ~ 0.65초)")]
    [Range(0.04f, 1.5f)] public float trailDurationSeconds = 0.52f;
    [Tooltip("잔상 띠 굵기 배율")]
    [Range(0.1f, 1.5f)] public float trailWidthScale = 0.55f;
    [Tooltip("잔상 띠 투명도(진하기)")]
    [Range(0.0f, 1.0f)] public float trailAlpha = 0.56f;
    [Tooltip("손 주변 회전 속도 배율")]
    [Range(0.2f, 3.0f)] public float handOrbitSpeedScale = 1.35f;

    [Header("머티리얼 (인트로와 동일한 별빛 머티리얼 + 스티플 잔상)")]
    public Material starParticleMaterial;
    public Material heroOrbMaterial;
    public Material stippleTrailMaterial;

    [Header("색상 팔레트 (인트로와 동일)")]
    public Color deepBlueColor = new Color(0.28f, 0.48f, 1.00f, 1f);
    public Color iceBlueColor = new Color(0.56f, 0.80f, 1.00f, 1f);
    public Color lavenderColor = new Color(0.68f, 0.52f, 1.00f, 1f);
    public Color pearlWhiteColor = new Color(0.95f, 0.97f, 1.00f, 1f);

    [Header("진행 상태 (읽기 전용)")]
    public EndingLightState currentState = EndingLightState.Idle;
    public float stateElapsed;

    // 씬/VR 참조
    private OVRCameraRig _rig;
    private Transform _head;
    private Transform _leftHandAnchor;
    private Transform _rightHandAnchor;
    private Transform _trackedHand;
    private bool _trackedIsLeft;
    private bool _useEditorMouseTarget;

    // 런타임 생성 FX 오브젝트 (딱 2개 드로우콜)
    private GameObject _fxRoot;
    private ParticleSystem _ambientPs;
    private ParticleSystem _heroPs;
    private ParticleSystem.Particle[] _ambientParticles;
    private ParticleSystem.Particle[] _heroParticles;

    private SphereCollider _orbClickCollider;
    private GameObject _orbColliderGo;

    private Vector3 _originCenter;
    private Vector3 _orbTargetPos;
    private Vector3 _smoothedOrbitCenter;
    private Vector3 _orbitVelocity;
    private Vector3 _departOriginPos;
    private Vector3 _departDestPos;

    private struct AmbientStarMeta
    {
        public Vector3 baseOffset;
        public float phase;
        public float bobSpeed;
        public float bobAmp;
        public float size;
        public Color color;
    }

    private struct HeroOrbMeta
    {
        public Vector3 ambientOffset;
        public float bobSpeed;
        public float bobAmp;
        public float gatherDelay;     // 몇 개씩 천천히 모이도록 개별 출발 지연
        public float gatherDuration;  // 각 입자가 원형으로 부드럽게 이동하는 시간
        public Vector3 gatherStartPos;
        public bool hasStartedGather;
        public Vector3 orbUnitDir;
        public float orbShellScale;
        public float orbitRadiusScale;
        public float orbitSpeed;
        public float orbitInclination;
        public float orbitAzimuth;
        public float phase;
        public float size;
        public float departDelay;
        public float waveAmp;
        public float waveSign;
        public Vector3 currentPos;
        public Vector3 departStartPos;
        public bool hasDeparted;
        public Color baseColor;
    }

    private AmbientStarMeta[] _ambientMeta;
    private HeroOrbMeta[] _heroMeta;
    private bool _fxBuilt;
    private float _globalTime;
    private float _hapticPulseTimer;

    private float _cachedTrailRatio = -1f;
    private float _cachedTrailDur = -1f;
    private float _cachedTrailWidth = -1f;
    private float _cachedTrailAlpha = -1f;

    private static readonly int IntensityPropId = Shader.PropertyToID("_Intensity");

    /// <summary>
    /// 엔딩 페이드인 시점에 호출되어 부유 -> 큰 빛만 몇 개씩 원형 응집 -> 손 인터랙션 시퀀스를 시작합니다.
    /// </summary>
    public void BeginEndingInteraction()
    {
        ResolveReferences();
        EnsureFxBuilt();

        _originCenter = _head != null ? _head.position : transform.position + Vector3.up * 1.0f;
        _orbTargetPos = ComputeEyeFrontOrbPos();
        _smoothedOrbitCenter = _orbTargetPos;
        _orbitVelocity = Vector3.zero;
        _trackedHand = null;
        _useEditorMouseTarget = false;
        _globalTime = 0f;

        InitLayouts();

        if (_fxRoot != null) _fxRoot.SetActive(true);
        if (_orbColliderGo != null) _orbColliderGo.SetActive(false);
        if (_heroPs != null)
        {
            _heroPs.Clear(true);
            _heroPs.Play(true); // 큰 빛 입자 PerParticle 스티플 잔상 활성화
        }

        currentState = EndingLightState.FloatingAmbient;
        stateElapsed = 0f;
        Debug.Log("[EndingLight] 엔딩 별빛 부유 시작 (5초 후 큰 빛들만 몇 개씩 천천히 눈앞 원형으로 응집)");
    }

    public void StopAndReset()
    {
        currentState = EndingLightState.Idle;
        stateElapsed = 0f;
        _trackedHand = null;
        _useEditorMouseTarget = false;
        if (_heroPs != null) _heroPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (_fxRoot != null) _fxRoot.SetActive(false);
        if (_orbColliderGo != null) _orbColliderGo.SetActive(false);
    }

    public void TriggerTouchForTest(bool editorMouseMode = true)
    {
        if (currentState == EndingLightState.Idle || currentState == EndingLightState.Finished) return;
        _orbTargetPos = ComputeEyeFrontOrbPos();
        _smoothedOrbitCenter = _orbTargetPos;
        _trackedHand = null;
        _useEditorMouseTarget = editorMouseMode;
        EnterOrbitingHandState();
    }

    private void ResolveReferences()
    {
        if (_rig == null) _rig = FindFirstObjectByType<OVRCameraRig>();
        if (_rig != null)
        {
            if (_rig.centerEyeAnchor != null) _head = _rig.centerEyeAnchor;
            _leftHandAnchor = VRHandInput.GetHandTransform(_rig, true);
            _rightHandAnchor = VRHandInput.GetHandTransform(_rig, false);
        }
        if (_head == null && Camera.main != null) _head = Camera.main.transform;

        if (departTarget == null)
        {
            GameObject evs = GameObject.Find("EndingVideoSurface");
            if (evs != null) departTarget = evs.transform;
        }
    }

    private Vector3 ComputeEyeFrontOrbPos()
    {
        if (_head == null) return new Vector3(0f, 0.9f, 2.15f);

        Vector3 flatFwd = _head.forward;
        flatFwd.y = 0f;
        if (flatFwd.sqrMagnitude < 1e-4f) flatFwd = Vector3.forward;
        flatFwd.Normalize();

        return _head.position + flatFwd * orbForwardDistance + Vector3.up * orbVerticalOffset;
    }

    private Vector3 ComputeDepartDestination()
    {
        if (departTarget != null)
        {
            Vector3 dir = (departTarget.position - _departOriginPos);
            dir.y *= 0.35f;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            dir.Normalize();
            return departTarget.position + dir * departExtraDepth + Vector3.up * 0.15f;
        }

        Vector3 fwd = _head != null ? _head.forward : Vector3.forward;
        fwd.y = 0.05f;
        return _departOriginPos + fwd.normalized * (3.5f + departExtraDepth);
    }

    private void EnsureFxBuilt()
    {
        if (_fxBuilt) return;
        _fxBuilt = true;

        _fxRoot = new GameObject("EndingLightFX_Runtime");
        _fxRoot.transform.SetParent(transform, false);

        Material starMat = starParticleMaterial != null
            ? starParticleMaterial
            : CreateFallbackMaterial("Custom/LuminousStarParticle", 2.1f);
        Material heroMat = heroOrbMaterial != null
            ? heroOrbMaterial
            : CreateFallbackMaterial("Custom/LuminousStarParticle", 2.4f);
        Material trailMat = stippleTrailMaterial != null
            ? stippleTrailMaterial
            : CreateFallbackMaterial("Custom/StippleTrail", 1.85f);

        _ambientPs = CreateManualParticleSystem("EndingAmbientStars", ambientStarCount, starMat, enableTrails: false, trailMat: null);
        _heroPs = CreateManualParticleSystem("EndingHeroOrbs", gatheringOrbCount, heroMat, enableTrails: true, trailMat: trailMat);

        _ambientParticles = new ParticleSystem.Particle[ambientStarCount];
        _heroParticles = new ParticleSystem.Particle[gatheringOrbCount];

        // 에디터 클릭 판정용 구 콜라이더
        _orbColliderGo = new GameObject("EndingOrbTouchCollider");
        _orbColliderGo.transform.SetParent(_fxRoot.transform, false);
        _orbClickCollider = _orbColliderGo.AddComponent<SphereCollider>();
        _orbClickCollider.isTrigger = true;
        _orbClickCollider.radius = Mathf.Max(orbRadius * 2.8f, 0.18f);
        _orbColliderGo.SetActive(false);
    }

    private Material CreateFallbackMaterial(string shaderName, float intensity)
    {
        Shader sh = Shader.Find(shaderName);
        if (sh == null) sh = Shader.Find("Custom/LuminousStarParticle");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        Material m = new Material(sh);
        if (m.HasProperty(IntensityPropId)) m.SetFloat(IntensityPropId, intensity);
        return m;
    }

    private ParticleSystem CreateManualParticleSystem(string goName, int maxCount, Material mat, bool enableTrails, Material trailMat)
    {
        GameObject go = new GameObject(goName);
        go.transform.SetParent(_fxRoot.transform, false);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = maxCount;
        main.startLifetime = 999f;
        main.startSpeed = 0f;

        var em = ps.emission;
        em.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sharedMaterial = mat;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.minParticleSize = 0.0012f;
        renderer.maxParticleSize = 0.24f;

        if (enableTrails)
        {
            var trails = ps.trails;
            trails.enabled = true;
            trails.mode = ParticleSystemTrailMode.PerParticle;
            trails.minVertexDistance = 0.006f;
            trails.worldSpace = true;
            trails.dieWithParticles = true;
            trails.sizeAffectsWidth = true;
            trails.sizeAffectsLifetime = false;
            trails.inheritParticleColor = true;
            renderer.trailMaterial = trailMat != null ? trailMat : mat;
        }

        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
    }

    private void ApplyLiveTrailSettingsIfChanged()
    {
        if (_heroPs == null) return;
        if (Mathf.Approximately(_cachedTrailRatio, trailRatio)
            && Mathf.Approximately(_cachedTrailDur, trailDurationSeconds)
            && Mathf.Approximately(_cachedTrailWidth, trailWidthScale)
            && Mathf.Approximately(_cachedTrailAlpha, trailAlpha))
        {
            return;
        }

        _cachedTrailRatio = trailRatio;
        _cachedTrailDur = trailDurationSeconds;
        _cachedTrailWidth = trailWidthScale;
        _cachedTrailAlpha = trailAlpha;

        var trails = _heroPs.trails;
        bool active = trailRatio > 0.001f && trailAlpha > 0.001f;
        trails.enabled = active;
        if (!active) return;

        trails.ratio = Mathf.Clamp01(trailRatio);
        trails.lifetime = new ParticleSystem.MinMaxCurve(Mathf.Clamp(trailDurationSeconds / 10f, 0.003f, 0.5f));
        trails.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, trailWidthScale),
            new Keyframe(0.45f, trailWidthScale * 0.42f),
            new Keyframe(1f, 0f)
        ));

        Gradient trailGrad = new Gradient();
        trailGrad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(trailAlpha, 0f), new GradientAlphaKey(trailAlpha * 0.35f, 0.48f), new GradientAlphaKey(0f, 1f) }
        );
        trails.colorOverTrail = new ParticleSystem.MinMaxGradient(trailGrad);
    }

    private void InitLayouts()
    {
        var rng = new System.Random(20261201 + 108);
        float NextF() => (float)rng.NextDouble();
        float RangeF(float a, float b) => a + (b - a) * NextF();

        // 1) 배경 미세 별빛 (650개) — 인트로와 동일하게 크기가 다른 별빛들이 360도 공간에 고르게 부유 (모이지 않음)
        _ambientMeta = new AmbientStarMeta[ambientStarCount];
        for (int i = 0; i < ambientStarCount; i++)
        {
            float az = RangeF(0f, Mathf.PI * 2f);
            float dist = Mathf.Lerp(0.85f, 4.6f, Mathf.Pow(NextF(), 0.72f));
            float waveY = Mathf.Sin(az * 2.0f + 0.4f) * 0.42f;
            float yOff = RangeF(-0.75f, 1.35f) + waveY * 0.45f;

            float cPick = NextF();
            Color col = cPick < 0.34f ? deepBlueColor
                      : cPick < 0.68f ? iceBlueColor
                      : cPick < 0.88f ? lavenderColor
                      : pearlWhiteColor;

            // 인트로처럼 다양한 크기 분포 (대부분 작고, 가끔 중형)
            float size = NextF() < 0.84f ? RangeF(0.007f, 0.017f) : RangeF(0.018f, 0.030f);

            _ambientMeta[i] = new AmbientStarMeta
            {
                baseOffset = new Vector3(Mathf.Sin(az) * dist, yOff, Mathf.Cos(az) * dist),
                phase = RangeF(0f, Mathf.PI * 2f),
                bobSpeed = RangeF(0.28f, 0.65f),
                bobAmp = RangeF(0.04f, 0.14f),
                size = size,
                color = col
            };
        }

        // 2) 모이는 큰 빛 입자들 (36개) — 몇 개씩 천천히 원형으로 모임
        _heroMeta = new HeroOrbMeta[gatheringOrbCount];
        for (int i = 0; i < gatheringOrbCount; i++)
        {
            // 전방 시야 위주(75%) + 좌우/주변(25%)에 배치해 자연스럽게 시선 안으로 모여들게
            float az = NextF() < 0.75f ? RangeF(-Mathf.PI * 0.58f, Mathf.PI * 0.58f) : RangeF(0f, Mathf.PI * 2f);
            float dist = RangeF(1.05f, 3.2f);
            float yOff = RangeF(-0.45f, 0.95f);

            // 원형/구 표면 균등 분포 (피보나치 스피어 기반으로 동그란 원형 실루엣이 깔끔하게 읽힘)
            float fi = (i + 0.5f) / gatheringOrbCount;
            float phi = Mathf.Acos(1f - 2f * fi);
            float theta = Mathf.PI * (1f + Mathf.Sqrt(5f)) * i;
            Vector3 unitDir = new Vector3(
                Mathf.Sin(phi) * Mathf.Cos(theta),
                Mathf.Cos(phi),
                Mathf.Sin(phi) * Mathf.Sin(theta)
            );

            // 몇 개씩 그룹지어 천천히 모이도록 계단식 + 랜덤 지연 (0 ~ 5.0초)
            float groupFrac = (float)(i / 3) / Mathf.Max(1f, (gatheringOrbCount / 3f));
            float gatherDelay = groupFrac * (gatherToOrbDuration * 0.62f) + RangeF(0f, 0.55f);
            float gatherDur = RangeF(2.2f, 3.2f);

            float cPick = NextF();
            Color col = cPick < 0.35f ? pearlWhiteColor
                      : cPick < 0.70f ? iceBlueColor
                      : lavenderColor;

            Vector3 ambOff = new Vector3(Mathf.Sin(az) * dist, yOff, Mathf.Cos(az) * dist);

            _heroMeta[i] = new HeroOrbMeta
            {
                ambientOffset = ambOff,
                bobSpeed = RangeF(0.32f, 0.62f),
                bobAmp = RangeF(0.06f, 0.16f),
                gatherDelay = gatherDelay,
                gatherDuration = gatherDur,
                gatherStartPos = _originCenter + ambOff,
                hasStartedGather = false,
                orbUnitDir = unitDir,
                orbShellScale = RangeF(0.82f, 1.04f),
                orbitRadiusScale = RangeF(0.82f, 1.15f),
                orbitSpeed = (i % 2 == 0 ? 1f : -1f) * RangeF(1.05f, 1.85f),
                orbitInclination = RangeF(-1.1f, 1.1f),
                orbitAzimuth = RangeF(0f, Mathf.PI * 2f),
                phase = RangeF(0f, Mathf.PI * 2f),
                size = RangeF(0.018f, 0.036f),
                departDelay = RangeF(0f, 3.8f),
                waveAmp = RangeF(0.10f, 0.28f),
                waveSign = (i % 2 == 0) ? 1f : -1f,
                currentPos = _originCenter + ambOff,
                departStartPos = _originCenter + ambOff,
                hasDeparted = false,
                baseColor = col
            };
        }
    }

    private void Update()
    {
        if (currentState == EndingLightState.Idle || currentState == EndingLightState.Finished) return;

        float dt = Time.deltaTime;
        stateElapsed += dt;
        _globalTime += dt;

        switch (currentState)
        {
            case EndingLightState.FloatingAmbient:
                if (stateElapsed >= ambientFloatDuration)
                {
                    _orbTargetPos = ComputeEyeFrontOrbPos();
                    _smoothedOrbitCenter = _orbTargetPos;
                    currentState = EndingLightState.GatheringToOrb;
                    stateElapsed = 0f;
                    Debug.Log("[EndingLight] 5초 경과 -> 큰 빛들만 몇 개씩 천천히 눈앞 원형으로 모이기 시작");
                }
                break;

            case EndingLightState.GatheringToOrb:
                _orbTargetPos = Vector3.Lerp(_orbTargetPos, ComputeEyeFrontOrbPos(), dt * 2.0f);
                _smoothedOrbitCenter = _orbTargetPos;
                if (stateElapsed >= gatherToOrbDuration)
                {
                    currentState = EndingLightState.WaitingForTouch;
                    stateElapsed = 0f;
                    if (_orbColliderGo != null)
                    {
                        _orbColliderGo.transform.position = _orbTargetPos;
                        _orbColliderGo.SetActive(true);
                    }
                    Debug.Log("[EndingLight] 큰 빛 원형 형성 완료 -> 손 스침(VR) 또는 클릭/E키(에디터) 대기");
                }
                break;

            case EndingLightState.WaitingForTouch:
                Vector3 breathingPos = _orbTargetPos + Vector3.up * (Mathf.Sin(_globalTime * 1.4f) * 0.012f);
                _smoothedOrbitCenter = breathingPos;
                if (_orbColliderGo != null) _orbColliderGo.transform.position = breathingPos;

                CheckTouchOrClick();
                break;

            case EndingLightState.OrbitingHand:
                Vector3 desiredCenter = GetTrackedHandWorldPos();
                _smoothedOrbitCenter = Vector3.SmoothDamp(_smoothedOrbitCenter, desiredCenter, ref _orbitVelocity, 0.08f);

                if (!_useEditorMouseTarget && _trackedHand != null)
                {
                    _hapticPulseTimer += dt;
                    if (_hapticPulseTimer >= 0.85f)
                    {
                        _hapticPulseTimer = 0f;
                        VRHandInput.SendHaptic(_trackedIsLeft, 0.14f, 0.06f);
                    }
                }

                if (stateElapsed >= orbitHandDuration)
                {
                    _departOriginPos = _smoothedOrbitCenter;
                    _departDestPos = ComputeDepartDestination();
                    currentState = EndingLightState.StreamingAway;
                    stateElapsed = 0f;
                    if (!_useEditorMouseTarget && _trackedHand != null)
                    {
                        VRHandInput.SendHaptic(_trackedIsLeft, 0.25f, 0.14f);
                    }
                    Debug.Log("[EndingLight] 5초 경과 -> 큰 빛들이 손에서 하나씩 풀려 정면 엔딩 영상(관) 방향으로 멀어짐");
                }
                break;

            case EndingLightState.StreamingAway:
                if (_trackedHand != null || _useEditorMouseTarget)
                {
                    Vector3 liveHand = GetTrackedHandWorldPos();
                    _smoothedOrbitCenter = Vector3.SmoothDamp(_smoothedOrbitCenter, liveHand, ref _orbitVelocity, 0.10f);
                }
                if (stateElapsed >= streamAwayDuration)
                {
                    currentState = EndingLightState.Finished;
                    if (fadeAmbientAtEnd && _fxRoot != null) _fxRoot.SetActive(false);
                    else if (_heroPs != null) _heroPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    Debug.Log("[EndingLight] 엔딩 빛 인터랙션 시퀀스 완료");
                    return;
                }
                break;
        }

        ApplyLiveTrailSettingsIfChanged();
        UpdateAmbientStars();
        UpdateHeroOrbs(dt);
    }

    private void CheckTouchOrClick()
    {
        if (CheckVrHandBrush(_leftHandAnchor, true)) return;
        if (CheckVrHandBrush(_rightHandAnchor, false)) return;

#if UNITY_EDITOR
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.eKey.wasPressedThisFrame)
        {
            _trackedHand = null;
            _useEditorMouseTarget = true;
            EnterOrbitingHandState();
            return;
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            Camera cam = _head != null ? _head.GetComponent<Camera>() : Camera.main;
            if (cam == null) cam = Camera.main;
            if (cam != null)
            {
                Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
                bool hitOrb = false;
                if (_orbClickCollider != null && _orbClickCollider.Raycast(ray, out _, 10f))
                {
                    hitOrb = true;
                }
                else
                {
                    Vector3 toOrb = _smoothedOrbitCenter - ray.origin;
                    float proj = Vector3.Dot(toOrb, ray.direction);
                    if (proj > 0.05f)
                    {
                        float distToRay = Vector3.Cross(ray.direction, toOrb).magnitude;
                        if (distToRay <= 0.20f) hitOrb = true;
                    }
                }

                if (hitOrb)
                {
                    _trackedHand = null;
                    _useEditorMouseTarget = true;
                    EnterOrbitingHandState();
                }
            }
        }
#endif
    }

    private bool CheckVrHandBrush(Transform handAnchor, bool isLeft)
    {
        if (handAnchor == null) return false;
        if (handAnchor.localPosition.sqrMagnitude < 1e-6f && handAnchor.parent != null && handAnchor.parent.localPosition.sqrMagnitude < 1e-6f)
        {
            return false;
        }

        Vector3 palmPos = handAnchor.position + handAnchor.forward * 0.05f;
        if (Vector3.Distance(palmPos, _smoothedOrbitCenter) <= handTouchRadius)
        {
            _trackedHand = handAnchor;
            _trackedIsLeft = isLeft;
            _useEditorMouseTarget = false;
            VRHandInput.SendHaptic(isLeft, 0.38f, 0.14f);
            EnterOrbitingHandState();
            return true;
        }
        return false;
    }

    private void EnterOrbitingHandState()
    {
        if (_orbColliderGo != null) _orbColliderGo.SetActive(false);
        currentState = EndingLightState.OrbitingHand;
        stateElapsed = 0f;
        _hapticPulseTimer = 0f;
        Debug.Log("[EndingLight] 손 스침/클릭 감지! 5초간 큰 빛들이 손 주변을 감싸며 돕니다.");
    }

    private Vector3 GetTrackedHandWorldPos()
    {
        if (!_useEditorMouseTarget && _trackedHand != null)
        {
            return _trackedHand.position + _trackedHand.forward * 0.05f;
        }

        Camera cam = _head != null ? _head.GetComponent<Camera>() : Camera.main;
        if (cam == null) cam = Camera.main;
        Mouse mouse = Mouse.current;
        if (cam != null && mouse != null)
        {
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            return ray.origin + ray.direction * orbForwardDistance;
        }

        return _orbTargetPos;
    }

    private void UpdateAmbientStars()
    {
        // 배경 작은 별빛들은 모이지 않고 엔딩 내내 360도 공간에 고요히 부유 유지
        float reveal = SmoothStep01(0f, 1.8f, _globalTime);
        float endFade = (fadeAmbientAtEnd && currentState == EndingLightState.StreamingAway)
            ? (1f - SmoothStep01(streamAwayDuration * 0.65f, streamAwayDuration, stateElapsed))
            : 1f;

        for (int i = 0; i < ambientStarCount; i++)
        {
            ref readonly AmbientStarMeta a = ref _ambientMeta[i];

            Vector3 pos = _originCenter + a.baseOffset + new Vector3(
                Mathf.Cos(_globalTime * (a.bobSpeed * 0.55f) + a.phase) * 0.08f,
                Mathf.Sin(_globalTime * a.bobSpeed + a.phase) * a.bobAmp,
                Mathf.Sin(_globalTime * (a.bobSpeed * 0.45f) + a.phase * 1.3f) * 0.08f
            );

            float twinkle = 0.55f + 0.45f * Mathf.Sin(_globalTime * (a.bobSpeed * 2.2f) + a.phase);
            Color c = a.color;
            c.a = Mathf.Clamp01(reveal * endFade * twinkle * 0.78f);

            _ambientParticles[i].position = pos;
            _ambientParticles[i].startSize = c.a > 0.002f ? a.size * ambientSizeScale : 0f;
            _ambientParticles[i].startColor = c;
            _ambientParticles[i].remainingLifetime = 10f;
            _ambientParticles[i].startLifetime = 10f;
        }

        _ambientPs.SetParticles(_ambientParticles, ambientStarCount);
    }

    private void UpdateHeroOrbs(float dt)
    {
        float orbSpin = _globalTime * 0.55f;
        Quaternion orbSpinRot = Quaternion.Euler(0f, orbSpin * Mathf.Rad2Deg, 0f);

        for (int i = 0; i < gatheringOrbCount; i++)
        {
            ref HeroOrbMeta m = ref _heroMeta[i];
            Color col = m.baseColor;
            float size = m.size;
            float alpha = 0.90f;

            Vector3 floatPos = _originCenter + m.ambientOffset + new Vector3(
                Mathf.Cos(_globalTime * (m.bobSpeed * 0.6f) + m.phase) * 0.12f,
                Mathf.Sin(_globalTime * m.bobSpeed + m.phase) * m.bobAmp,
                Mathf.Sin(_globalTime * (m.bobSpeed * 0.5f) + m.phase * 1.2f) * 0.12f
            );

            if (currentState == EndingLightState.FloatingAmbient)
            {
                float fadeIn = SmoothStep01(0f, 1.8f, stateElapsed);
                m.currentPos = floatPos;
                m.hasStartedGather = false;
                alpha = fadeIn * (0.72f + 0.28f * Mathf.Sin(_globalTime * 1.6f + m.phase));
            }
            else if (currentState == EndingLightState.GatheringToOrb)
            {
                // 한꺼번에 확 모이지 않고, 자기 차례(gatherDelay)가 올 때까지 자연스럽게 부유하다 몇 개씩 천천히 원형으로 합류
                if (stateElapsed < m.gatherDelay)
                {
                    m.currentPos = floatPos;
                    m.hasStartedGather = false;
                    alpha = 0.75f + 0.25f * Mathf.Sin(_globalTime * 1.6f + m.phase);
                }
                else
                {
                    if (!m.hasStartedGather)
                    {
                        m.hasStartedGather = true;
                        m.gatherStartPos = m.currentPos;
                    }

                    float u = Mathf.Clamp01((stateElapsed - m.gatherDelay) / m.gatherDuration);
                    float eased = u * u * (3f - 2f * u);

                    Vector3 orbPoint = _orbTargetPos + orbSpinRot * (m.orbUnitDir * (orbRadius * m.orbShellScale));
                    Vector3 mid = Vector3.Lerp(m.gatherStartPos, orbPoint, 0.5f)
                        + new Vector3(m.waveSign * 0.18f, 0.16f, 0f) * Mathf.Sin(eased * Mathf.PI);

                    Vector3 targetPos = EvalQuadraticBezier(m.gatherStartPos, mid, orbPoint, eased);
                    m.currentPos = Vector3.Lerp(m.currentPos, targetPos, 1f - Mathf.Exp(-8f * dt));
                    col = Color.Lerp(m.baseColor, pearlWhiteColor, eased * 0.35f);
                    size = m.size * Mathf.Lerp(1.0f, 0.72f, eased);
                    alpha = 0.85f + 0.15f * eased;
                }
            }
            else if (currentState == EndingLightState.WaitingForTouch)
            {
                float pulse = 1f + 0.06f * Mathf.Sin(_globalTime * 2.0f + m.phase);
                Vector3 targetPos = _smoothedOrbitCenter + orbSpinRot * (m.orbUnitDir * (orbRadius * m.orbShellScale * pulse));
                m.currentPos = Vector3.Lerp(m.currentPos, targetPos, 1f - Mathf.Exp(-9f * dt));
                col = Color.Lerp(m.baseColor, pearlWhiteColor, 0.35f);
                size = m.size * 0.72f;
                alpha = 0.82f + 0.18f * Mathf.Sin(_globalTime * 2.2f + m.phase);
            }
            else if (currentState == EndingLightState.OrbitingHand)
            {
                float expand = SmoothStep01(0f, 0.65f, stateElapsed);
                float r = Mathf.Lerp(orbRadius * m.orbShellScale, handOrbitRadius * m.orbitRadiusScale, expand);
                float ang = m.orbitAzimuth + _globalTime * m.orbitSpeed * handOrbitSpeedScale;
                // 손 주변을 깔끔한 3D 원형 궤도로 감싸며 회전
                Vector3 circlePos = new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                Quaternion tilt = Quaternion.Euler(m.orbitInclination * 68f, m.phase * Mathf.Rad2Deg, m.orbitInclination * 42f);
                Vector3 targetPos = _smoothedOrbitCenter + tilt * circlePos;

                float followRate = Mathf.Lerp(7.0f, 14.0f, (i % 8) / 7f);
                m.currentPos = Vector3.Lerp(m.currentPos, targetPos, 1f - Mathf.Exp(-followRate * dt));
                col = Color.Lerp(m.baseColor, pearlWhiteColor, 0.40f);
                size = m.size * 0.72f;
                alpha = 0.85f + 0.15f * Mathf.Sin(_globalTime * 2.6f + m.phase);
            }
            else // StreamingAway — 손 주변을 원형으로 돌던 실시간 위치에서 하나씩 자연스럽게 빠져나가 정면 영상 쪽으로 멀어짐
            {
                if (stateElapsed < m.departDelay)
                {
                    float r = handOrbitRadius * m.orbitRadiusScale;
                    float ang = m.orbitAzimuth + _globalTime * m.orbitSpeed * handOrbitSpeedScale;
                    Vector3 circlePos = new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                    Quaternion tilt = Quaternion.Euler(m.orbitInclination * 68f, m.phase * Mathf.Rad2Deg, m.orbitInclination * 42f);
                    Vector3 targetPos = _smoothedOrbitCenter + tilt * circlePos;
                    float followRate = Mathf.Lerp(7.0f, 14.0f, (i % 8) / 7f);
                    m.currentPos = Vector3.Lerp(m.currentPos, targetPos, 1f - Mathf.Exp(-followRate * dt));
                    m.hasDeparted = false;
                    size = m.size * 0.72f;
                    alpha = 0.85f + 0.15f * Mathf.Sin(_globalTime * 2.6f + m.phase);
                }
                else
                {
                    if (!m.hasDeparted)
                    {
                        m.hasDeparted = true;
                        m.departStartPos = m.currentPos;
                    }

                    float u = Mathf.Clamp01((stateElapsed - m.departDelay) / Mathf.Max(1.0f, streamAwayDuration - m.departDelay));
                    float eased = u * u * (3f - 2f * u);

                    Vector3 endP = _departDestPos + new Vector3(
                        Mathf.Cos(m.phase) * 0.50f,
                        Mathf.Sin(m.phase * 1.7f) * 0.30f,
                        0f
                    );

                    Vector3 p = Vector3.Lerp(m.departStartPos, endP, eased);
                    float waveEnv = Mathf.Sin(eased * Mathf.PI);
                    p.x += Mathf.Sin(eased * Mathf.PI * 2.2f - _globalTime * 1.1f + m.phase) * m.waveAmp * m.waveSign * waveEnv;
                    p.y += Mathf.Cos(eased * Mathf.PI * 1.8f - _globalTime * 0.9f + m.phase) * (m.waveAmp * 0.65f) * waveEnv + 0.14f * waveEnv;

                    m.currentPos = Vector3.Lerp(m.currentPos, p, 1f - Mathf.Exp(-6.5f * dt));
                    size = m.size * Mathf.Lerp(0.78f, 0.25f, eased);
                    alpha = (1f - SmoothStep01(0.70f, 1.0f, u)) * 0.92f;
                }
            }

            Color c = col;
            c.a = Mathf.Clamp01(alpha);
            _heroParticles[i].position = m.currentPos;
            _heroParticles[i].startSize = alpha > 0.002f ? size * heroOrbSizeScale : 0f;
            _heroParticles[i].startColor = c;
            _heroParticles[i].randomSeed = (uint)(i + 100);
            _heroParticles[i].remainingLifetime = 10f;
            _heroParticles[i].startLifetime = 10f;
        }

        _heroPs.SetParticles(_heroParticles, gatheringOrbCount);
    }

    private static Vector3 EvalQuadraticBezier(Vector3 a, Vector3 b, Vector3 c, float t)
    {
        float it = 1f - t;
        return (it * it) * a + (2f * it * t) * b + (t * t) * c;
    }

    private static float SmoothStep01(float edge0, float edge1, float x)
    {
        if (edge1 <= edge0) return x >= edge1 ? 1f : 0f;
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }
}
