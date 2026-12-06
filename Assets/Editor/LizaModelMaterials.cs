using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

internal static class LizaModelMaterials
{
    private const string Source = "Assets/LizaModels";
    private const string Destination = Source + "/Materials";

    [Serializable]
    private sealed class ModelMaterial
    {
        public string name, sourceName, texture;
        public float r, g, b, metallic, roughness, emissionR, emissionG, emissionB, emissionPower;
    }

    [Serializable]
    private sealed class Catalog
    {
        public ModelMaterial[] materials;
    }

    [MenuItem("EmitTheBreak/3. Apply URP materials to Liza models")]
    internal static void Apply()
    {
        AssetDatabase.Refresh();
        if (!AssetDatabase.IsValidFolder(Destination))
            AssetDatabase.CreateFolder(Source, "Materials");

        var catalog = JsonUtility.FromJson<Catalog>(File.ReadAllText(Source + "/Materials.json"));
        foreach (var definition in catalog.materials)
            CreateMaterial(definition);

        foreach (string fbx in Directory.GetFiles(Source, "*.fbx"))
        {
            string path = fbx.Replace('\\', '/');
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            if (!importer)
                throw new InvalidOperationException($"FBX не импортирован: {path}");

            string model = Path.GetFileNameWithoutExtension(path);
            string prefix = model.StartsWith("Room", StringComparison.Ordinal) ? "Rooms_" :
                model.EndsWith("Barrier", StringComparison.Ordinal) ? "Barrier_" : model + "_";
            var remaps = importer.GetExternalObjectMap();
            bool changed = importer.importCameras || importer.importLights || importer.importAnimation;
            foreach (var definition in catalog.materials)
            {
                if (!definition.name.StartsWith(prefix, StringComparison.Ordinal))
                    continue;
                var material = AssetDatabase.LoadAssetAtPath<Material>(Destination + "/" + definition.name + ".mat");
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), definition.name);
                if (!remaps.TryGetValue(id,out var current) || current != material)
                {
                    importer.AddRemap(id, material);
                    changed = true;
                }
            }

            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            if (changed)
                importer.SaveAndReimport();
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"Материалы URP назначены для {Directory.GetFiles(Source, "*.fbx").Length} моделей и комнат.");
    }

    private static void CreateMaterial(ModelMaterial definition)
    {
        string path = Destination + "/" + definition.name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material)
        {
            if (definition.name.StartsWith("Gas_light_blue_", StringComparison.Ordinal) &&
                material.GetFloat("_Surface") != 1f)
            {
                var gasColor = new Color(.19f,.60f,.89f,.16f);
                material.SetColor("_BaseColor",gasColor);
                material.SetColor("_EmissionColor",gasColor * .12f);
                MakeTransparent(material);
                EditorUtility.SetDirty(material);
            }
            return;
        }

        material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = definition.name };
        Color color = new Color(definition.r, definition.g, definition.b);
        bool liquid = definition.name.StartsWith("Dosimeter_green_", StringComparison.Ordinal);
        if (liquid)
            color = Color.white;

        if (!string.IsNullOrEmpty(definition.texture))
        {
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(definition.texture));
            color = Color.white;
        }

        if (definition.sourceName == "glass" || definition.name.StartsWith("Gas_light_blue_", StringComparison.Ordinal))
        {
            color = definition.name.StartsWith("Gas_", StringComparison.Ordinal)
                ? new Color(0.20f, 0.68f, 0.95f, 0.13f)
                : new Color(0.61f, 0.82f, 0.95f, 0.18f);
            MakeTransparent(material);
        }

        material.SetColor("_BaseColor", color);
        material.SetFloat("_Metallic", definition.metallic);
        material.SetFloat("_Smoothness", 1f - definition.roughness);
        if (!liquid && definition.emissionPower > 0.01f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", new Color(
                definition.emissionR, definition.emissionG, definition.emissionB) * Mathf.Min(2.5f, definition.emissionPower));
        }

        AssetDatabase.CreateAsset(material, path);
    }

    internal static void MakeTransparent(Material material)
    {
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetShaderPassEnabled("ShadowCaster", false);
        material.renderQueue = (int)RenderQueue.Transparent;
    }
}
