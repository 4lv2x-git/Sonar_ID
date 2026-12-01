using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Capturas del interior del submarino para revisión visual del layout
    /// (mapa del interior, persona A). Renderiza en modo Editor una cámara
    /// desde puntos de diseño y escribe PNGs en Captures/interior/.
    ///
    /// - Vistas "layout": planta y perfil con el techo (y el costado) ocultos,
    ///   para revisar la organización de salas y el tamaño del casco.
    /// - Vistas "vista": a la altura de los ojos del tripulante (y = 1,6),
    ///   dentro de cada sala, con la iluminación real de la escena.
    ///
    /// RunBatch es la entrada para -executeMethod en modo por lotes:
    /// reconstruye el interior, alinea Bootstrap y captura todas las vistas.
    /// </summary>
    public static class InteriorMapCapture
    {
        private const string ScenePath = "Assets/Scenes/SubmarineInterior.unity";
        private const string OutputFolder = "Captures/interior";
        private const int Width = 1280;
        private const int Height = 720;

        private struct View
        {
            public string Name;
            public Vector3 Position;
            public Vector3 LookAt;
            /// <summary>Rotación explícita en grados; si es nula se usa LookAt.</summary>
            public Vector3? Euler;
            public float Fov;
            /// <summary>Verdadero = cámara ortográfica (vistas de planta/perfil, para medir).</summary>
            public bool Ortho;
            /// <summary>Media altura en metros si la cámara es ortográfica.</summary>
            public float OrthoSize;
            /// <summary>Objetos de estructura ocultos solo durante la captura.</summary>
            public string[] Hide;
        }

        private static readonly View[] Views =
        {
            // Planta ORTOGRÁFICA en dos mitades (proa y popa) para poder medir:
            // con todo el casco en una toma salía una miniatura de 670x110 px.
            new View
            {
                Name = "layout_01_planta_proa",
                Position = new Vector3(0f, 40f, 11.5f),
                LookAt = Vector3.zero,
                Euler = new Vector3(90f, 90f, 0f),
                Fov = 50f,
                Ortho = true,
                OrthoSize = 7f,
                Hide = new[] { "Techo", "RevestimientoTecho" }
            },
            new View
            {
                Name = "layout_02_planta_popa",
                Position = new Vector3(0f, 40f, -11.5f),
                LookAt = Vector3.zero,
                Euler = new Vector3(90f, 90f, 0f),
                Fov = 50f,
                Ortho = true,
                OrthoSize = 7f,
                Hide = new[] { "Techo", "RevestimientoTecho" }
            },
            // Perfil ORTOGRÁFICO desde estribor, también en dos mitades: costado
            // y techo ocultos para ver la fila de salas y el cable del pozo.
            new View
            {
                Name = "layout_03_perfil_proa",
                Position = new Vector3(30f, 4f, 11.5f),
                LookAt = new Vector3(0f, 1.6f, 11.5f),
                Fov = 42f,
                Ortho = true,
                OrthoSize = 8f,
                Hide = new[] { "CascoEstribor", "Techo", "RevestimientoEstribor", "RevestimientoTecho" }
            },
            new View
            {
                Name = "layout_04_perfil_popa",
                Position = new Vector3(30f, 4f, -11.5f),
                LookAt = new Vector3(0f, 1.6f, -11.5f),
                Fov = 42f,
                Ortho = true,
                OrthoSize = 8f,
                Hide = new[] { "CascoEstribor", "Techo", "RevestimientoEstribor", "RevestimientoTecho" }
            },
            // Ojos del tripulante en cada sala (y = 1,6), de proa a popa. La de
            // mandos se toma DESPEJADA del periscopio (a un costado del eje).
            new View
            {
                Name = "vista_01_mandos",
                Position = new Vector3(1.6f, 1.6f, 16.9f),
                LookAt = new Vector3(-0.2f, 1.35f, 21.3f),
                Fov = 75f
            },
            new View
            {
                Name = "vista_02_sensores",
                Position = new Vector3(0f, 1.6f, 8.6f),
                LookAt = new Vector3(0f, 1.3f, 13f),
                Fov = 75f
            },
            // Máquinas con motor (babor) Y cuadro eléctrico (estribor) en cuadro.
            new View
            {
                Name = "vista_03_maquinas_proa",
                Position = new Vector3(0f, 1.7f, 7.9f),
                LookAt = new Vector3(0f, 0.9f, 3.8f),
                Fov = 95f
            },
            new View
            {
                Name = "vista_04_maquinas_popa",
                Position = new Vector3(0f, 1.6f, -6.5f),
                LookAt = new Vector3(0f, 1.0f, 3f),
                Fov = 80f
            },
            new View
            {
                Name = "vista_05_informacion",
                Position = new Vector3(0f, 1.6f, -8.6f),
                LookAt = new Vector3(0f, 1.2f, -12.5f),
                Fov = 75f
            },
            // Gancho: cerca de la luz de la sala para que el cabestrante se lea.
            new View
            {
                Name = "vista_06_gancho",
                Position = new Vector3(0f, 1.5f, -18.4f),
                LookAt = new Vector3(0f, 1.1f, -21.4f),
                Fov = 70f
            }
        };

        [MenuItem("SonarCrew/Mapa interior (persona A)/3. Capturar vistas", false, 22)]
        public static void CaptureAll()
        {
            if (!File.Exists(ScenePath))
            {
                Debug.LogError("[Mapa interior] No existe " + ScenePath + "; reconstruye el interior primero.");
                return;
            }

            Scene scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            Directory.CreateDirectory(OutputFolder);
            foreach (string file in Directory.GetFiles(OutputFolder, "*.png"))
                File.Delete(file);

            // Calentamiento: en modo por lotes las variantes de shader pueden no
            // estar compiladas y renderizar en magenta. Fotograma de descarte.
            Shader.WarmupAllShaders();
            WarmupFrame();
            System.Threading.Thread.Sleep(4000);

            int written = 0;
            foreach (View view in Views)
            {
                if (CaptureView(view)) written++;
            }

            Debug.Log("[Mapa interior] " + written + "/" + Views.Length +
                      " capturas en " + OutputFolder + " (la escena queda como estaba).");
        }

        /// <summary>Entrada por lotes: SOLO capturas. Nunca regenera la escena:
        /// el interior puede llevar ajustes manuales del dueño que un
        /// BuildInterior destruiría (ya pasó una vez). Para regenerar a
        /// conciencia, el menú "Regenerar y capturar" lo dice explícito.</summary>
        public static void RunBatch()
        {
            CaptureAll();
            Debug.Log("[Mapa interior] Lote de capturas sin tocar la escena.");
        }

        [MenuItem("SonarCrew/Mapa interior (persona A)/3b. Regenerar y capturar (pisa la escena)", false, 23)]
        public static void RunBatchRebuild()
        {
            if (!Application.isBatchMode &&
                !EditorUtility.DisplayDialog("Regenerar el interior",
                    "BuildInterior borra SubmarineInterior.unity y lo reconstruye desde los scripts: se pierden " +
                    "todos los ajustes manuales de la escena (props movidos, luces, parches). ¿Seguro?",
                    "Regenerar", "Cancelar"))
                return;
            SubmarineInteriorBuilder.BuildInterior();
            InteriorMapAlign.AlignBootstrap();
            CaptureAll();
            Debug.Log("[Mapa interior] Lote completo (reconstruir, alinear y capturar).");
        }

        private static bool CaptureView(View view)
        {
            GameObject[] hidden = HideObjects(view.Hide);

            // Las ortográficas (medición del layout) llevan relleno de ambiente:
            // sin el post-volumen de Bootstrap salían casi negras entre lámparas.
            Color ambientWas = RenderSettings.ambientLight;
            if (view.Ortho)
                RenderSettings.ambientLight = new Color(0.32f, 0.33f, 0.36f);

            GameObject cameraObject = new GameObject("CaptureCam_" + view.Name);
            Camera camera = cameraObject.AddComponent<Camera>();
            cameraObject.transform.position = view.Position;
            if (view.Euler.HasValue)
                cameraObject.transform.rotation = Quaternion.Euler(view.Euler.Value);
            else
                cameraObject.transform.LookAt(view.LookAt);

            if (view.Ortho)
            {
                camera.orthographic = true;
                camera.orthographicSize = view.OrthoSize;
            }
            camera.fieldOfView = view.Fov;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 300f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.01f, 0.02f, 0.04f, 1f);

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

            string path = OutputFolder + "/" + view.Name + ".png";
            File.WriteAllBytes(path, shot.EncodeToPNG());

            camera.targetTexture = null;
            Object.DestroyImmediate(shot);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(cameraObject);

            if (view.Ortho)
                RenderSettings.ambientLight = ambientWas;

            RestoreObjects(hidden);
            return File.Exists(path);
        }

        /// <summary>Oculta objetos de estructura por nombre y devuelve lo ocultado.</summary>
        private static GameObject[] HideObjects(string[] names)
        {
            if (names == null || names.Length == 0) return new GameObject[0];

            System.Collections.Generic.List<GameObject> hidden =
                new System.Collections.Generic.List<GameObject>();
            foreach (string name in names)
            {
                GameObject target = GameObject.Find(name);
                if (target == null || !target.activeSelf) continue;
                target.SetActive(false);
                hidden.Add(target);
            }
            return hidden.ToArray();
        }

        private static void RestoreObjects(GameObject[] hidden)
        {
            foreach (GameObject target in hidden)
                target.SetActive(true);
        }

        /// <summary>Renderiza un fotograma hacia un RT descartable para forzar
        /// la compilación de las variantes de shader de la escena.</summary>
        private static void WarmupFrame()
        {
            GameObject camGo = new GameObject("CaptureWarmup");
            Camera cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, 1.6f, 0f);
            cam.transform.LookAt(new Vector3(0f, 1.2f, 8f));
            cam.fieldOfView = 75f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 300f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;

            RenderTexture rt = new RenderTexture(256, 128, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camGo);
        }
    }
}
