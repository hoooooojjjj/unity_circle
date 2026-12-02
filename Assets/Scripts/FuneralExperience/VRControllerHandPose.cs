using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Meta Quest 컨트롤러(LeftControllerAnchor / RightControllerAnchor) 위에
/// 컨트롤러 모델 대신 3D 손(OculusHand_L / OculusHand_R)을 표시하고,
/// 그립/트리거 아날로그 입력(OVRInput + OpenXR)에 맞춰 손가락을 자연스럽게 오므립니다.
/// </summary>
public class VRControllerHandPose : MonoBehaviour
{
    public bool isLeftHand;
    [Range(0f, 0.35f)] public float idleCurl = 0.14f;
    public float maxFingerCurlDegrees = 68f;
    public float maxThumbCurlDegrees = 38f;
    public float smoothSpeed = 14f;

    private struct BoneEntry
    {
        public Transform bone;
        public Quaternion restLocalRot;
        public int group; // 0=thumb, 1=index, 2=middle/ring/pinky
        public float curlWeight;
    }

    private readonly List<BoneEntry> _bones = new List<BoneEntry>();
    private Renderer[] _renderers;
    private float _currentIndex;
    private float _currentGrip;
    private float _currentThumb;

    private void Awake()
    {
        _renderers = GetComponentsInChildren<Renderer>(true);
        CacheFingerBones();
    }

    private void CacheFingerBones()
    {
        _bones.Clear();
        Transform[] all = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            string n = t.name.ToLowerInvariant();
            int group = -1;
            float weight = 1f;

            if (n.Contains("thumb1") || n.Contains("thumb2") || n.Contains("thumb3"))
            {
                group = 0;
                weight = n.Contains("thumb1") ? 0.55f : (n.Contains("thumb2") ? 0.85f : 1.0f);
            }
            else if (n.Contains("index1") || n.Contains("index2") || n.Contains("index3"))
            {
                group = 1;
                weight = n.Contains("index1") ? 0.85f : (n.Contains("index2") ? 1.05f : 0.9f);
            }
            else if (n.Contains("middle1") || n.Contains("middle2") || n.Contains("middle3")
                  || n.Contains("ring1") || n.Contains("ring2") || n.Contains("ring3")
                  || n.Contains("pinky1") || n.Contains("pinky2") || n.Contains("pinky3"))
            {
                group = 2;
                weight = n.EndsWith("1") ? 0.85f : (n.EndsWith("2") ? 1.05f : 0.9f);
            }

            if (group >= 0)
            {
                _bones.Add(new BoneEntry
                {
                    bone = t,
                    restLocalRot = t.localRotation,
                    group = group,
                    curlWeight = weight
                });
            }
        }
    }

    private void LateUpdate()
    {
#if UNITY_EDITOR
        bool showHand = OVRManager.isHmdPresent || XRSettings.isDeviceActive;
        if (_renderers != null)
        {
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null && _renderers[i].enabled != showHand)
                {
                    _renderers[i].enabled = showHand;
                }
            }
        }
        if (!showHand) return;
#endif
        ReadControllerAnalog(out float grip, out float trigger);

        float targetIndex = Mathf.Lerp(idleCurl, 1f, Mathf.Max(trigger, grip * 0.85f));
        float targetGrip = Mathf.Lerp(idleCurl, 1f, Mathf.Max(grip, trigger * 0.55f));
        float targetThumb = Mathf.Lerp(idleCurl * 0.8f, 1f, Mathf.Max(grip, trigger) * 0.8f);

        float k = 1f - Mathf.Exp(-smoothSpeed * Time.deltaTime);
        _currentIndex = Mathf.Lerp(_currentIndex, targetIndex, k);
        _currentGrip = Mathf.Lerp(_currentGrip, targetGrip, k);
        _currentThumb = Mathf.Lerp(_currentThumb, targetThumb, k);

        for (int i = 0; i < _bones.Count; i++)
        {
            BoneEntry e = _bones[i];
            if (e.bone == null) continue;

            if (e.group == 0)
            {
                float deg = -_currentThumb * maxThumbCurlDegrees * e.curlWeight;
                e.bone.localRotation = e.restLocalRot * Quaternion.Euler(0f, deg * 0.45f, deg);
            }
            else if (e.group == 1)
            {
                float deg = -_currentIndex * maxFingerCurlDegrees * e.curlWeight;
                e.bone.localRotation = e.restLocalRot * Quaternion.Euler(0f, 0f, deg);
            }
            else
            {
                float deg = -_currentGrip * maxFingerCurlDegrees * e.curlWeight;
                e.bone.localRotation = e.restLocalRot * Quaternion.Euler(0f, 0f, deg);
            }
        }
    }

    private void ReadControllerAnalog(out float grip, out float trigger)
    {
        grip = 0f;
        trigger = 0f;

        if (isLeftHand)
        {
            grip = Mathf.Max(grip, OVRInput.Get(OVRInput.RawAxis1D.LHandTrigger));
            trigger = Mathf.Max(trigger, OVRInput.Get(OVRInput.RawAxis1D.LIndexTrigger));
        }
        else
        {
            grip = Mathf.Max(grip, OVRInput.Get(OVRInput.RawAxis1D.RHandTrigger));
            trigger = Mathf.Max(trigger, OVRInput.Get(OVRInput.RawAxis1D.RIndexTrigger));
        }

        InputDevice dev = InputDevices.GetDeviceAtXRNode(isLeftHand ? XRNode.LeftHand : XRNode.RightHand);
        if (dev.isValid)
        {
            if (dev.TryGetFeatureValue(CommonUsages.grip, out float g)) grip = Mathf.Max(grip, g);
            if (dev.TryGetFeatureValue(CommonUsages.trigger, out float tr)) trigger = Mathf.Max(trigger, tr);
        }

        grip = Mathf.Clamp01(grip);
        trigger = Mathf.Clamp01(trigger);
    }
}
