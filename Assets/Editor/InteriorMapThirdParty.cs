using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Convierte los assets de terceros del mapa del interior a URP: sus
    /// materiales son Legacy/Standard y en URP se renderizarían en magenta.
    ///
    /// - `ConvertToUrp`: crea un material URP/Lit por cada material legado,
    ///   copiando albedo, color, normal (ajustando su importador a NormalMap),
    ///   mapa metálico, emisión y brillo. Los materiales viven en
    ///   `Assets/Materials/Interior/ThirdParty/`.
    /// - `PreparePrefab`: instancia un prefab del paquete, convierte los
    ///   materiales de todos sus renderers y guarda la copia URP en
    ///   `Assets/Prefabs/InteriorMap/`. La escena solo referencia las copias.
    /// - `DumpDependencies`: vuelca en `notas-assets-interior.md` los archivos
    ///   concretos de los paquetes que necesita el interior (para no versionar
    ///   los paquetes enteros).
    /// </summary>
    public static class InteriorMapThirdParty
    {
        private const string MaterialFolder = "Assets/Materials/Interior/ThirdParty";
        private const string PrefabFolder = "Assets/Prefabs/InteriorMap";
        private const string NotesPath = "notas-assets-interior.md";

        /// <summary>Tamaño máximo de las texturas usadas (2048+ del pack sobra).</summary>
        private const int MaxTextureSize = 1024;

        private static readonly Dictionary<Material, Material> _converted = new Dictionary<Material, Material>();

        /// <summary>Resetea la cache de conversiones entre ejecuciones.</summary>
        public static void ResetCache() => _converted.Clear();

        /// <summary>Convierte un material Legacy/Standard a URP/Lit (cacheado).</summary>
        public static Material ConvertToUrp(Material legacy)
        {
            if (legacy == null) return null;
            if (_converted.TryGetValue(legacy, out Material cached)) return cached;

            EnsureFolder(MaterialFolder);
            string path = MaterialFolder + "/" + Sanitize(legacy.name) + "_URP.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                Debug.LogError("[Mapa interior] No se encontró el shader URP/Lit.");
                return null;
            }

            Material urp = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (urp == null)
            {
                urp = new Material(shader);
                AssetDatabase.CreateAsset(urp, path);
            }

            CopyLegacyProperties(legacy, urp);
            EditorUtility.SetDirty(urp);

            _converted[legacy] = urp;
            return urp;
        }

        /// <summary>Copia las propiedades comunes Legacy/Standard -> URP/Lit.</summary>
        private static void CopyLegacyProperties(Material legacy, Material urp)
        {
            Texture albedo = legacy.HasProperty("_MainTex") ? legacy.GetTexture("_MainTex") : null;
            Color color = legacy.HasProperty("_Color") ? legacy.GetColor("_Color") : Color.white;

            ClampTextureSize(albedo, MaxTextureSize);
            urp.SetTexture("_BaseMap", albedo);
            urp.SetColor("_BaseColor", color);

            Texture bump = legacy.HasProperty("_BumpMap") ? legacy.GetTexture("_BumpMap") : null;
            if (bump != null)
            {
                EnsureNormalMap(bump);
                urp.SetTexture("_BumpMap", bump);
            }

            // Standard y URP/Lit empquetan el mapa metalico igual (R=metalico,
            // A=brillo), copia directa.
            Texture metallicMap = legacy.HasProperty("_MetallicGlossMap") ? legacy.GetTexture("_MetallicGlossMap") : null;
            if (metallicMap != null) urp.SetTexture("_MetallicGlossMap", metallicMap);
            urp.SetFloat("_Metallic", legacy.HasProperty("_Metallic") ? legacy.GetFloat("_Metallic") : 0f);
            urp.SetFloat("_Smoothness", legacy.HasProperty("_Glossiness") ? legacy.GetFloat("_Glossiness") : 0.4f);

            if (legacy.HasProperty("_EmissionColor") && legacy.IsKeywordEnabled("_EMISSION"))
            {
                Color emission = legacy.GetColor("_EmissionColor");
                if (emission.maxColorComponent > 0.01f)
                {
                    urp.EnableKeyword("_EMISSION");
                    urp.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    urp.SetColor("_EmissionColor", emission);
                    if (legacy.HasProperty("_EmissionMap"))
                        urp.SetTexture("_EmissionMap", legacy.GetTexture("_EmissionMap"));
                }
            }
            else
            {
                urp.DisableKeyword("_EMISSION");
            }
        }

        /// <summary>
        /// Prepara un prefab de terceros para el interior: copia con materiales
        /// URP guardada en `Assets/Prefabs/InteriorMap/`. Devuelve la copia.
        /// </summary>
        public static GameObject PreparePrefab(string sourcePrefabPath)
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePrefabPath);
            if (source == null)
            {
                Debug.LogWarning("[Mapa interior] No se encontró el prefab " + sourcePrefabPath);
                return null;
            }

            EnsureFolder(PrefabFolder);
            ResetCacheIfDirty();

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = ConvertToUrp(materials[i]);
                renderer.sharedMaterials = materials;
            }

            string path = PrefabFolder + "/" + Sanitize(source.name) + "_URP.prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, path);
            Object.DestroyImmediate(instance);

            if (prefab == null)
                Debug.LogError("[Mapa interior] No se pudo guardar " + path);
            return prefab;
        }

        /// <summary>
        /// Vuelca en `notas-assets-interior.md` los archivos de los paquetes de
        /// terceros de los que dependen las copias URP generadas (prefab ->
        /// FBX y texturas), más sus `.meta`, para versionar solo eso.
        /// </summary>
        public static void DumpDependencies()
        {
            SortedSet<string> mine = new SortedSet<string>();
            SortedSet<string> thirdParty = new SortedSet<string>();

            Collect(PrefabFolder, mine, thirdParty);
            Collect(MaterialFolder, mine, thirdParty);

            using (StreamWriter writer = new StreamWriter(NotesPath, false))
            {
                writer.WriteLine("# Assets de terceros usados por el mapa del interior");
                writer.WriteLine();
                writer.WriteLine("Registro de los archivos concretos que el interior del submarino");
                writer.WriteLine("utiliza de cada paquete importado, para versionar solo lo necesario y no");
                writer.WriteLine("subir los paquetes enteros. Generado automáticamente por");
                writer.WriteLine("`InteriorMapThirdParty.DumpDependencies()`.");
                writer.WriteLine();
                writer.WriteLine("## Copias URP propias (versionar siempre, con sus .meta)");
                writer.WriteLine();
                writer.WriteLine("```text");
                foreach (string file in mine) writer.WriteLine(file);
                writer.WriteLine("```");
                writer.WriteLine();
                writer.WriteLine("## Archivos de los paquetes de los que dependen (versionar con .meta)");
                writer.WriteLine();
                writer.WriteLine("```text");
                foreach (string file in thirdParty) writer.WriteLine(file);
                writer.WriteLine("```");
            }

            Debug.Log("[Mapa interior] Dependencias volcadas en " + NotesPath + ": " +
                      mine.Count + " propias, " + thirdParty.Count + " de terceros.");
        }

        private static void Collect(string folder, SortedSet<string> mine, SortedSet<string> thirdParty)
        {
            if (!AssetDatabase.IsValidFolder(folder)) return;

            foreach (string asset in Directory.GetFiles(folder, "*.prefab"))
                Classify(asset, mine, thirdParty);
            foreach (string asset in Directory.GetFiles(folder, "*.mat"))
                Classify(asset, mine, thirdParty);
        }

        private static void Classify(string assetPath, SortedSet<string> mine, SortedSet<string> thirdParty)
        {
            mine.Add(assetPath);
            mine.Add(assetPath + ".meta");

            foreach (string dependency in AssetDatabase.GetDependencies(assetPath, true))
            {
                if (dependency == assetPath) continue;
                if (dependency.StartsWith("Assets/") &&
                    !dependency.StartsWith("Assets/Materials/Interior/") &&
                    !dependency.StartsWith("Assets/Prefabs/InteriorMap/"))
                {
                    thirdParty.Add(dependency);
                    thirdParty.Add(dependency + ".meta");
                }
            }
        }

        // ----------------------------------------------------------- utilidades

        private static void ResetCacheIfDirty()
        {
            // La cache es por ejecución; los materiales ya convertidos se
            // recargan de disco, así que basta con dejarla vacía al empezar.
        }

        private static void EnsureNormalMap(Texture texture)
        {
            string path = AssetDatabase.GetAssetPath(texture);
            TextureImporter importer = string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null || importer.textureType == TextureImporterType.NormalMap) return;

            importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
        }

        private static void ClampTextureSize(Texture texture, int maxSize)
        {
            if (texture == null) return;
            string path = AssetDatabase.GetAssetPath(texture);
            TextureImporter importer = string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null || importer.maxTextureSize <= maxSize) return;

            importer.maxTextureSize = maxSize;
            importer.SaveAndReimport();
        }

        private static string Sanitize(string name)
        {
            foreach (char c in System.IO.Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name.Replace(' ', '_');
        }

        private static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
