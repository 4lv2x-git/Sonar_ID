using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Catálogo visual de los assets de terceros candidatos para el interior
    /// (paso 2): monta en una escena temporal las 11 texturas del Basic Metal
    /// Texture Pack como placas numeradas por posición y, uno a uno, los
    /// prefabs ya convertidos a URP (`InteriorMapThirdParty`), cada uno con un
    /// cubo de referencia de 1 m al lado y encuadre automático a su tamaño.
    ///
    /// Salidas en `Captures/interior_assets/`:
    /// - `catalogo_texturas.png`: placas metal01..metal11 de izquierda a
    ///   derecha; bajo cada una, tantos cubos amarillos como número.
    /// - `prop_NN_<nombre>.png`: una captura por prop, autoencuadrada.
    /// </summary>
    public static class InteriorMapCatalog
    {
        private const string OutputFolder = "Captures/interior_assets";
        private const int Width = 1600;
        private const int Height = 900;

        private const string MetalMatPrefix = "Assets/Basic Metal Texture Pack/Materials/metal";
        private const string MetalMatSuffix = "_diffuse.mat";

        private static readonly (string path, string shortName)[] PropPrefabs =
        {
            ("Assets/AdventureForge/PreFab/Industrial Cabinets and Shelves/MetalCabinet01/RustedRed/512/MetalCabinetDDWalledFull04 1.prefab", "armario_rojo"),
            ("Assets/AdventureForge/PreFab/Industrial Cabinets and Shelves/MetalCabinet01/RustedRed/512/MetalCabinetOpen02.prefab", "estanteria_roja"),
            ("Assets/Locker_HQ/Prefabs/locker_rusty_a.prefab", "taquilla_a"),
            ("Assets/Locker_HQ/Prefabs/locker_rusty_b.prefab", "taquilla_b"),
            ("Assets/Locker_HQ/Prefabs/locker_rusty_c.prefab", "taquilla_c"),
            ("Assets/Garbage Heap/Prefab/Mus_1.prefab", "chatarra_1"),
            ("Assets/Garbage Heap/Prefab/Mus_2.prefab", "chatarra_2"),
            ("Assets/Garbage Heap/Prefab/Mus_3.prefab", "chatarra_3"),
            ("Assets/Garbage Heap/Prefab/Mus_4.prefab", "chatarra_4"),
            ("Assets/Shipping Container Environment/Prefabs/Props/light_1.prefab", "lampara_1"),
            ("Assets/Shipping Container Environment/Prefabs/Props/light_2.prefab", "lampara_2"),
            ("Assets/Shipping Container Environment/Prefabs/Structures/shelf_1.prefab", "estanteria_almacen"),
            ("Assets/Shipping Container Environment/Prefabs/Structures/panel_metal_1.prefab", "panel_metal"),
            ("Assets/Shipping Container Environment/Prefabs/Structures/panel_walkway_1.prefab", "pasarela"),
            ("Assets/Shipping Container Environment/Prefabs/Props/pallet_1.prefab", "pale")
        };

        [MenuItem("SonarCrew/Mapa interior (persona A)/5. Catálogo de assets (capturas)", false, 28)]
        public static void CaptureCatalog()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Mapa interior] Sal del modo Play antes de montar el catálogo.");
                return;
            }

            Scene previousScene = SceneManager.GetActiveScene();
            bool additively = !string.IsNullOrEmpty(previousScene.path);
            if (!additively && !Application.isBatchMode)
            {
                Debug.LogWarning("[Mapa interior] La escena abierta no está guardada; abre una guardada primero.");
                return;
            }

            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                additively ? NewSceneMode.Additive : NewSceneMode.Single);
            SceneManager.SetActiveScene(scene);

            AmbientMode ambientWas = RenderSettings.ambientMode;
            Color ambientColorWas = RenderSettings.ambientLight;

            try
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.45f, 0.45f, 0.47f);
                Directory.CreateDirectory(OutputFolder);
                foreach (string file in Directory.GetFiles(OutputFolder, "*.png"))
                    File.Delete(file);

                BuildTextureRow();
                CaptureTextureRow();

                foreach ((string path, string shortName) in PropPrefabs)
                    CaptureProp(path, shortName);

                Debug.Log("[Mapa interior] Catálogo capturado en " + OutputFolder + ".");
            }
            finally
            {
                RenderSettings.ambientMode = ambientWas;
                RenderSettings.ambientLight = ambientColorWas;

                if (additively)
                {
                    EditorSceneManager.CloseScene(scene, true);
                    if (previousScene.IsValid())
                        SceneManager.SetActiveScene(previousScene);
                }
            }
        }

        /// <summary>Entrada por lotes: convertir prefabs + catálogo + capturas.</summary>
        public static void RunBatch()
        {
            InteriorMapThirdParty.ResetCache();
            foreach ((string path, string _) in PropPrefabs)
                InteriorMapThirdParty.PreparePrefab(path);
            AssetDatabase.SaveAssets();

            CaptureCatalog();
            InteriorMapThirdParty.DumpDependencies();
            Debug.Log("[Mapa interior] Lote de catálogo completo.");
        }

        // ------------------------------------------------------------ texturas

        private static void BuildTextureRow()
        {
            for (int i = 0; i < 11; i++)
            {
                Material legacy = AssetDatabase.LoadAssetAtPath<Material>(
                    MetalMatPrefix + (i + 1).ToString("00") + MetalMatSuffix);
                Material urp = InteriorMapThirdParty.ConvertToUrp(legacy);
                if (urp == null) continue;

                // Placa = cubo fino: el Quad de Unity mira a -Z y desde la
                // cámara (en +Z) se cullea (ronda anterior: placas invisibles).
                GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                quad.name = "PlacaMetal" + (i + 1).ToString("00");
                quad.transform.position = new Vector3(i * 3.4f, 2.2f, 0f);
                quad.transform.rotation = Quaternion.identity;
                quad.transform.localScale = new Vector3(3f, 3f, 0.05f);
                quad.GetComponent<Renderer>().sharedMaterial = urp;

                // Marcador de orden delante de la placa (hacia la cámara):
                // tantos cubos amarillos como número de textura.
                for (int m = 0; m <= i; m++)
                {
                    GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    marker.name = "Marca";
                    marker.transform.position = new Vector3(
                        i * 3.4f - 1.2f + m * 0.3f, 0.35f, 1.2f);
                    marker.transform.localScale = new Vector3(0.18f, 0.7f, 0.18f);
                    marker.GetComponent<Renderer>().sharedMaterial = MarkerMaterial;
                }
            }
        }

        private static void CaptureTextureRow()
        {
            Shader.WarmupAllShaders();

            // Solo luz direccional suave: con el puntual + 1,4 de sol las
            // placas de la mitad A quedaban lavadas e indistinguibles.
            GameObject sunObject = new GameObject("LuzFrontalCatalogo");
            Light sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 0.7f;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.shadows = LightShadows.None;
            sunObject.transform.position = new Vector3(8f, 20f, 12f);
            sunObject.transform.rotation = Quaternion.Euler(60f, 150f, 0f);

            // Dos capturas cercanas (5-6 placas cada una) para leer el grano.
            CaptureTextureHalf(8.5f, "catalogo_texturas_A");
            CaptureTextureHalf(25.5f, "catalogo_texturas_B");
            Object.DestroyImmediate(sunObject);
        }

        private static void CaptureTextureHalf(float centerX, string name)
        {
            GameObject cameraObject = new GameObject("CatalogCam_" + name);
            Camera camera = cameraObject.AddComponent<Camera>();
            cameraObject.transform.position = new Vector3(centerX, 2.2f, 10.5f);
            cameraObject.transform.LookAt(new Vector3(centerX, 2.1f, 0f));
            camera.fieldOfView = 60f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 100f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.02f, 0.03f, 0.05f, 1f);

            WriteShot(camera, OutputFolder + "/" + name + ".png");
            Object.DestroyImmediate(cameraObject);
        }

        // ---------------------------------------------------------------- props

        private static void CaptureProp(string sourcePath, string shortName)
        {
            GameObject prefab = InteriorMapThirdParty.PreparePrefab(sourcePath);
            if (prefab == null)
            {
                Debug.LogWarning("[Mapa interior] No se pudo preparar " + sourcePath + ".");
                return;
            }

            GameObject prop = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            prop.name = "Prop_" + shortName;
            prop.transform.position = Vector3.zero;

            GameObject reference = GameObject.CreatePrimitive(PrimitiveType.Cube);
            reference.name = "Referencia1m";
            reference.transform.position = new Vector3(1.7f, 0.5f, 0.4f);
            reference.transform.localScale = new Vector3(0.5f, 1f, 0.5f);
            reference.GetComponent<Renderer>().sharedMaterial = ReferenceMaterial;

            CreateCatalogLight(new Vector3(3f, 6f, 4f));

            // Encuadre automatico: distancia proporcional al tamano real del
            // prop (la pasarela mide ~15 m; el pale, ~0,8 m).
            Bounds bounds = ComputeBounds(prop);
            bounds.Encapsulate(reference.GetComponent<Renderer>().bounds);

            float radius = bounds.extents.magnitude + 0.8f;
            Vector3 direction = new Vector3(0.75f, 0.55f, 1f).normalized;
            GameObject cameraObject = new GameObject("CatalogCam_" + shortName);
            Camera camera = cameraObject.AddComponent<Camera>();
            cameraObject.transform.position = bounds.center + direction * (radius * 2.6f);
            cameraObject.transform.LookAt(bounds.center);
            camera.fieldOfView = 45f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 600f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.02f, 0.03f, 0.05f, 1f);

            int index = System.Array.FindIndex(PropPrefabs, p => p.path == sourcePath) + 1;
            string name = "prop_" + index.ToString("00") + "_" + shortName + ".png";
            WriteShot(camera, OutputFolder + "/" + name);

            Object.DestroyImmediate(cameraObject);
            Object.DestroyImmediate(reference);
            Object.DestroyImmediate(prop);
        }

        private static Bounds ComputeBounds(GameObject prop)
        {
            Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool first = true;
            foreach (Renderer renderer in prop.GetComponentsInChildren<Renderer>())
            {
                if (first)
                {
                    bounds = renderer.bounds;
                    first = false;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
            return bounds;
        }

        // ------------------------------------------------------------ utilidades

        private static void CreateCatalogLight(Vector3 position)
        {
            GameObject lightObject = new GameObject("LuzCatalogo");
            lightObject.transform.position = position;
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 40f;
            light.intensity = 2.5f;
            light.color = new Color(1f, 0.96f, 0.9f);
            light.shadows = LightShadows.None;
        }

        private static Material _markerMaterial;
        private static Material MarkerMaterial
        {
            get
            {
                if (_markerMaterial == null)
                    _markerMaterial = CreateFlatMaterial("CatalogMarker", new Color(0.9f, 0.9f, 0.4f));
                return _markerMaterial;
            }
        }

        private static Material _referenceMaterial;
        private static Material ReferenceMaterial
        {
            get
            {
                if (_referenceMaterial == null)
                    _referenceMaterial = CreateFlatMaterial("CatalogReference", new Color(0.55f, 0.55f, 0.58f));
                return _referenceMaterial;
            }
        }

        private static Material CreateFlatMaterial(string name, Color color)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Interior/" + name + ".mat");
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, "Assets/Materials/Interior/" + name + ".mat");
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0.2f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void WriteShot(Camera camera, string path)
        {
            RenderTexture rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 1;
            camera.targetTexture = rt;
            camera.Render();

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D shot = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            shot.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            shot.Apply();
            RenderTexture.active = previous;

            File.WriteAllBytes(path, shot.EncodeToPNG());

            camera.targetTexture = null;
            Object.DestroyImmediate(shot);
            Object.DestroyImmediate(rt);
        }
    }
}
