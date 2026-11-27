using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// TEST ONLY (CharacterFit_PlayerTest). Hides the helmet and the plume of the local knight for the first-person
// camera only. At run time it builds a copy of the knight mesh without the triangles skinned mainly to the Head
// bone (helmet, visor, plume, eyes) and a second SkinnedMeshRenderer that shares the original bones. While the
// first-person camera renders: the full body only casts its shadow (ShadowsOnly) and the headless copy is drawn.
// While any other camera renders (spectators, Scene view): the full body is drawn as usual and the copy is hidden.
// Nothing is saved: the mesh copy and the extra renderer exist only in Play Mode. Arms, hands and the held bazooka
// are untouched (the bazooka is a separate object).
public class FirstPersonHeadHider : MonoBehaviour
{
    [Tooltip("Knight renderer (full body).")] public SkinnedMeshRenderer body;
    [Tooltip("First-person camera (PlayerCamera).")] public Camera firstPersonCamera;
    [Tooltip("A triangle is removed when one of its vertices is skinned mainly to the Head bone or its children.")]
    public bool removeIfAnyVertex = true;
    [Tooltip("Also remove the neck and collar (vertices skinned mainly to the Neck bone and its children), so no cut edge or scarf comes close to the camera.")]
    public bool includeNeck = true;

    SkinnedMeshRenderer fpBody; Mesh fpMesh; ShadowCastingMode bodyShadows;
    public SkinnedMeshRenderer FirstPersonBody => fpBody;
    public int RemovedTriangles { get; private set; }
    public int KeptTriangles { get; private set; }

    void Awake()
    {
        if (body == null || firstPersonCamera == null) { Debug.LogWarning("[FirstPersonHeadHider] Missing body or camera.", this); enabled = false; return; }
        var anim = body.GetComponentInParent<Animator>();
        var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
        var neck = anim != null ? anim.GetBoneTransform(HumanBodyBones.Neck) : null;
        var cut = includeNeck && neck != null ? neck : head;
        if (head == null) { Debug.LogWarning("[FirstPersonHeadHider] No humanoid Head bone.", this); enabled = false; return; }

        var src = body.sharedMesh; var bones = body.bones;
        var headBone = new bool[bones.Length]; for (int i = 0; i < bones.Length; i++) headBone[i] = bones[i] != null && (bones[i] == cut || bones[i].IsChildOf(cut));
        var bpv = src.GetBonesPerVertex(); var bw = src.GetAllBoneWeights(); var isHead = new bool[src.vertexCount]; int k = 0;
        for (int v = 0; v < bpv.Length; v++)
        {
            int bi = -1; float best = 0f; for (int j = 0; j < bpv[v]; j++) if (bw[k + j].weight > best) { best = bw[k + j].weight; bi = bw[k + j].boneIndex; }
            k += bpv[v]; isHead[v] = bi >= 0 && headBone[bi];
        }
        fpMesh = Instantiate(src); fpMesh.name = src.name + " (sin cabeza, runtime)"; fpMesh.hideFlags = HideFlags.DontSave;
        for (int s = 0; s < src.subMeshCount; s++)
        {
            var tris = src.GetTriangles(s); var keep = new List<int>(tris.Length);
            for (int t = 0; t < tris.Length; t += 3)
            {
                bool a = isHead[tris[t]], b = isHead[tris[t + 1]], c = isHead[tris[t + 2]];
                bool remove = removeIfAnyVertex ? (a || b || c) : (a && b && c);
                if (remove) RemovedTriangles++; else { keep.Add(tris[t]); keep.Add(tris[t + 1]); keep.Add(tris[t + 2]); KeptTriangles++; }
            }
            fpMesh.SetTriangles(keep, s, false);
        }

        var go = new GameObject(body.name + " (primera persona, runtime)") { layer = body.gameObject.layer, hideFlags = HideFlags.DontSave };
        go.transform.SetParent(body.transform.parent, false);
        go.transform.SetLocalPositionAndRotation(body.transform.localPosition, body.transform.localRotation); go.transform.localScale = body.transform.localScale;
        fpBody = go.AddComponent<SkinnedMeshRenderer>();
        fpBody.sharedMesh = fpMesh; fpBody.bones = bones; fpBody.rootBone = body.rootBone; fpBody.sharedMaterials = body.sharedMaterials;
        fpBody.localBounds = body.localBounds; fpBody.updateWhenOffscreen = body.updateWhenOffscreen; fpBody.quality = body.quality;
        fpBody.shadowCastingMode = ShadowCastingMode.Off;          // the full body casts the shadow in every camera
        fpBody.forceRenderingOff = true;
        bodyShadows = body.shadowCastingMode;
    }

    void OnEnable() => RenderPipelineManager.beginCameraRendering += OnBeginCamera;

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        if (body != null) body.shadowCastingMode = bodyShadows;
        if (fpBody != null) fpBody.forceRenderingOff = true;
    }

    void OnDestroy()
    {
        if (fpBody != null) Destroy(fpBody.gameObject);
        if (fpMesh != null) Destroy(fpMesh);
    }

    void OnBeginCamera(ScriptableRenderContext context, Camera cam)
    {
        if (body == null || fpBody == null) return;
        bool fp = cam == firstPersonCamera;
        body.shadowCastingMode = fp ? ShadowCastingMode.ShadowsOnly : bodyShadows;
        fpBody.forceRenderingOff = !fp;
    }
}
