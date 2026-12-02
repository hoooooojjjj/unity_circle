using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// ① 진입 · 부유하는 빛을 바라봄 (0:00–0:38) 연출 컨트롤러.
/// - Phase 1 (0~20s): 어둠 속 바닥 가까이 대표 빛(Hero Orbs)들과 공간 전체를 감싸는
///   청·보라·백색 미세 입자 물결이 서로 다른 높이에서 천천히 오르내림 (레퍼런스 1)
/// - Phase 2 (20~24.5s): 멀리 있던 빛 2점이 모여 빛 입자 실루엣과 감싸는 빛 리본으로
///   몽환적인 사람의 형상을 형성 (레퍼런스 3)
/// - Phase 3 (24.5~34.5s): 사람 형상이 먼저 관으로 풀려 흐르고, 주변 입자와 에너지 리본이
///   8~10초에 걸쳐 관으로 합류 (레퍼런스 2) + 관 부근 조명이 서서히 켜지며 관과 흰 천 윤곽 드러남
/// - Phase 4 (34.5~38s): 마지막 빛이 잦아든 뒤 관과 흰 천만 고요하게 보이는 여운 시간 (3.5초)
/// </summary>
public class FloatingLightsIntroController : MonoBehaviour
{
    [Header("타임라인 설정 (초)")]
    [Tooltip("초반 360도 부유하는 빛 감상 구간 종료 (0 ~ 10초)")]
    public float floatPhaseEnd = 10.0f;
    [Tooltip("360도 주변 빛·리본이 정면으로 아주 천천히 모여들기 시작하는 시점")]
    public float surroundGatherStart = 10.0f;
    [Tooltip("모여든 빛들이 사람의 형상을 서서히 형성하는 구간 (16.0 ~ 31.0초, 15초간)")]
    public float figureFormStart = 16.0f;
    public float figureFormEnd = 31.0f;
    [Tooltip("완성된 사람 형상이 4초간 머문 뒤 스스륵 사라지는 구간 (35.0 ~ 42.0초)")]
    public float figureFlowStart = 35.0f;
    public float surroundGatherEnd = 42.0f;
    [Tooltip("사람 형상과 빛이 모두 사라진 직후 관 부근 조명이 켜지는 구간 (42.0 ~ 45.0초: 핀조명/빛줄기 먼저 -> 관·천막 서서히 드러남)")]
    public float lightsRampStart = 42.0f;
    public float lightsRampEnd = 45.0f;
    [Tooltip("조명이 켜진 뒤 관과 흰 천만 보이는 정적 시간 (3.5초)")]
    public float postFadeHoldDuration = 3.5f;

    [Header("공간 배치")]
    [Tooltip("빛이 최종적으로 바라보는 관 오브젝트 (CoffinRoot)")]
    public Transform coffinTarget;
    [Tooltip("관 중심 기준 오프셋")]
    public Vector3 coffinTargetOffset = new Vector3(0f, 0.56f, 0f);
    [Tooltip("사람 형상이 형성되는 월드 위치 (관 앞 정면, 관객 시선 축 위)")]
    public Vector3 figureWorldOrigin = new Vector3(0f, -0.05f, -0.85f);
    [Tooltip("사람 형상 전체 높이(m) — 레퍼런스처럼 존재감 있는 상반신/전신 스케일")]
    public float figureHeight = 2.45f;
    [Tooltip("관객 시작 위치 (먼 시점) 기준 Z")]
    public float viewerStartZ = -5.2f;

    [Header("파티클 / 리본 밀도 (Quest 3 최적화)")]
    [Range(400, 2600)] public int ambientParticleCount = 1800;
    [Range(8, 36)] public int heroOrbCount = 28;
    [Range(300, 1200)] public int figureParticleCount = 850;
    [Range(6, 14)] public int figureRibbonCount = 10;
    [Range(8, 20)] public int streamRibbonCount = 16;

    [Header("커스텀 머티리얼 (비우면 셰이더에서 자동 생성)")]
    public Material starParticleMaterial;
    public Material heroOrbMaterial;
    public Material flowRibbonMaterial;

    [Header("제어할 기존 씬 조명 및 연출 오브젝트 (비우면 이름/타입으로 자동 탐색)")]
    public Light[] sceneLightsToRamp;
    public Renderer volumetricBeamRenderer;
    public Renderer pinLightEmitterRenderer;
    public ParticleSystem coffinDustMotes;
    public ProceduralCurtainMesh[] curtainsToDim;

    [Header("색상 팔레트 (레퍼런스 1·2·3)")]
    public Color deepBlueColor = new Color(0.28f, 0.48f, 1.00f, 1f);
    public Color iceBlueColor = new Color(0.56f, 0.80f, 1.00f, 1f);
    public Color lavenderColor = new Color(0.68f, 0.52f, 1.00f, 1f);
    public Color pearlWhiteColor = new Color(0.95f, 0.97f, 1.00f, 1f);
    public Color warmCoffinGold = new Color(1.00f, 0.86f, 0.60f, 1f);

    [Header("진행 상태 (읽기 전용)")]
    public float currentElapsed;
    public bool isPlayingIntro;

    // 씬 원본 조명 캐시
    private bool _sceneStateCaptured;
    private float[] _origLightIntensities;
    private float _origBeamIntensity = 0.65f;
    private Color _origPinEmitterColor = new Color(1f, 0.88f, 0.65f, 1f);
    private float _origDustRate = 18f;
    private float[] _origCurtainWarmths;
    private MaterialPropertyBlock _beamMpb;
    private MaterialPropertyBlock _pinMpb;

    // 런타임 생성 오브젝트
    private GameObject _fxRoot;
    private ParticleSystem _ambientPs;
    private ParticleSystem _heroPs;
    private ParticleSystem _figurePs;
    private ParticleSystem.Particle[] _ambientParticles;
    private ParticleSystem.Particle[] _heroParticles;
    private ParticleSystem.Particle[] _figureParticles;

    private Mesh _ribbonMesh;
    private MeshFilter _ribbonFilter;
    private MeshRenderer _ribbonRenderer;
    private Vector3[] _ribbonVerts;
    private Vector2[] _ribbonUvs;
    private Color32[] _ribbonColors;
    private int[] _ribbonTris;
    private const int RibbonSegments = 28;

    private Light _coffinArrivalLight;
    private Light _figureAuraLight;

    // 파티클 메타 데이터 (프레임당 GC 0)
    private struct AmbientData
    {
        public Vector3 basePos;
        public int sheetIndex;
        public float phase;
        public float bobSpeed;
        public float bobAmp;
        public float baseSize;
        public float gatherDelay;
        public float gatherDuration;
        public float swirlSign;
        public float arcHeight;
        public Color baseColor;
    }

    private struct HeroData
    {
        public Vector3 basePos;
        public float phase;
        public float bobSpeed;
        public float bobAmp;
        public float size;
        public float appearTime;
        public float gatherDelay;
        public bool isFigureSeed;
        public int seedIndex;
        public Color color;
    }

    private struct FigureData
    {
        public Vector3 localOffset;
        public float angle;
        public float heightNorm;
        public float radialDist;
        public float orbitSpeed;
        public float size;
        public float flowDelay;
        public float swirlSign;
        public Vector3 dissolveDrift;
        public Color color;
    }

    private struct StreamRibbonData
    {
        public Vector3 startPos;
        public Vector3 ctrl1;
        public Vector3 ctrl2;
        public float width;
        public float startDelay;
        public float duration;
        public float waveFreq;
        public float waveAmp;
        public float phase;
        public Color color;
    }

    private struct FigureRibbonData
    {
        public Vector3 p0;
        public Vector3 p1;
        public Vector3 p2;
        public Vector3 p3;
        public float waveFreq;
        public float waveAmp;
        public float phase;
        public float driftSpeed;
        public float width;
        public float flowDelay;
        public Color color;
    }

    private AmbientData[] _ambientData;
    private HeroData[] _heroData;
    private FigureData[] _figureData;
    private StreamRibbonData[] _streamRibbons;
    private FigureRibbonData[] _figureRibbons;

    private bool _fxBuilt;
    private Transform _camTransform;

    private static readonly int IntensityPropId = Shader.PropertyToID("_Intensity");
    private static readonly int BaseColorPropId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorPropId = Shader.PropertyToID("_Color");

