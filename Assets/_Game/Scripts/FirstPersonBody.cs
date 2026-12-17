using UnityEngine;
using UnityEngine.Rendering;

// The full player keeps its rig, shadows and third-person appearance. Only the
// walking camera draws a subset of the skin on the very same animated bones.
internal sealed class FirstPersonBody
{
    private readonly SkinnedMeshRenderer skin, shirt, limbs;
    private readonly Mesh viewMesh;
    private ShadowCastingMode skinMode, shirtMode;
    private bool showing;

    internal FirstPersonBody(Transform player)
    {
        if (!player) return;
        foreach (var renderer in player.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (renderer.name == "playerMesh") skin = renderer;
            if (renderer.name == "tank_top_01Mesh") shirt = renderer;
        }
        if (!skin || !skin.sharedMesh) return;

        Mesh source = skin.sharedMesh;
        if (!source.isReadable)
        {
            Debug.LogWarning("Для вида от первого лица включите Read/Write в Player.fbx.", skin);
            return;
        }

        Transform[] bones = skin.bones;
        viewMesh = MakeLimbMesh(source, bones);
        if (!viewMesh) return;

        var obj = new GameObject("First person limbs");
        obj.layer = skin.gameObject.layer;
        obj.transform.SetParent(skin.transform, false);
        limbs = obj.AddComponent<SkinnedMeshRenderer>();
        limbs.forceRenderingOff = true;
        limbs.sharedMesh = viewMesh;
        limbs.bones = bones;
        limbs.rootBone = skin.rootBone;
        limbs.localBounds = skin.localBounds;
        limbs.updateWhenOffscreen = true;
        limbs.quality = skin.quality;
        limbs.sharedMaterials = skin.sharedMaterials;
        limbs.renderingLayerMask = skin.renderingLayerMask;
        limbs.probeAnchor = skin.probeAnchor;
        limbs.shadowCastingMode = ShadowCastingMode.Off;
    }

    private static Mesh MakeLimbMesh(Mesh source, Transform[] bones)
    {
        // Classify once in bind space. Walk up the hierarchy to include fingers,
        // toes and twist bones without depending on FBX vertex or bone indices.
        var limb = new bool[bones.Length];
        for (int i = 0; i < bones.Length; ++i)
        {
            for (Transform bone = bones[i]; bone; bone = bone.parent)
            {
                string name = bone.name;
                if (name == "DEF-upper_arm.L" || name == "DEF-upper_arm.R" ||
                    name == "DEF-thigh.L" || name == "DEF-thigh.R")
                {
                    limb[i] = true;
                    break;
                }
            }
        }

        var weights = source.boneWeights;
        if (bones.Length == 0 || weights.Length != source.vertexCount) return null;
        var keep = new bool[weights.Length];
        for (int i = 0; i < weights.Length; ++i)
        {
            BoneWeight w = weights[i];
            float influence = (w.weight0 > 0f && limb[w.boneIndex0] ? w.weight0 : 0f)
                            + (w.weight1 > 0f && limb[w.boneIndex1] ? w.weight1 : 0f)
                            + (w.weight2 > 0f && limb[w.boneIndex2] ? w.weight2 : 0f)
                            + (w.weight3 > 0f && limb[w.boneIndex3] ? w.weight3 : 0f);
            keep[i] = influence >= .5f;
        }

        Mesh copy = Object.Instantiate(source);
        copy.name = "First person limbs";
        int retained = 0;
        for (int sub = 0; sub < source.subMeshCount; ++sub)
        {
            int[] indices = source.GetTriangles(sub);
            int count = 0;
            for (int i = 0; i < indices.Length; i += 3)
            {
                if (!keep[indices[i]] || !keep[indices[i + 1]] || !keep[indices[i + 2]]) continue;
                indices[count++] = indices[i];
                indices[count++] = indices[i + 1];
                indices[count++] = indices[i + 2];
            }
            copy.SetTriangles(indices, 0, count, sub, false);
            retained += count;
        }
        if (retained == 0)
        {
            Object.Destroy(copy);
            return null;
        }
        copy.UploadMeshData(true);
        return copy;
    }

    internal void Show()
    {
        if (showing || !limbs || !skin || !skin.enabled || !skin.gameObject.activeInHierarchy) return;
        showing = true;
        skinMode = skin.shadowCastingMode;
        skin.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        if (shirt)
        {
            shirtMode = shirt.shadowCastingMode;
            shirt.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }
        limbs.forceRenderingOff = false;
    }

    internal void Restore()
    {
        if (!showing) return;
        showing = false;
        if (limbs) limbs.forceRenderingOff = true;
        if (skin) skin.shadowCastingMode = skinMode;
        if (shirt) shirt.shadowCastingMode = shirtMode;
    }

    internal void Dispose()
    {
        Restore();
        if (limbs) Object.Destroy(limbs.gameObject);
        if (viewMesh) Object.Destroy(viewMesh);
    }
}
