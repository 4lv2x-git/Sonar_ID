using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Capturas del mapa OceanMap para revisión visual (persona A). Renderiza en
    /// modo Editor una cámara con el FOV del periscopio desde puntos de diseño,
    /// con la niebla real de Bootstrap, y escribe PNGs en Captures/oceanmap/.
    /// Las vistas "layout" apagan la niebla para revisar la estructura del mapa.
    ///
    /// RunBatch es la entrada para -executeMethod en modo por lotes:
    /// genera el mapa, aplica confines en Bootstrap y captura todas las vistas.
    /// </summary>
    public static class OceanMapCapture
    {
        private const string ScenePath = "Assets/Scenes/OceanMap.unity";
        private const string OutputFolder = "Captures/oceanmap";
        private const int Width = 1280;
        private const int Height = 720;

        private struct View
        {
            public string Name;
            public Vector3 Position;
            public Vector3 LookAt;
            public float Fov;
            public bool FogOff;
            public float Far;

            public View(string name, Vector3 position, Vector3 lookAt,
                float fov, bool fogOff, float far)
            {
                Name = name; Position = position; LookAt = lookAt;
                Fov = fov; FogOff = fogOff; Far = far;
            }
        }

        /// <summary>
        /// Vista de juego anclada al terreno: la cámara se apoya en
        /// HeightAt(x, z) + hover. El punto de mira es un offset en XZ con Y
        /// relativa al terreno (o absoluta cuando se apunta a algo construido,
        /// como la plaza del tesoro). Revisión r4: las cámaras con Y absoluta
        /// acababan dentro del terreno en cuanto cambiaba el suelo (view_05 y
        /// view_07 renderizaban negro); ancladas al heightmap, nunca.
        /// </summary>
        private struct GameView
        {
            public string Name;
            public float X, Z, Hover;
            public float LookX, LookY, LookZ;
            public float LookYAbs;
            public float Fov;

            public View ToView()
            {
                // R16: la altura de cámara se toma del MÁXIMO del terreno a lo
                // largo de la LÍNEA DE MIRA (7 muestras), no del punto de la
                // cámara: con relieve de 28 m una duna intermedia embebe la
                // cámara en su talud aunque el punto de cámara esté limpio
                // (view_06 llevaba tres rondas así).
                float lx = X + LookX, lz = Z + LookZ;
                float maxFloor = OceanMapSetup.HeightAt(X, Z);
                for (int smp = 1; smp <= 6; smp++)
                {
                    float t = smp / 6f;
                    maxFloor = Mathf.Max(maxFloor, OceanMapSetup.HeightAt(
                        Mathf.Lerp(X, lx, t), Mathf.Lerp(Z, lz, t)));
                }
                float camY = maxFloor + Hover;
                float ly = float.IsNaN(LookYAbs)
                    ? OceanMapSetup.HeightAt(lx, lz) + LookY
                    : LookYAbs;
                return new View(Name,
                    new Vector3(X, camY, Z),
                    new Vector3(lx, ly, lz),
                    Fov, false, 400f);
            }

            /// <summary>El punto de mira es relativo al terreno del objetivo.</summary>
            public static GameView Relative(string name, float x, float z, float hover,
                float lookX, float lookY, float lookZ, float fov)
            {
                return new GameView
                {
                    Name = name, X = x, Z = z, Hover = hover,
                    LookX = lookX, LookY = lookY, LookZ = lookZ,
                    LookYAbs = float.NaN, Fov = fov
                };
            }

            /// <summary>El punto de mira lleva Y absoluta (objetos construidos).</summary>
            public static GameView AbsoluteY(string name, float x, float z, float hover,
                float lookX, float lookZ, float lookYAbs, float fov)
            {
                return new GameView
                {
                    Name = name, X = x, Z = z, Hover = hover,
                    LookX = lookX, LookZ = lookZ, LookY = 0f,
                    LookYAbs = lookYAbs, Fov = fov
                };
            }
        }

        [MenuItem("SonarCrew/Mapa OceanMap (persona A)/4. Capturar vistas")]
        public static void CaptureAll()
        {
            if (!File.Exists(ScenePath))
            {
                Debug.LogError("OceanMapCapture: no existe " + ScenePath + "; genera el mapa primero.");
                return;
            }

            Scene scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            Directory.CreateDirectory(OutputFolder);
            foreach (string file in Directory.GetFiles(OutputFolder, "*.png"))
                File.Delete(file);

            // Calentamiento: en modo por lotes el shader del terreno (y otras
            // variantes) puede no estar compilado y renderiza en magenta. Se
            // precompilan los shaders, se renderiza un fotograma de descarte y
            // se espera al compilador asíncrono antes de capturar en serio.
            Shader.WarmupAllShaders();
            WarmupFrame();
            System.Threading.Thread.Sleep(4000);

            // Luz de previsualización activa solo durante las capturas.
            GameObject previewLight = GameObject.Find("PreviewLight_Editor");
            Light light = previewLight != null ? previewLight.GetComponent<Light>() : null;
            bool lightWas = light != null && light.enabled;
            if (light != null) light.enabled = true;

            bool fogWas = RenderSettings.fog;
            Color fogColorWas = RenderSettings.fogColor;

            View[] views = BuildViews();
            int written = 0;
            foreach (View view in views)
            {
                if (CaptureView(view)) written++;
            }

            // Restaurar el estado de la escena.
            if (light != null) light.enabled = lightWas;
            RenderSettings.fog = fogWas;
            RenderSettings.fogColor = fogColorWas;

            Debug.Log("OceanMapCapture: " + written + "/" + views.Length +
                      " capturas en " + OutputFolder + " (la escena puede quedar marcada como sucia; sus valores son idénticos).");
        }

        /// <summary>Entrada por lotes: generar + confines + capturas.</summary>
        public static void RunBatch()
        {
            OceanMapSetup.Generate();
            OceanMapSetup.ApplyBootstrapBounds();
            CaptureAll();
            Debug.Log("OceanMapCapture: lote completo (generar, confines y capturas).");
        }

        private static View[] BuildViews()
        {
            // Vistas de juego (r5): cámara anclada al heightmap — nunca dentro
            // del terreno — con el FOV del periscopio (50) o del gancho (60).
            GameView[] gameplay =
            {
                GameView.Relative("view_01_bahia_norte", 0f, 20f, 10f, 0f, -8f, 120f, 50f),
                // Bahía oeste: bosque de kelp en (−40, 60) visto desde su norte.
                // 6a: tres rondas con Columna_02 (−48, 55) a 9 m del bosque
                // entrando por arriba de cualquier toma cercana (vació una,
                // voladizo en otra); desde el norte queda detrás de la cámara
                // y el bosque se lee como zona con las matas del sur detrás.
                GameView.Relative("view_02_bahia_oeste", -40f, 95f, 8f, 0f, -2f, -35f, 50f),
                // Boca de la bahía: sea stack en (72, 20). 6a: a ~85 m llenaba
                // el encuadre por arriba; la mira a media altura del stack
                // (vanos entre −40 y +5) lo encaja entero con la bahía around.
                GameView.AbsoluteY("view_03_bosque_columnas", 18f, -45f, 14f, 54f, 65f, -17f, 50f),
                // Arco 1 en (10, 250) — hover alto y pitch suave para no cortar
                // la clave.
                GameView.Relative("view_04_arco1_frente", -4f, 198f, 15f, 14f, -2f, 52f, 50f),
                // Arco 2 en (−15, 395).
                GameView.AbsoluteY("view_05_arco2_desde_medio", 5f, 320f, 9f, -20f, 75f, -40f, 50f),
                // Bosque de kelp de la terraza 1 en (0, 445): cámara BAJA, dentro
                // del alto del kelp, mirando a través de las frondas.
                GameView.Relative("view_06_terraza1", 0f, 412f, 14f, 0f, 8f, 43f, 50f),
                // Arco 3 en (0, 640) con la corriente vertical: mira al arco.
                GameView.Relative("view_07_terraza3_vertical", 0f, 600f, 14f, 0f, 12f, 40f, 55f),
                // Puerta A de minas (z 740, hueco x 60-120): encuadre centrado
                // en el HUECO con las líneas a ambos lados.
                GameView.AbsoluteY("view_08_minas_aprox", 90f, 688f, 14f, -5f, 52f, -78f, 50f),
                // Portal de la fosa: arco 4 en (0, 962), vano a −90.
                GameView.AbsoluteY("view_09_portal_fosa", 0f, 930f, 16f, 0f, 32f, -90f, 50f),
                // Interior de la fosa: la plaza y la perla desde la
                // aproximación norte (la meseta). 6a: desde z 1256 el canto de
                // la plaza tapaba el monumento (tres rondas de "muro de
                // bloques"); las tomas buenas del monumento estaban a
                // z 1183-1241, así que se tira la vista desde el norte a
                // 60 m, a cota de borde, mirando al pedestal bajo el techo.
                GameView.AbsoluteY("view_10_fosa_interior", 0f, 1140f, 32f, 0f, 61.5f, -174f, 55f),
                // Tesoro desde el sur de la fosa, de frente al monumento.
                GameView.AbsoluteY("view_11_tesoro_sur", 0f, 1241.5f, 12f, 0f, -40f, -176f, 50f),
                GameView.AbsoluteY("view_12_tesoro_perfil", -18f, 1183.5f, 16f, 18f, 18f, -170f, 50f),
                // Picado del gancho sobre el bosque de kelp de la terraza 1.
                // 6a: pitch −14 dejaba media imagen de arena vacía; más picado.
                GameView.Relative("view_13_gancho_terraza", 0f, 420f, 16f, 0f, -20f, 30f, 60f),
                // Picado 12-18º sobre la puerta A desde el ESTE, cuerpos en
                // cuadro sin cortarlos por arriba.
                GameView.Relative("view_14_gancho_minas", 100f, 700f, 12f, -45f, -4f, 38f, 60f),
                GameView.AbsoluteY("view_15_muelle", -14f, 1050f, 16f, -24f, 42f, -150f, 50f),
                // Boca de la gruta (r17): vista DEDICADA — el sujeto de
                // view_15 es el muelle y la boca le cae de borde, con la
                // jamba este a 47° del eje. Aqui el vano queda centrado como
                // el portal: canto de techo arriba, derrubio y jambas a los
                // lados, minas dentro.
                GameView.AbsoluteY("view_16_boca_gruta", 0f, 1008f, 26f, 0f, 77f, -128f, 55f),
            };

            // Vistas de estructura: sin niebla, far 3000, posiciones absolutas.
            View[] layout =
            {
                new View("layout_01_sur", new Vector3(0f, 220f, 150f), new Vector3(0f, -40f, 150f), 55f, true, 3000f),
                new View("layout_02_centro", new Vector3(0f, 220f, 575f), new Vector3(0f, -60f, 575f), 55f, true, 3000f),
                new View("layout_03_norte", new Vector3(0f, 220f, 1000f), new Vector3(0f, -100f, 1000f), 55f, true, 3000f),
                new View("layout_04_perfil", new Vector3(380f, -30f, 575f), new Vector3(0f, -80f, 575f), 50f, true, 3000f)
            };

            View[] all = new View[gameplay.Length + layout.Length];
            for (int i = 0; i < gameplay.Length; i++) all[i] = gameplay[i].ToView();
            layout.CopyTo(all, gameplay.Length);
            return all;
        }

        /// <summary>
        /// Diagnóstico (r16): abre la escena tal cual está en disco y vuelca
        /// cámaras calculadas, contenedores contra HeightAt y muelle. No
        /// regenera nada: lee la escena r16 existente.
        /// </summary>
        [MenuItem("SonarCrew/Mapa OceanMap (persona A)/5. Diagnóstico (dump)")]

        public static void DebugDump()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            View[] views = BuildViews();
            foreach (View v in views)
            {
                if (v.Name.Contains("view_06") || v.Name.Contains("view_15"))
                    Debug.Log("DUMP " + v.Name + " pos=" + v.Position.ToString("F1") +
                        " look=" + v.LookAt.ToString("F1"));
            }
            GameObject root = GameObject.Find("MapRoot");
            foreach (Transform t in root.transform)
            {
                if (t.name.StartsWith("Cargamento_Contenedor"))
                {
                    Debug.Log("DUMP " + t.name + " local=" + t.localPosition.ToString("F1") +
                        " HeightAt=" + OceanMapSetup.HeightAt(t.localPosition.x, t.localPosition.z).ToString("F1"));
                }
                if (t.name.StartsWith("Muelle_Pilote_00") || t.name == "Muelle_Cobertizo")
                {
                    Debug.Log("DUMP " + t.name + " local=" + t.localPosition.ToString("F1") +
                        " HeightAt=" + OceanMapSetup.HeightAt(t.localPosition.x, t.localPosition.z).ToString("F1"));
                }
            }
            // altura del terreno a lo largo de la linea de mira de view_06
            for (int i = 0; i <= 8; i++)
            {
                float t = i / 8f;
                float x = Mathf.Lerp(0f, 0f, t);
                float z = Mathf.Lerp(412f, 455f, t);
                Debug.Log("DUMP view06 linea t=" + t.ToString("0.0") +
                    " xz=(" + x.ToString("F0") + "," + z.ToString("F0") + ")" +
                    " HeightAt=" + OceanMapSetup.HeightAt(x, z).ToString("F1"));
            }
            // R17: proyectar los renderers al viewport de las vistas indicadas
            // para identificar por NOMBRE los objetos del encuadre. 6a: se
            // añaden view_02, view_04 y view_05 para diagnosticar la roca del
            // voladizo de la bahía oeste, la cuña negra de la pata derecha del
            // arco 1 y las "rocas octaédricas blancas" del arco 2; y view_13
            // (cajas grises sobre la terraza) y view_16 (minas de la boca).
            foreach (string viewName in new[]
                     { "view_02", "view_04", "view_05", "view_10", "view_13", "view_15", "view_16" })
            {
                View view = System.Array.Find(views, v => v.Name.Contains(viewName));
                if (view.Name == null) continue;
                DumpViewFrame(root, view);
            }

            // R17: verificacion de contacto — bounds.min contra el suelo bajo
            // la huella, para toda aguja, jamba y roca grande del mapa.
            float rootY = root.transform.position.y;
            foreach (Transform child in root.transform)
            {
                string n = child.name;
                if (!n.StartsWith("Aguja_") && !n.StartsWith("Gruta_Jamba") &&
                    !n.StartsWith("Roca_") && !n.StartsWith("Hito_") &&
                    !n.StartsWith("Boca_Derrubio")) continue;
                Renderer rr = child.GetComponentInChildren<Renderer>();
                if (rr == null) continue;
                float minY = rr.bounds.min.y - rootY;
                float floor = OceanMapSetup.HeightAt(child.localPosition.x, child.localPosition.z);
                Debug.Log("DUMP contacto: " + n + " boundsMinMapY=" + minY.ToString("F1") +
                    " HeightAt=" + floor.ToString("F1") +
                    (minY > floor + 0.05f ? "  <<<< FLOTA (" + (minY - floor).ToString("F1") + " m)" : "  ok"));
            }
            // r18: volcado de ENTERRADOS — todo objeto cuyo punto más alto
            // quede bajo el terreno de su huella (el usuario encontró assets
            // invisibles bajo el mapa). Solo renderizadores: los tapones
            // collider no cuentan.
            // r18b: el test es por HUELLA (mínimo de HeightAt en las esquinas
            // y el centro del bounds XZ), no por pivote: un derrumbo apoyado
            // al pie del muro del portal queda bajo la cota del centro pero
            // es visible desde la garganta; enterrado de verdad es quedar
            // bajo el terreno en TODA la huella.
            Vector3 rootPos = root.transform.position;
            foreach (Transform child in root.transform)
            {
                // Las motas Flujo_* son sedimento en suspensión repartido por
                // el VOLUMEN de la corriente (no props de suelo): las que caen
                // dentro de una ladera quedan ocluidas por diseño.
                if (child.name.StartsWith("Flujo_")) continue;
                Renderer[] rends = child.GetComponentsInChildren<Renderer>();
                if (rends.Length == 0) continue;
                Bounds b = rends[0].bounds;
                for (int rb = 1; rb < rends.Length; rb++) b.Encapsulate(rends[rb].bounds);
                float mx0 = b.min.x - rootPos.x, mx1 = b.max.x - rootPos.x;
                float mz0 = b.min.z - rootPos.z, mz1 = b.max.z - rootPos.z;
                float minFloor = OceanMapSetup.HeightAt(mx0, mz0);
                minFloor = Mathf.Min(minFloor, OceanMapSetup.HeightAt(mx1, mz0));
                minFloor = Mathf.Min(minFloor, OceanMapSetup.HeightAt(mx0, mz1));
                minFloor = Mathf.Min(minFloor, OceanMapSetup.HeightAt(mx1, mz1));
                minFloor = Mathf.Min(minFloor,
                    OceanMapSetup.HeightAt((mx0 + mx1) * 0.5f, (mz0 + mz1) * 0.5f));
                float topMap = b.max.y - rootY;
                if (topMap < minFloor - 0.5f)
                    Debug.Log("DUMP enterrado: " + child.name + " top=" + topMap.ToString("F1") +
                        " sueloHuella=" + minFloor.ToString("F1") +
                        " (" + (minFloor - topMap).ToString("F1") + " m bajo tierra)");
            }
            Debug.Log("DUMP fin");
        }

        /// <summary>Vuelca por nombre los renderers proyectados al encuadre de una vista (px del PNG).</summary>
        private static void DumpViewFrame(GameObject root, View view)
        {
            GameObject dumpCam = new GameObject("DumpCam_" + view.Name);
            Camera dc = dumpCam.AddComponent<Camera>();
            dumpCam.transform.SetParent(root.transform, false);
            dumpCam.transform.localPosition = view.Position;
            dumpCam.transform.LookAt(root.transform.TransformPoint(view.LookAt));
            dc.fieldOfView = view.Fov;
            // R17: aspecto REAL de captura (1280x720) — con el aspecto por
            // defecto (1) las coordenadas vp.x no correspondian al PNG.
            dc.aspect = 1280f / 720f;
            foreach (Renderer rr in root.GetComponentsInChildren<Renderer>())
            {
                Vector3 vp = dc.WorldToViewportPoint(rr.bounds.center);
                if (vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f &&
                    rr.bounds.size.magnitude > 0.3f)
                    Debug.Log("DUMP " + view.Name + " frame: " + rr.name + " px=(" +
                        Mathf.RoundToInt(vp.x * 1280f) + "," +
                        Mathf.RoundToInt((1f - vp.y) * 720f) + ") dist=" + vp.z.ToString("F0") +
                        " tam=" + rr.bounds.size.ToString("F1"));
            }
            Object.DestroyImmediate(dumpCam);
        }

        /// <summary>Renderiza un fotograma hacia un RT descartable para forzar
        /// la compilación de las variantes de shader de la escena.</summary>
        private static void WarmupFrame()
        {
            GameObject camGo = new GameObject("CaptureWarmup");
            Camera cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, -30f, 40f);
            cam.transform.LookAt(new Vector3(0f, -45f, 200f));
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;

            RenderTexture rt = new RenderTexture(256, 128, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camGo);
        }

        private static bool CaptureView(View view)
        {
            GameObject camGo = new GameObject("CaptureCam_" + view.Name);
            Camera cam = camGo.AddComponent<Camera>();
            // R17: el MapRoot puede llevar un offset de mundo (rebase de una
            // validacion en play quedo guardado en la escena). Parentar la
            // camara bajo el raiz hace que el encuadre sea EXACTO en
            // coordenadas de mapa sea cual sea la pose del raiz.
            Transform mapRoot = GameObject.Find("MapRoot")?.transform;
            Vector3 lookTarget = view.LookAt;
            if (mapRoot != null)
            {
                camGo.transform.SetParent(mapRoot, false);
                lookTarget = mapRoot.TransformPoint(view.LookAt);
            }
            camGo.transform.localPosition = view.Position;
            camGo.transform.LookAt(lookTarget);
            cam.fieldOfView = view.Fov;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = view.Far;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = view.FogOff
                ? new Color(0.01f, 0.02f, 0.04f, 1f)
                : RenderSettings.fogColor;

            bool fogWas = RenderSettings.fog;
            if (view.FogOff) RenderSettings.fog = false;
            else if (!RenderSettings.fog || RenderSettings.fogDensity < 0.001f)
            {
                // R10: assert de niebla — el revisor detectó vistas de juego sin
                // degradado atmosférico; si la niebla no está activa, la captura
                // no representa el juego integrado y hay que saberlo.
                Debug.LogError("OceanMapCapture: niebla inactiva en " + view.Name +
                    " (fog=" + RenderSettings.fog + ", density=" + RenderSettings.fogDensity + ").");
            }

            RenderTexture rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 1;
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D shot = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            shot.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            shot.Apply();
            RenderTexture.active = previous;

            string path = OutputFolder + "/" + view.Name + ".png";
            File.WriteAllBytes(path, shot.EncodeToPNG());

            cam.targetTexture = null;
            Object.DestroyImmediate(shot);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camGo);

            if (view.FogOff) RenderSettings.fog = fogWas;
            return File.Exists(path);
        }
    }
}