    public float TotalDuration => Mathf.Max(surroundGatherEnd, lightsRampEnd) + Mathf.Max(0f, postFadeHoldDuration);

    private void Awake()
    {
        AutoDiscoverReferences();
        CaptureOriginalSceneState();
    }

    private void OnDestroy()
    {
        if (_ribbonMesh != null)
        {
            Destroy(_ribbonMesh);
        }
    }

    public void AutoDiscoverReferences()
    {
        if (coffinTarget == null)
        {
            GameObject c = GameObject.Find("CoffinRoot");
            if (c != null) coffinTarget = c.transform;
        }

        if (sceneLightsToRamp == null || sceneLightsToRamp.Length == 0)
        {
            string[] lightNames = { "CoffinSpot", "VisitorSpot", "GuideRim", "CoffinFrontBounce" };
            var found = new System.Collections.Generic.List<Light>();
            for (int i = 0; i < lightNames.Length; i++)
            {
                GameObject go = GameObject.Find(lightNames[i]);
                if (go != null && go.TryGetComponent<Light>(out var l)) found.Add(l);
            }
            sceneLightsToRamp = found.ToArray();
        }

        if (volumetricBeamRenderer == null)
        {
            GameObject vb = GameObject.Find("VolumetricBeam");
            if (vb != null) volumetricBeamRenderer = vb.GetComponent<Renderer>();
        }

        if (pinLightEmitterRenderer == null)
        {
            GameObject pe = GameObject.Find("PinLightEmitter");
            if (pe != null) pinLightEmitterRenderer = pe.GetComponent<Renderer>();
        }

        if (coffinDustMotes == null)
        {
            GameObject dm = GameObject.Find("CoffinDustMotes");
            if (dm != null) coffinDustMotes = dm.GetComponent<ParticleSystem>();
        }

        if (curtainsToDim == null || curtainsToDim.Length == 0)
        {
            curtainsToDim = FindObjectsByType<ProceduralCurtainMesh>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        }
    }

    private void CaptureOriginalSceneState()
    {
        if (_sceneStateCaptured) return;
        _sceneStateCaptured = true;

        int lightCount = sceneLightsToRamp != null ? sceneLightsToRamp.Length : 0;
        _origLightIntensities = new float[lightCount];
        for (int i = 0; i < lightCount; i++)
        {
            _origLightIntensities[i] = sceneLightsToRamp[i] != null ? sceneLightsToRamp[i].intensity : 0f;
        }

        if (volumetricBeamRenderer != null && volumetricBeamRenderer.sharedMaterial != null
            && volumetricBeamRenderer.sharedMaterial.HasProperty(IntensityPropId))
        {
            _origBeamIntensity = volumetricBeamRenderer.sharedMaterial.GetFloat(IntensityPropId);
        }

        if (pinLightEmitterRenderer != null && pinLightEmitterRenderer.sharedMaterial != null)
        {
            if (pinLightEmitterRenderer.sharedMaterial.HasProperty(BaseColorPropId))
                _origPinEmitterColor = pinLightEmitterRenderer.sharedMaterial.GetColor(BaseColorPropId);
            else if (pinLightEmitterRenderer.sharedMaterial.HasProperty(ColorPropId))
                _origPinEmitterColor = pinLightEmitterRenderer.sharedMaterial.GetColor(ColorPropId);
        }

        if (coffinDustMotes != null)
        {
            _origDustRate = coffinDustMotes.emission.rateOverTime.constant;
        }

        int curtainCount = curtainsToDim != null ? curtainsToDim.Length : 0;
        _origCurtainWarmths = new float[curtainCount];
        for (int i = 0; i < curtainCount; i++)
        {
            _origCurtainWarmths[i] = curtainsToDim[i] != null
                ? curtainsToDim[i].GetMaterialDefaultAmbientWarmth()
                : 0.045f;
        }
    }

    /// <summary>
    /// 씬 시작 직후 완전한 어둠 상태로 초기화합니다.
    /// </summary>
    public void PrepareDarkStart()
    {
        AutoDiscoverReferences();
        CaptureOriginalSceneState();
        EnsureFxBuilt();
        SetSceneLightingFactor(0f);
        if (coffinDustMotes != null)
        {
            coffinDustMotes.Clear(true);
        }
        if (_fxRoot != null) _fxRoot.SetActive(true);
        currentElapsed = 0f;
        EvaluateAtTime(0f);
    }

    /// <summary>
    /// 0:00–0:38 진입 연출 전체 코루틴.
    /// </summary>
    public IEnumerator PlayIntroRoutine(Func<bool> isSkipRequested)
    {
        PrepareDarkStart();
        isPlayingIntro = true;
        float total = TotalDuration;
        currentElapsed = 0f;

        while (currentElapsed < total)
        {
            if (isSkipRequested != null && isSkipRequested())
            {
                Debug.Log("[FloatingLightsIntro] 진입 연출 스킵 요청 -> 조명 복원 후 다음 단계로 이동");
                break;
            }

            currentElapsed += Time.deltaTime;
            EvaluateAtTime(Mathf.Min(currentElapsed, total));
            yield return null;
        }

        RestoreSceneLightingImmediately();
        if (_fxRoot != null) _fxRoot.SetActive(false);
        isPlayingIntro = false;
    }

    /// <summary>
    /// 특정 시간(초)의 시각 상태로 즉시 갱신합니다 (검증/디버그 겸용).
    /// </summary>
    public void SeekToTime(float seconds)
    {
        AutoDiscoverReferences();
        CaptureOriginalSceneState();
        EnsureFxBuilt();
        if (_fxRoot != null) _fxRoot.SetActive(true);
        currentElapsed = Mathf.Clamp(seconds, 0f, TotalDuration);
        EvaluateAtTime(currentElapsed);
    }

    public void RestoreSceneLightingImmediately()
    {
        CaptureOriginalSceneState();
        SetSceneLightingFactor(1f);
        if (_coffinArrivalLight != null) _coffinArrivalLight.intensity = 0f;
        if (_figureAuraLight != null) _figureAuraLight.intensity = 0f;
    }

    private void SetSceneLightingFactor(float factor)
    {
        float f = Mathf.Clamp01(factor);

        // 1단계: 천장 핀 전구 -> 내려오는 빛줄기(VolumetricBeam)가 먼저 스스륵 켜짐
        float pinSmooth = SmoothStep01(0.00f, 0.42f, f);
        float beamSmooth = SmoothStep01(0.06f, 0.68f, f);

        // 2단계: 천장 조명이 먼저 켜진 뒤, 그 빛을 받아 관과 흰 천막이 지수 커브로 서서히 드러남
        float stageLinear = SmoothStep01(0.35f, 1.00f, f);
        float stageSmooth = stageLinear * stageLinear;

        if (sceneLightsToRamp != null && _origLightIntensities != null)
        {
            for (int i = 0; i < sceneLightsToRamp.Length; i++)
            {
                if (sceneLightsToRamp[i] != null)
                {
                    sceneLightsToRamp[i].intensity = _origLightIntensities[i] * stageSmooth;
                }
            }
        }

        if (volumetricBeamRenderer != null)
        {
            if (_beamMpb == null) _beamMpb = new MaterialPropertyBlock();
            volumetricBeamRenderer.GetPropertyBlock(_beamMpb);
            _beamMpb.SetFloat(IntensityPropId, _origBeamIntensity * beamSmooth);
            volumetricBeamRenderer.SetPropertyBlock(_beamMpb);
            volumetricBeamRenderer.enabled = beamSmooth > 0.002f;
        }

        if (pinLightEmitterRenderer != null)
        {
            if (_pinMpb == null) _pinMpb = new MaterialPropertyBlock();
            pinLightEmitterRenderer.GetPropertyBlock(_pinMpb);
            Color c = _origPinEmitterColor * pinSmooth;
            c.a = 1f;
            _pinMpb.SetColor(BaseColorPropId, c);
            _pinMpb.SetColor(ColorPropId, c);
            pinLightEmitterRenderer.SetPropertyBlock(_pinMpb);
            pinLightEmitterRenderer.enabled = pinSmooth > 0.005f;
        }

        if (coffinDustMotes != null)
        {
            var em = coffinDustMotes.emission;
            em.rateOverTime = _origDustRate * stageSmooth;
            if (stageSmooth <= 0.001f && coffinDustMotes.isPlaying)
                coffinDustMotes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            else if (stageSmooth > 0.05f && !coffinDustMotes.isPlaying)
                coffinDustMotes.Play(true);
        }

        if (curtainsToDim != null && _origCurtainWarmths != null)
        {
            for (int i = 0; i < curtainsToDim.Length; i++)
            {
                if (curtainsToDim[i] != null)
                {
                    curtainsToDim[i].SetAmbientWarmth(_origCurtainWarmths[i] * stageSmooth);
                }
            }
        }
    }

    private void EnsureFxBuilt()
    {
        if (_fxBuilt) return;
        _fxBuilt = true;

        var rig = FindFirstObjectByType<OVRCameraRig>();
        if (rig != null && rig.centerEyeAnchor != null) _camTransform = rig.centerEyeAnchor;
        else if (Camera.main != null) _camTransform = Camera.main.transform;

        _fxRoot = new GameObject("IntroLightFX_Runtime");
        _fxRoot.transform.SetParent(transform, false);

        Material starMat = starParticleMaterial != null
            ? starParticleMaterial
            : CreateFallbackMaterial("Custom/LuminousStarParticle", 2.0f);
        Material heroMat = heroOrbMaterial != null
            ? heroOrbMaterial
            : CreateFallbackMaterial("Custom/LuminousStarParticle", 2.5f);
        Material ribbonMat = flowRibbonMaterial != null
            ? flowRibbonMaterial
            : CreateFallbackMaterial("Custom/LuminousFlowRibbon", 2.1f);

        _ambientPs = CreateManualParticleSystem("AmbientFlowParticles", ambientParticleCount, starMat);
        _heroPs = CreateManualParticleSystem("HeroLightOrbs", heroOrbCount, heroMat);
        _figurePs = CreateManualParticleSystem("HumanSilhouetteParticles", figureParticleCount, starMat);

        _ambientParticles = new ParticleSystem.Particle[ambientParticleCount];
        _heroParticles = new ParticleSystem.Particle[heroOrbCount];
        _figureParticles = new ParticleSystem.Particle[figureParticleCount];

        // 통합 리본 메시 오브젝트 (1 draw call)
        GameObject ribbonGo = new GameObject("FlowingLightRibbons");
        ribbonGo.transform.SetParent(_fxRoot.transform, false);
        _ribbonFilter = ribbonGo.AddComponent<MeshFilter>();
        _ribbonRenderer = ribbonGo.AddComponent<MeshRenderer>();
        _ribbonRenderer.sharedMaterial = ribbonMat;
        _ribbonRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _ribbonRenderer.receiveShadows = false;

        int totalRibbons = figureRibbonCount + streamRibbonCount;
        int vertsPerRibbon = (RibbonSegments + 1) * 2;
        int trisPerRibbon = RibbonSegments * 6;
        _ribbonVerts = new Vector3[totalRibbons * vertsPerRibbon];
        _ribbonUvs = new Vector2[totalRibbons * vertsPerRibbon];
        _ribbonColors = new Color32[totalRibbons * vertsPerRibbon];
        _ribbonTris = new int[totalRibbons * trisPerRibbon];

        for (int r = 0; r < totalRibbons; r++)
        {
            int vBase = r * vertsPerRibbon;
            int tBase = r * trisPerRibbon;
            for (int s = 0; s <= RibbonSegments; s++)
            {
                float u = (float)s / RibbonSegments;
                int vi = vBase + s * 2;
                _ribbonUvs[vi] = new Vector2(u, 0f);
                _ribbonUvs[vi + 1] = new Vector2(u, 1f);

                if (s < RibbonSegments)
                {
                    int ti = tBase + s * 6;
                    _ribbonTris[ti + 0] = vi;
                    _ribbonTris[ti + 1] = vi + 1;
                    _ribbonTris[ti + 2] = vi + 2;
                    _ribbonTris[ti + 3] = vi + 2;
                    _ribbonTris[ti + 4] = vi + 1;
                    _ribbonTris[ti + 5] = vi + 3;
                }
            }
        }

        _ribbonMesh = new Mesh { name = "IntroFlowingRibbonsMesh" };
        _ribbonMesh.MarkDynamic();
        _ribbonMesh.vertices = _ribbonVerts;
        _ribbonMesh.uv = _ribbonUvs;
        _ribbonMesh.colors32 = _ribbonColors;
        _ribbonMesh.triangles = _ribbonTris;
        _ribbonMesh.bounds = new Bounds(new Vector3(0f, 1.5f, -3.5f), new Vector3(24f, 10f, 24f));
        _ribbonFilter.sharedMesh = _ribbonMesh;

        // 관 수렴 시 따뜻한 금백색 아우라 포인트 광원
        GameObject coffinGlowGo = new GameObject("CoffinArrivalGlow");
        coffinGlowGo.transform.SetParent(_fxRoot.transform, false);
        coffinGlowGo.transform.position = GetCoffinCenter() + new Vector3(0f, 0.25f, -0.15f);
        _coffinArrivalLight = coffinGlowGo.AddComponent<Light>();
        _coffinArrivalLight.type = LightType.Point;
        _coffinArrivalLight.color = warmCoffinGold;
        _coffinArrivalLight.range = 6.5f;
        _coffinArrivalLight.intensity = 0f;
        _coffinArrivalLight.shadows = LightShadows.None;

        // 사람 형상 형성 시 미세한 주변 연청/백색 글로우
        GameObject figGlowGo = new GameObject("FigureAuraLight");
        figGlowGo.transform.SetParent(_fxRoot.transform, false);
        figGlowGo.transform.position = figureWorldOrigin + new Vector3(0f, figureHeight * 0.6f, 0f);
        _figureAuraLight = figGlowGo.AddComponent<Light>();
        _figureAuraLight.type = LightType.Point;
        _figureAuraLight.color = iceBlueColor;
        _figureAuraLight.range = 3.2f;
        _figureAuraLight.intensity = 0f;
        _figureAuraLight.shadows = LightShadows.None;

        InitParticleLayouts();
    }

    private Material CreateFallbackMaterial(string shaderName, float intensity)
    {
        Shader sh = Shader.Find(shaderName);
        if (sh == null) sh = Shader.Find("Custom/DreamyDustMote");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        Material m = new Material(sh);
        if (m.HasProperty(IntensityPropId)) m.SetFloat(IntensityPropId, intensity);
        return m;
    }

    private ParticleSystem CreateManualParticleSystem(string goName, int maxCount, Material mat)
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
        renderer.minParticleSize = 0.0015f;
        renderer.maxParticleSize = 0.35f;

        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
    }

    private Vector3 GetCoffinCenter()
    {
        if (coffinTarget != null) return coffinTarget.position + coffinTargetOffset;
        return new Vector3(0f, 0.56f, 2.156f);
    }

    private void InitParticleLayouts()
    {
        var rng = new System.Random(20261201);
        float NextF() => (float)rng.NextDouble();
        float RangeF(float a, float b) => a + (b - a) * NextF();

        Vector3 viewerOrigin = new Vector3(0f, 0f, viewerStartZ);
        Vector3 figureCenter = figureWorldOrigin + new Vector3(0f, figureHeight * 0.56f, 0f);

        // 1) Ambient 1,800개 입자 — VR 360도 전방위로 감싸는 빛의 바다 & 파동
        _ambientData = new AmbientData[ambientParticleCount];
        for (int i = 0; i < ambientParticleCount; i++)
        {
            float r = NextF();
            int sheet;
            Vector3 p;

            if (r < 0.34f)
            {
                // Sheet 0: 360도 바닥 가까이 넓게 깔린 빛의 카펫
                sheet = 0;
                float az = RangeF(0f, Mathf.PI * 2f);
                float radius = Mathf.Lerp(1.6f, 8.2f, Mathf.Pow(NextF(), 0.75f));
                float x = Mathf.Sin(az) * radius;
                float z = viewerStartZ + Mathf.Cos(az) * radius;
                float ripple = Mathf.Sin(az * 3f + radius * 0.65f) * 0.08f;
                float y = RangeF(0.05f, 0.36f) + ripple;
                p = new Vector3(x, Mathf.Max(0.04f, y), z);
            }
            else if (r < 0.68f)
            {
                // Sheet 1: 관객 둘레를 360도로 유려하게 감싸며 출렁이는 2겹 우주 파동 띠
                sheet = 1;
                float az = RangeF(0f, Mathf.PI * 2f);
                float radius = RangeF(2.6f, 7.6f);
                float x = Mathf.Sin(az) * radius;
                float z = viewerStartZ + Mathf.Cos(az) * radius;
                float waveY = 1.25f + Mathf.Sin(az * 2.0f + 0.5f) * 0.68f + Mathf.Cos(az * 3.0f) * 0.25f;
                float y = waveY + RangeF(-0.32f, 0.32f);
                p = new Vector3(x, Mathf.Max(0.14f, y), z);
            }
            else if (r < 0.86f)
            {
                // Sheet 2: 정면(+Z) 관 쪽 복도를 가로지르는 웅장한 S자 파동 (레퍼런스 1 정면 뷰 강화)
                sheet = 2;
                float u = NextF();
                float x = Mathf.Lerp(-5.2f, 5.2f, u) + RangeF(-0.35f, 0.35f);
                float z = Mathf.Lerp(viewerStartZ + 1.5f, figureWorldOrigin.z + 2.2f, RangeF(0.05f, 0.98f));
                float waveY = 1.10f - Mathf.Sin(u * Mathf.PI * 1.45f) * 0.62f + RangeF(-0.28f, 0.28f);
                p = new Vector3(x, Mathf.Max(0.12f, waveY), z);
            }
            else
            {
                // Sheet 3: 360도 고공·중공에 고르게 흩어진 별빛 입자 (고개를 위/뒤로 돌려도 공간감 유지)
                sheet = 3;
                float az = RangeF(0f, Mathf.PI * 2f);
                float radius = RangeF(2.4f, 8.6f);
                float x = Mathf.Sin(az) * radius;
                float z = viewerStartZ + Mathf.Cos(az) * radius;
                float y = RangeF(0.20f, 3.10f);
                p = new Vector3(x, y, z);
            }

            float colorPick = NextF();
            Color col = colorPick < 0.35f ? deepBlueColor
                      : colorPick < 0.68f ? iceBlueColor
                      : colorPick < 0.90f ? lavenderColor
                      : pearlWhiteColor;

            float distFromTarget = Vector3.Distance(p, figureCenter);
            // 2배 더 느리고 유려한 시선 집중 응집 (약 16~22초)
            float delayNorm = Mathf.Clamp01(distFromTarget / 13.0f);
            float gatherDelay = delayNorm * 5.6f + RangeF(0f, 2.6f);
            float gatherDur = RangeF(12.0f, 15.5f);

            // 카메라 뒤쪽 입자는 좌/우 외곽으로 돌아 전방 시야를 스치며 모이도록 부호 결정
            float swirlSign = Mathf.Abs(p.x) > 0.15f ? Mathf.Sign(p.x) : (NextF() < 0.5f ? -1f : 1f);

            _ambientData[i] = new AmbientData
            {
                basePos = p,
                sheetIndex = sheet,
                phase = RangeF(0f, Mathf.PI * 2f),
                bobSpeed = RangeF(0.28f, 0.64f),
                bobAmp = RangeF(0.07f, 0.22f),
                baseSize = RangeF(0.024f, 0.058f),
                gatherDelay = gatherDelay,
                gatherDuration = gatherDur,
                swirlSign = swirlSign,
                arcHeight = RangeF(0.30f, 1.15f),
                baseColor = col
            };
        }

        // 2) Hero Orbs (28개) — 360도 전방위(바닥 가까이 근거리 + 사방 중·원거리)에서 서로 다른 높이로 오르내림
        _heroData = new HeroData[heroOrbCount];
        for (int i = 0; i < heroOrbCount; i++)
        {
            bool isSeed = (i == 0 || i == 1);
            Vector3 pos;
            float appear;
            float size;
            Color col;

            if (isSeed)
            {
                float side = i == 0 ? -1f : 1f;
                pos = new Vector3(side * RangeF(1.1f, 1.8f), RangeF(0.45f, 1.15f), RangeF(-1.4f, 0.2f));
                appear = RangeF(1.0f, 2.2f);
                size = 0.25f;
                col = i == 0 ? pearlWhiteColor : iceBlueColor;
            }
            else if (i < 12)
            {
                // 360도 바닥 가까이에서 먼저 보이는 빛들
                float az = ((i - 2) / 10f) * Mathf.PI * 2f + RangeF(-0.22f, 0.22f);
                float radius = RangeF(1.8f, 4.2f);
                pos = viewerOrigin + new Vector3(Mathf.Sin(az) * radius, RangeF(0.14f, 0.48f), Mathf.Cos(az) * radius);
                appear = RangeF(0.0f, 1.6f);
                size = RangeF(0.16f, 0.24f);
                col = (i % 2 == 0) ? iceBlueColor : warmCoffinGold;
            }
            else
            {
                // 360도 중·원거리 서로 다른 높이의 부유 빛들
                float az = ((i - 12) / Mathf.Max(1f, heroOrbCount - 12)) * Mathf.PI * 2f + RangeF(-0.25f, 0.25f);
                float radius = RangeF(3.5f, 7.6f);
                pos = viewerOrigin + new Vector3(Mathf.Sin(az) * radius, RangeF(0.45f, 2.25f), Mathf.Cos(az) * radius);
                appear = RangeF(1.4f, 4.4f);
                size = RangeF(0.15f, 0.24f);
                col = (i % 3 == 0) ? lavenderColor : (i % 3 == 1 ? iceBlueColor : pearlWhiteColor);
            }

            _heroData[i] = new HeroData
            {
                basePos = pos,
                phase = RangeF(0f, Mathf.PI * 2f),
                bobSpeed = RangeF(0.24f, 0.52f),
                bobAmp = RangeF(0.15f, 0.38f),
                size = size,
                appearTime = appear,
                gatherDelay = RangeF(0.4f, 5.8f),
                isFigureSeed = isSeed,
                seedIndex = i,
                color = col
            };
        }

        // 3) Human Silhouette Point Cloud (850개) — 레퍼런스 3 스타일:
        //    뚜렷한 머리·목·옷깃·넓은 어깨·상반신 외곽 실루엣(72%) + 어두운 내부의 성긴 별가루(18%) + 외곽 빛무리(10%)
        _figureData = new FigureData[figureParticleCount];
        for (int i = 0; i < figureParticleCount; i++)
        {
            float kind = NextF();
            float hNorm;
            Vector3 localPos;
            float pSize;
            Color pCol;

            if (kind < 0.72f)
            {
                // 외곽 윤곽(Rim Halo) 집중 배치 — 머리·목·어깨선이 한눈에 사람으로 읽힘
                hNorm = SampleBustHeightNorm(rng);
                float halfW = GetBustHalfWidth(hNorm);
                float side = NextF() < 0.5f ? -1f : 1f;

                // 머리 정수리 아치(hNorm > 0.93)는 위쪽 반원 곡선을 따라 연속 분포
                if (hNorm > 0.92f)
                {
                    float topAng = RangeF(0f, Mathf.PI);
                    float rx = 0.205f;
                    float ry = 0.085f;
                    float x = Mathf.Cos(topAng) * rx + RangeF(-0.025f, 0.025f);
                    float y = (0.915f + Mathf.Sin(topAng) * ry) * figureHeight + RangeF(-0.02f, 0.02f);
                    float z = RangeF(-0.14f, 0.14f);
                    localPos = new Vector3(x, y, z);
                }
                else
                {
                    float edgeJitter = RangeF(-0.055f, 0.045f);
                    float x = side * Mathf.Max(0.01f, halfW + edgeJitter);
                    float y = hNorm * figureHeight;
                    float depth = GetBustHalfDepth(hNorm);
                    float z = RangeF(-depth, depth);
                    localPos = new Vector3(x, y, z);
                }

                pSize = RangeF(0.026f, 0.052f);
                pCol = NextF() < 0.65f ? pearlWhiteColor : iceBlueColor;
            }
            else if (kind < 0.90f)
            {
                // 실루엣 내부의 성긴 별빛 가루 (레퍼런스 3의 검은 몸 안 미세한 흰 점들)
                hNorm = RangeF(0.08f, 0.97f);
                float halfW = GetBustHalfWidth(hNorm);
                float depth = GetBustHalfDepth(hNorm);
                float x = RangeF(-halfW * 0.88f, halfW * 0.88f);
                float y = hNorm * figureHeight;
                float z = RangeF(-depth, depth);
                localPos = new Vector3(x, y, z);
                pSize = RangeF(0.016f, 0.032f);
                pCol = NextF() < 0.55f ? pearlWhiteColor : lavenderColor;
            }
            else
            {
                // 머리·어깨 바깥쪽을 은은하게 감싸는 외곽 빛 안개 입자
                hNorm = RangeF(0.20f, 1.04f);
                float halfW = GetBustHalfWidth(Mathf.Clamp(hNorm, 0.08f, 0.98f));
                float side = NextF() < 0.5f ? -1f : 1f;
                float haloOffset = RangeF(0.06f, 0.36f);
                float x = side * (halfW + haloOffset);
                float y = hNorm * figureHeight + RangeF(-0.06f, 0.08f);
                float z = RangeF(-0.24f, 0.24f);
                localPos = new Vector3(x, y, z);
                pSize = RangeF(0.018f, 0.038f);
                pCol = NextF() < 0.5f ? iceBlueColor : pearlWhiteColor;
            }

            float ang = Mathf.Atan2(localPos.z, localPos.x);
            StoreFigureParticle(i, localPos, ang, hNorm, pSize, pCol, rng);
        }

        // 4) 사람 형상을 우아하게 감싸는 10가닥 실크 빛 리본 (레퍼런스 3 스타일: 머리 아치 + 목/어깨 대각선 스윕 + 상체 감싸기)
        _figureRibbons = new FigureRibbonData[figureRibbonCount];
        float H = figureHeight;
        for (int i = 0; i < figureRibbonCount; i++)
        {
            Vector3 p0, p1, p2, p3;
            float width;
            Color col = (i % 3 == 0) ? pearlWhiteColor : (i % 3 == 1 ? iceBlueColor : lavenderColor);

            switch (i % 10)
            {
                case 0: // 정수리 위를 감싸며 좌측 뺨 -> 우상단으로 뻗는 대표 빛 띠 (레퍼런스 3 상단)
                    p0 = new Vector3(-0.62f, 0.74f * H, 0.08f);
                    p1 = new Vector3(-0.36f, 1.04f * H, -0.18f);
                    p2 = new Vector3(0.28f, 1.08f * H, 0.16f);
                    p3 = new Vector3(0.72f, 0.92f * H, -0.05f);
                    width = 0.085f;
                    break;
                case 1: // 좌측 턱/귀 옆에서 머리 뒤를 감아 우측 어깨로 흘러내리는 빛 띠
                    p0 = new Vector3(-0.52f, 0.86f * H, -0.14f);
                    p1 = new Vector3(-0.22f, 0.72f * H, 0.20f);
                    p2 = new Vector3(0.24f, 0.88f * H, 0.18f);
                    p3 = new Vector3(0.85f, 0.60f * H, -0.10f);
                    width = 0.105f;
                    break;
                case 2: // 좌측 목·어깨를 크게 감싸며 우측 바깥으로 흐르는 넓은 실크 띠
                    p0 = new Vector3(-0.92f, 0.56f * H, -0.12f);
                    p1 = new Vector3(-0.34f, 0.68f * H, 0.22f);
                    p2 = new Vector3(0.22f, 0.62f * H, 0.24f);
                    p3 = new Vector3(0.95f, 0.54f * H, -0.08f);
                    width = 0.125f;
                    break;
                case 3: // 머리 왼쪽 윤곽을 따라 감아 올라가는 얇은 하이라이트 리본
                    p0 = new Vector3(-0.68f, 0.62f * H, 0.06f);
                    p1 = new Vector3(-0.46f, 0.88f * H, 0.16f);
                    p2 = new Vector3(-0.08f, 1.03f * H, -0.14f);
                    p3 = new Vector3(0.46f, 1.05f * H, 0.06f);
                    width = 0.062f;
                    break;
                case 4: // 우측 턱·목에서 좌측 어깨로 교차하는 대각선 실크 띠
                    p0 = new Vector3(0.76f, 0.72f * H, 0.08f);
                    p1 = new Vector3(0.28f, 0.64f * H, -0.22f);
                    p2 = new Vector3(-0.26f, 0.58f * H, 0.22f);
                    p3 = new Vector3(-0.88f, 0.44f * H, -0.08f);
                    width = 0.110f;
                    break;
                case 5: // 상반신 중앙을 부드럽게 감싸는 곡선 띠
                    p0 = new Vector3(-0.84f, 0.38f * H, 0.14f);
                    p1 = new Vector3(-0.30f, 0.48f * H, 0.26f);
                    p2 = new Vector3(0.35f, 0.36f * H, -0.20f);
                    p3 = new Vector3(0.86f, 0.46f * H, 0.08f);
                    width = 0.095f;
                    break;
                case 6: // 하단 허리·자락을 크게 휘감는 대표 하단 빛 띠 (레퍼런스 3 하단)
                    p0 = new Vector3(-0.90f, 0.18f * H, -0.10f);
                    p1 = new Vector3(-0.28f, 0.14f * H, 0.28f);
                    p2 = new Vector3(0.32f, 0.22f * H, 0.26f);
                    p3 = new Vector3(0.88f, 0.32f * H, -0.12f);
                    width = 0.135f;
                    break;
                case 7: // 하단 역방향 교차 빛 띠
                    p0 = new Vector3(0.84f, 0.16f * H, 0.12f);
                    p1 = new Vector3(0.24f, 0.24f * H, -0.24f);
                    p2 = new Vector3(-0.30f, 0.18f * H, 0.22f);
                    p3 = new Vector3(-0.82f, 0.28f * H, -0.10f);
                    width = 0.090f;
                    break;
                case 8: // 우측 머리·어깨 외곽을 스치며 퍼지는 얇은 안개 띠
                    p0 = new Vector3(0.18f, 0.96f * H, -0.12f);
                    p1 = new Vector3(0.46f, 0.80f * H, 0.16f);
                    p2 = new Vector3(0.58f, 0.56f * H, 0.18f);
                    p3 = new Vector3(0.96f, 0.42f * H, -0.06f);
                    width = 0.072f;
                    break;
                default: // 좌측 어깨 외곽을 스치며 아래로 흐르는 얇은 안개 띠
                    p0 = new Vector3(-0.22f, 0.92f * H, 0.12f);
                    p1 = new Vector3(-0.48f, 0.72f * H, -0.16f);
                    p2 = new Vector3(-0.62f, 0.48f * H, 0.18f);
                    p3 = new Vector3(-0.92f, 0.30f * H, -0.08f);
                    width = 0.072f;
                    break;
            }

            _figureRibbons[i] = new FigureRibbonData
            {
                p0 = p0,
                p1 = p1,
                p2 = p2,
                p3 = p3,
                waveFreq = RangeF(1.6f, 2.8f),
                waveAmp = RangeF(0.035f, 0.075f),
                phase = RangeF(0f, Mathf.PI * 2f),
                driftSpeed = RangeF(0.45f, 0.85f),
                width = width,
                flowDelay = RangeF(0.0f, 0.75f),
                color = col
            };
        }

        // 5) 360도 사방에서 정면 사람 형상으로 천천히 흘러드는 16가닥 에너지 리본 (시선 집중 유도)
        _streamRibbons = new StreamRibbonData[streamRibbonCount];
        for (int i = 0; i < streamRibbonCount; i++)
        {
            // 360도 전방위 시작점 (좌/우/후방 외곽에서 출발해 시야 옆을 스치며 정면으로 휘어 들어옴)
            float az = ((float)i / streamRibbonCount) * Mathf.PI * 2f + RangeF(-0.14f, 0.14f);
            float startRadius = RangeF(4.8f, 7.8f);
            float startY = RangeF(0.20f, 2.45f);
            Vector3 start = viewerOrigin + new Vector3(Mathf.Sin(az) * startRadius, startY, Mathf.Cos(az) * startRadius);

            // 카메라를 정면 통과하지 않고 좌/우 바깥쪽을 크게 돌아 전방(+Z)으로 진입하도록 제어점 설정
            float side = Mathf.Sin(az) >= 0f ? 1f : -1f;
            Vector3 c1 = new Vector3(
                side * RangeF(2.8f, 4.8f),
                Mathf.Lerp(startY, figureCenter.y, 0.35f) + RangeF(-0.3f, 0.55f),
                Mathf.Lerp(start.z, figureCenter.z, 0.42f)
            );
            Vector3 c2 = new Vector3(
                side * RangeF(0.95f, 2.15f),
                Mathf.Lerp(startY, figureCenter.y, 0.78f) + RangeF(-0.25f, 0.40f),
                Mathf.Lerp(viewerStartZ + 1.8f, figureCenter.z, 0.72f)
            );

            Color col = (i % 3 == 0) ? iceBlueColor : (i % 3 == 1 ? lavenderColor : pearlWhiteColor);

            _streamRibbons[i] = new StreamRibbonData
            {
                startPos = start,
                ctrl1 = c1,
                ctrl2 = c2,
                width = RangeF(0.060f, 0.145f),
                startDelay = RangeF(0.0f, 5.2f),
                duration = RangeF(14.0f, 18.0f),
                waveFreq = RangeF(2.0f, 3.6f),
                waveAmp = RangeF(0.12f, 0.26f),
                phase = RangeF(0f, Mathf.PI * 2f),
                color = col
            };
        }
    }

    /// <summary>
    /// 레퍼런스 3 상반신 실루엣(머리 · 턱 · 목 · 옷깃 · 넓은 어깨 · 상체)의 높이별 반폭(m).
    /// </summary>
    private float GetBustHalfWidth(float hNorm)
    {
        float scale = figureHeight / 2.45f;
        if (hNorm >= 0.74f)
        {
            // 머리 (0.74 ~ 0.99): 정수리는 둥글고, 귀/관자놀이 부근이 가장 넓으며 턱 쪽으로 살짝 좁아짐
            float u = Mathf.InverseLerp(0.74f, 0.99f, hNorm);
            float dome = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI);
            float jawTaper = Mathf.Lerp(0.74f, 1.0f, Mathf.SmoothStep(0f, 0.45f, u));
            return (0.215f * Mathf.Pow(Mathf.Max(0.02f, dome), 0.58f) * jawTaper) * scale;
        }
        if (hNorm >= 0.64f)
        {
            // 목 & 옷깃 (0.64 ~ 0.74)
            float u = Mathf.InverseLerp(0.64f, 0.74f, hNorm);
            float collarFlare = u < 0.35f ? Mathf.Lerp(0.22f, 0.145f, u / 0.35f) : Mathf.Lerp(0.145f, 0.135f, (u - 0.35f) / 0.65f);
            return collarFlare * scale;
        }
        if (hNorm >= 0.46f)
        {
            // 승모근 -> 넓은 둥근 어깨선 (0.46 ~ 0.64)
            float u = Mathf.InverseLerp(0.46f, 0.64f, hNorm);
            float shoulderCurve = Mathf.SmoothStep(0f, 1f, 1f - u);
            return Mathf.Lerp(0.21f, 0.56f, Mathf.Pow(shoulderCurve, 0.62f)) * scale;
        }
        // 넓은 상반신·팔 외곽 (0.06 ~ 0.46)
        float lowU = Mathf.InverseLerp(0.06f, 0.46f, hNorm);
        return Mathf.Lerp(0.46f, 0.57f, Mathf.SmoothStep(0f, 1f, lowU)) * scale;
    }

    private float GetBustHalfDepth(float hNorm)
    {
        float scale = figureHeight / 2.45f;
        if (hNorm >= 0.74f) return 0.16f * scale;
        if (hNorm >= 0.64f) return 0.11f * scale;
        return 0.18f * scale;
    }

    private float SampleBustHeightNorm(System.Random rng)
    {
        // 머리(0.74~0.98)와 목/어깨(0.46~0.74)에 밀도를 충분히 배분
        float r = (float)rng.NextDouble();
        if (r < 0.36f) return 0.74f + (float)rng.NextDouble() * 0.24f;
        if (r < 0.76f) return 0.46f + (float)rng.NextDouble() * 0.28f;
        return 0.08f + (float)rng.NextDouble() * 0.38f;
    }

    private void StoreFigureParticle(int idx, Vector3 local, float angle, float hNorm, float size, Color col, System.Random rng)
    {
        float NextF() => (float)rng.NextDouble();
        // 스스륵 사라질 때 위로 은은히 피어오르며 흩어지는 미세 드리프트 (절대 좌우 2개로 갈라지지 않음)
        Vector3 drift = new Vector3(
            (NextF() - 0.5f) * 0.26f,
            0.22f + NextF() * 0.48f,
            0.12f + NextF() * 0.32f
        );

        _figureData[idx] = new FigureData
        {
            localOffset = local,
            angle = angle,
            heightNorm = hNorm,
            radialDist = new Vector2(local.x, local.z).magnitude,
            orbitSpeed = (idx % 2 == 0 ? 1f : -1f) * (0.12f + 0.22f * NextF()),
            size = size,
            flowDelay = NextF() * 1.15f,
            swirlSign = local.x >= 0f ? 1f : -1f,
            dissolveDrift = drift,
            color = col
        };
    }

    private void EvaluateAtTime(float t)
    {
        Vector3 coffin = GetCoffinCenter();
        Vector3 figureCenter = figureWorldOrigin + new Vector3(0f, figureHeight * 0.56f, 0f);
        Vector3 camPos = _camTransform != null
            ? _camTransform.position
            : new Vector3(0f, 1.0f, viewerStartZ);

        // 1) 관 주변 기존 씬 조명: 모든 빛과 사람 형상이 서서히 사라진 뒤(lightsRampStart ~ lightsRampEnd) 딱 켜짐
        float lightRamp = Mathf.InverseLerp(lightsRampStart, lightsRampEnd, t);
        SetSceneLightingFactor(lightRamp);

        // 천장 핀 조명이 먼저 켜지고 관이 드러나도록 내부 보조 포인트광은 0으로 유지
        if (_coffinArrivalLight != null)
        {
            _coffinArrivalLight.intensity = 0f;
        }

        // 커튼 윤곽이 미리 비치지 않도록 FigureAuraLight는 0으로 유지
        if (_figureAuraLight != null)
        {
            _figureAuraLight.intensity = 0f;
        }

        // 2) 사람 형상 알파: 주변 빛들이 모여들기 시작하면서 서서히 형성(figureFormStart~figureFormEnd) -> 28.5~33.0초에 관으로 흐르며 소멸
        float figAppear = SmoothStep01(figureFormStart, figureFormEnd, t);
        float figAllGone = 1f - SmoothStep01(figureFlowStart + 2.4f, surroundGatherEnd, t);

        // 3) Ambient 입자 갱신 (20초부터 관 앞 사람 형상 지점으로 모여들며 사람 형상 생성에 합류)
        UpdateAmbientParticles(t, figureCenter, coffin);

        // 4) Hero Orbs 갱신
        UpdateHeroOrbs(t, figureCenter, coffin);

        // 5) 사람 형상 입자 갱신
        UpdateFigureParticles(t, coffin, figAppear * figAllGone);

        // 6) 통합 리본 메시 갱신 (사람 감싸기 8가닥 + 관/사람 형상으로 수렴하는 스트림 12가닥)
        UpdateAllRibbons(t, figureCenter, coffin, camPos, figAppear);
    }

    private void UpdateAmbientParticles(float t, Vector3 figureCenter, Vector3 coffin)
    {
        // 초반 0~1.5초는 바닥 대표 빛이 먼저 보이고, 1.5~6.5초에 걸쳐 공간 입자 물결이 서서히 드러남
        float introReveal = SmoothStep01(1.2f, 6.5f, t);
        // 사람 형상이 완성되는 시점(28.5~30.5s)까지 주변 입자들이 사람 형상/관 중심으로 모두 흡수되어 정리됨
        float gatherGlobalEndFade = 1f - SmoothStep01(figureFlowStart + 1.0f, surroundGatherEnd - 0.8f, t);

        for (int i = 0; i < ambientParticleCount; i++)
        {
            ref readonly AmbientData d = ref _ambientData[i];

            // 기본 부유 위치 (0~20초: 서로 다른 높이에서 천천히 오르내림)
            float bobY = Mathf.Sin(t * d.bobSpeed + d.phase) * d.bobAmp;
            float driftX = Mathf.Cos(t * (d.bobSpeed * 0.55f) + d.phase) * 0.14f;
            float driftZ = Mathf.Sin(t * (d.bobSpeed * 0.42f) + d.phase * 1.3f) * 0.12f;
            Vector3 floatPos = d.basePos + new Vector3(driftX, bobY, driftZ);

            float alpha = introReveal * gatherGlobalEndFade;
            Color col = d.baseColor;
            float size = d.baseSize;
            Vector3 pos = floatPos;

            if (t > surroundGatherStart + d.gatherDelay)
            {
                float u = Mathf.Clamp01((t - (surroundGatherStart + d.gatherDelay)) / d.gatherDuration);
                float eased = u * u * (3f - 2f * u);

                // 입자들이 360도 사방(뒤쪽은 좌우 외곽을 돌아 시선을 이끌며)에서 관 앞 사람 형상으로 천천히 모여듦
                Vector3 convergeTarget = figureCenter
                    + new Vector3(Mathf.Cos(d.phase) * 0.42f, Mathf.Sin(d.phase * 1.7f) * 0.72f, 0f);
                Vector3 mid = Vector3.Lerp(floatPos, convergeTarget, 0.50f);
                mid.y += d.arcHeight * Mathf.Sin(u * Mathf.PI);
                // 뒤쪽(z < viewerStartZ + 0.5)에 있던 입자는 좌우로 더 넓게 돌아 시야 옆을 스치며 전방으로 진입
                float sideArc = floatPos.z < viewerStartZ + 0.5f ? 2.4f : 0.75f;
                mid.x += d.swirlSign * (sideArc + 0.35f * Mathf.Sin(d.phase)) * Mathf.Sin(u * Mathf.PI);

                pos = EvalQuadraticBezier(floatPos, mid, convergeTarget, eased);

                // 중심에 가까워질수록 영롱한 백청색으로 빛나며 사람 형상으로 녹아듦
                col = Color.Lerp(d.baseColor, pearlWhiteColor, Mathf.Pow(eased, 1.8f));
                size = d.baseSize * Mathf.Lerp(1.0f, 1.32f, Mathf.Sin(u * Mathf.PI));
                float arriveFade = 1f - SmoothStep01(0.76f, 1.0f, u);
                alpha *= arriveFade;
            }
            else
            {
                float twinkle = 0.62f + 0.38f * Mathf.Sin(t * (d.bobSpeed * 2.1f) + d.phase);
                alpha *= twinkle * 0.78f;
            }

            Color c = col;
            c.a = Mathf.Clamp01(alpha);

            _ambientParticles[i].position = pos;
            _ambientParticles[i].startSize = alpha > 0.002f ? size : 0f;
            _ambientParticles[i].startColor = c;
            _ambientParticles[i].remainingLifetime = 10f;
            _ambientParticles[i].startLifetime = 10f;
        }

        _ambientPs.SetParticles(_ambientParticles, ambientParticleCount);
    }

    private void UpdateHeroOrbs(float t, Vector3 figureCenter, Vector3 coffin)
    {
        float globalEndFade = 1f - SmoothStep01(surroundGatherEnd - 1.5f, surroundGatherEnd, t);

        for (int i = 0; i < heroOrbCount; i++)
        {
            ref readonly HeroData d = ref _heroData[i];

            float reveal = SmoothStep01(d.appearTime, d.appearTime + 2.2f, t);
            float bobY = Mathf.Sin(t * d.bobSpeed + d.phase) * d.bobAmp;
            float swayX = Mathf.Cos(t * (d.bobSpeed * 0.6f) + d.phase) * 0.16f;
            Vector3 floatPos = d.basePos + new Vector3(swayX, bobY, 0f);

            Vector3 pos = floatPos;
            Color col = d.color;
            float size = d.size;
            float alpha = reveal * globalEndFade * (0.78f + 0.22f * Mathf.Sin(t * 1.4f + d.phase));

            if (d.isFigureSeed)
            {
                // 20s ~ 24.5s: 멀리 있던 빛 2점이 중앙으로 모여 사람 형상 형성의 핵심이 됨
                if (t >= surroundGatherStart && t < figureFlowStart)
                {
                    float u = SmoothStep01(surroundGatherStart, figureFormStart + 2.5f, t);
                    float orbitAng = t * 1.6f + d.seedIndex * Mathf.PI;
                    Vector3 target = figureCenter + new Vector3(
                        Mathf.Cos(orbitAng) * Mathf.Lerp(0.45f, 0.10f, u),
                        Mathf.Sin(orbitAng * 0.7f) * 0.16f,
                        Mathf.Sin(orbitAng) * Mathf.Lerp(0.35f, 0.08f, u)
                    );
                    pos = Vector3.Lerp(floatPos, target, u);
                    size = d.size * Mathf.Lerp(1.0f, 1.25f, u);
                    alpha *= 1f - SmoothStep01(figureFormStart + 1.5f, figureFormEnd, t) * 0.85f;
                }
                else if (t >= figureFlowStart)
                {
                    float u = Mathf.Clamp01((t - figureFlowStart) / Mathf.Max(0.5f, surroundGatherEnd - figureFlowStart));
                    float eased = u * u * (3f - 2f * u);
                    Vector3 mid = Vector3.Lerp(figureCenter, coffin, 0.5f) + new Vector3((d.seedIndex == 0 ? -0.35f : 0.35f), 0.30f, 0f);
                    pos = EvalQuadraticBezier(figureCenter, mid, coffin, eased);
                    col = Color.Lerp(pearlWhiteColor, warmCoffinGold, eased);
                    alpha *= (1f - SmoothStep01(0.65f, 1.0f, u));
                }
            }
            else if (t > surroundGatherStart + d.gatherDelay)
            {
                // 360도 대표 빛들도 10초 이후 좌우 외곽을 돌아 정면 사람 형상으로 2배 더 천천히 모여 흡수됨
                float u = Mathf.Clamp01((t - (surroundGatherStart + d.gatherDelay)) / 14.5f);
                float eased = u * u * (3f - 2f * u);
                float sideSign = Mathf.Abs(floatPos.x) > 0.1f ? Mathf.Sign(floatPos.x) : (i % 2 == 0 ? 1f : -1f);
                float sideArc = floatPos.z < viewerStartZ + 0.5f ? 2.2f : 0.75f;
                Vector3 mid = Vector3.Lerp(floatPos, figureCenter, 0.5f) + new Vector3(sideSign * sideArc, 0.45f, 0f);
                pos = EvalQuadraticBezier(floatPos, mid, figureCenter, eased);
                col = Color.Lerp(d.color, pearlWhiteColor, eased * eased);
                alpha *= (1f - SmoothStep01(0.72f, 1.0f, u));
            }

            Color c = col;
            c.a = Mathf.Clamp01(alpha);

            _heroParticles[i].position = pos;
            _heroParticles[i].startSize = alpha > 0.002f ? size : 0f;
            _heroParticles[i].startColor = c;
            _heroParticles[i].remainingLifetime = 10f;
            _heroParticles[i].startLifetime = 10f;
        }

        _heroPs.SetParticles(_heroParticles, heroOrbCount);
    }

    private void UpdateFigureParticles(float t, Vector3 coffin, float globalMask)
    {
        if (globalMask <= 0.001f)
        {
            for (int i = 0; i < figureParticleCount; i++)
            {
                _figureParticles[i].startSize = 0f;
                _figureParticles[i].remainingLifetime = 10f;
                _figureParticles[i].startLifetime = 10f;
            }
            _figurePs.SetParticles(_figureParticles, figureParticleCount);
            return;
        }

        float formProgress = SmoothStep01(figureFormStart, figureFormEnd, t);
        float dissolveDur = Mathf.Max(1.0f, surroundGatherEnd - figureFlowStart);

        for (int i = 0; i < figureParticleCount; i++)
        {
            ref readonly FigureData d = ref _figureData[i];

            // 주변 빛이 천천히 안쪽으로 응집되며 레퍼런스 3의 사람 형상이 부드럽게 드러남
            float spread = Mathf.Lerp(2.15f, 1.0f, formProgress);
            float gentleSway = Mathf.Sin(t * 0.9f + d.heightNorm * 4.5f + d.angle) * 0.018f;
            Vector3 formedLocal = new Vector3(
                d.localOffset.x * spread + gentleSway,
                d.localOffset.y + Mathf.Cos(t * 0.85f + d.angle) * 0.016f,
                d.localOffset.z * spread
            );
            Vector3 worldPos = figureWorldOrigin + formedLocal;

            Color col = d.color;
            float alpha = globalMask * formProgress;
            float size = d.size;

            // 33.0s ~ 37.5s: 2개로 갈라지지 않고, 형태 그대로 미세한 빛가루가 위로 은은히 피어오르며 스스륵 소멸
            if (t > figureFlowStart)
            {
                float u = Mathf.Clamp01((t - (figureFlowStart + d.flowDelay * 0.45f)) / Mathf.Max(0.8f, dissolveDur - d.flowDelay * 0.45f));
                float eased = u * u * (3f - 2f * u);
                worldPos += d.dissolveDrift * eased;
                size = d.size * Mathf.Lerp(1.0f, 0.45f, eased);
                alpha *= 1f - eased;
            }
            else
            {
                alpha *= 0.70f + 0.30f * Mathf.Sin(t * 2.0f + d.angle * 3f);
            }

            Color c = col;
            c.a = Mathf.Clamp01(alpha);

            _figureParticles[i].position = worldPos;
            _figureParticles[i].startSize = alpha > 0.002f ? size : 0f;
            _figureParticles[i].startColor = c;
            _figureParticles[i].remainingLifetime = 10f;
            _figureParticles[i].startLifetime = 10f;
        }

        _figurePs.SetParticles(_figureParticles, figureParticleCount);
    }

    private void UpdateAllRibbons(float t, Vector3 figureCenter, Vector3 coffin, Vector3 camPos, float figAppear)
    {
        int ribbonIdx = 0;
        float dissolveDur = Mathf.Max(1.0f, surroundGatherEnd - figureFlowStart);

        // A) 사람 형상을 감싸는 10가닥 실크 빛 리본 (레퍼런스 3 스타일 -> 스스륵 위로 흩어지며 소멸)
        for (int i = 0; i < figureRibbonCount; i++)
        {
            FigureRibbonData fr = _figureRibbons[i];
            float dissolveU = Mathf.Clamp01((t - (figureFlowStart + fr.flowDelay * 0.4f)) / Mathf.Max(0.8f, dissolveDur - fr.flowDelay * 0.4f));
            float dissolveEased = dissolveU * dissolveU * (3f - 2f * dissolveU);
            float ribbonAlpha = figAppear * (1f - dissolveEased);
            float formSpread = Mathf.Lerp(1.45f, 1.0f, figAppear);

            WriteRibbonGeometry(ribbonIdx++, camPos, fr.width * Mathf.Lerp(1f, 0.55f, dissolveEased), fr.color, ribbonAlpha * 0.68f, (sNorm) =>
            {
                Vector3 localP = EvalCubicBezier(fr.p0, fr.p1, fr.p2, fr.p3, sNorm) * formSpread;
                // 실크처럼 천천히 숨 쉬는 유기적 파동
                float env = Mathf.Sin(sNorm * Mathf.PI);
                float waveY = Mathf.Sin(sNorm * fr.waveFreq * Mathf.PI - t * fr.driftSpeed + fr.phase) * fr.waveAmp * env;
                float waveZ = Mathf.Cos(sNorm * fr.waveFreq * Mathf.PI * 0.8f - t * (fr.driftSpeed * 0.8f) + fr.phase) * (fr.waveAmp * 0.8f) * env;
                localP.y += waveY + dissolveEased * 0.35f;
                localP.z += waveZ + dissolveEased * 0.25f;
                return figureWorldOrigin + localP;
            });
        }

        // B) 360도 주변 공간에서 정면 사람 형상으로 천천히 흘러드는 16가닥 에너지 리본
        float streamGlobalEnd = 1f - SmoothStep01(figureFormEnd + 0.2f, figureFlowStart + 1.2f, t);
        for (int i = 0; i < streamRibbonCount; i++)
        {
            StreamRibbonData sr = _streamRibbons[i];
            float localT = (t - (surroundGatherStart + sr.startDelay)) / sr.duration;

            float appear = SmoothStep01(0.0f, 0.20f, localT);
            float disappear = 1f - SmoothStep01(0.76f, 1.0f, localT);
            float alpha = appear * disappear * streamGlobalEnd * 0.65f;

            float headU = Mathf.Clamp01(localT * 1.40f);
            float tailU = Mathf.Clamp01((localT - 0.30f) * 1.38f);

            Color col = Color.Lerp(sr.color, pearlWhiteColor, Mathf.Clamp01(localT * 0.55f));
            Vector3 ribbonTarget = figureCenter;

            WriteRibbonGeometry(ribbonIdx++, camPos, sr.width, col, alpha, (sNorm) =>
            {
                float curveU = Mathf.Lerp(tailU, headU, sNorm);
                Vector3 p = EvalCubicBezier(sr.startPos, sr.ctrl1, sr.ctrl2, ribbonTarget, curveU);
                float waveEnv = Mathf.Sin(curveU * Mathf.PI);
                float wave = Mathf.Sin(curveU * sr.waveFreq * Mathf.PI - t * 1.8f + sr.phase) * sr.waveAmp * waveEnv;
                p.y += wave;
                p.x += Mathf.Cos(curveU * sr.waveFreq * Mathf.PI * 0.8f - t * 1.4f + sr.phase) * (sr.waveAmp * 0.65f) * waveEnv;
                return p;
            });
        }

        _ribbonMesh.vertices = _ribbonVerts;
        _ribbonMesh.colors32 = _ribbonColors;
    }

    private void WriteRibbonGeometry(
        int ribbonIndex,
        Vector3 camPos,
        float width,
        Color color,
        float alpha,
        Func<float, Vector3> samplePos)
    {
        int vertsPerRibbon = (RibbonSegments + 1) * 2;
        int vBase = ribbonIndex * vertsPerRibbon;

        if (alpha <= 0.002f)
        {
            Color32 zeroCol = new Color32(0, 0, 0, 0);
            for (int s = 0; s <= RibbonSegments; s++)
            {
                int vi = vBase + s * 2;
                _ribbonVerts[vi] = Vector3.zero;
                _ribbonVerts[vi + 1] = Vector3.zero;
                _ribbonColors[vi] = zeroCol;
                _ribbonColors[vi + 1] = zeroCol;
            }
            return;
        }

        Color c = color;
        c.a = Mathf.Clamp01(alpha);
        Color32 c32 = c;

        Vector3 prevPos = samplePos(0f);
        for (int s = 0; s <= RibbonSegments; s++)
        {
            float u = (float)s / RibbonSegments;
            Vector3 currPos = s == 0 ? prevPos : samplePos(u);
            Vector3 nextPos = s < RibbonSegments ? samplePos((float)(s + 1) / RibbonSegments) : currPos;

            Vector3 tangent = (s == 0 ? (nextPos - currPos) : (s == RibbonSegments ? (currPos - prevPos) : (nextPos - prevPos)));
            if (tangent.sqrMagnitude < 1e-6f) tangent = Vector3.forward;
            tangent.Normalize();

            Vector3 toCam = (camPos - currPos);
            if (toCam.sqrMagnitude < 1e-6f) toCam = Vector3.up;
            Vector3 side = Vector3.Cross(tangent, toCam).normalized;

            // 양 끝단이 가늘어지는 유려한 실크 폭
            float taper = Mathf.Sin(u * Mathf.PI);
            float halfW = width * 0.5f * Mathf.Lerp(0.18f, 1.0f, taper);

            int vi = vBase + s * 2;
            _ribbonVerts[vi] = currPos - side * halfW;
            _ribbonVerts[vi + 1] = currPos + side * halfW;
            _ribbonColors[vi] = c32;
            _ribbonColors[vi + 1] = c32;

            prevPos = currPos;
        }
    }

    private static Vector3 EvalQuadraticBezier(Vector3 a, Vector3 b, Vector3 c, float t)
    {
        float it = 1f - t;
        return (it * it) * a + (2f * it * t) * b + (t * t) * c;
    }

    private static Vector3 EvalCubicBezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
    {
        float it = 1f - t;
        float it2 = it * it;
        float t2 = t * t;
        return (it2 * it) * a + (3f * it2 * t) * b + (3f * it * t2) * c + (t2 * t) * d;
    }

    private static float SmoothStep01(float edge0, float edge1, float x)
    {
        if (edge1 <= edge0) return x >= edge1 ? 1f : 0f;
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }
}
