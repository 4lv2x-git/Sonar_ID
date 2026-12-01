using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Environment;
using SonarCrew.Submarine;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Montaje del mapa OceanMap (persona A). Reconstruye el diseño aprobado del
    /// hito 3 (bahía, bosque de columnas, paso de arcos, terrazas de corrientes,
    /// campo de minas y fosa del tesoro) sobre un terreno real de Unity esculpido
    /// por función analítica, y lo viste con los assets gratuitos importados
    /// (RPGPP_LT, PolyOne Rocks Stylized y conchas estáticas de PixitGames).
    ///
    /// Determinista: semilla fija para ruido y jitter. Idempotente: reemplaza la
    /// escena y reutiliza los assets que ya existen. Coordenadas de diseño =
    /// MapPosition (AGENTS.md §3.1); MapRoot va en la pose de aparejo del proxy.
    /// La ruta avanza hacia +Z; el tesoro único queda en (0, −174.5, 1150).
    ///
    /// Menús: SonarCrew > Mapa OceanMap (persona A) > …
    /// Este archivo: constantes, menús, terreno y ruido. El resto, en
    /// OceanMapSetupContent.cs (misma clase partial).
    /// </summary>
    public static partial class OceanMapSetup
    {
        // ---------------------------------------------------------------- rutas
        private const string ScenePath = "Assets/Scenes/OceanMap.unity";
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string PrefabFolder = "Assets/Prefabs";
        private const string DataFolder = "Assets/Data";
        private const string MaterialFolder = "Assets/Materials/OceanMap";
        private const string TerrainDataPath = DataFolder + "/OceanMap_TerrainData.asset";

        private const string ArchPrefabPath = PrefabFolder + "/TerrainArch.prefab";
        private const string CurrentPrefabPath = PrefabFolder + "/Current.prefab";
        private const string MinePrefabPath = PrefabFolder + "/Mine.prefab";

        private const string CurrentLateralSuavePath = DataFolder + "/CurrentConfig_LateralSuave.asset";
        private const string CurrentLateralFuertePath = DataFolder + "/CurrentConfig_LateralFuerte.asset";
        private const string CurrentVerticalSubidaPath = DataFolder + "/CurrentConfig_VerticalSubida.asset";
        private const string CurrentMinasLateralPath = DataFolder + "/CurrentConfig_MinasLateral.asset";
        private const string CurrentTechoAtrasPath = DataFolder + "/CurrentConfig_TechoAtras.asset";

        // Assets importados (se instancian; los paquetes no se modifican).
        private const string PolyRoot = "Assets/PolyOne/Rocks Stylized/Prefabs";
        private const string RpgRoot = "Assets/RPGPP_LT/Prefabs";
        private const string PixRoot = "Assets/PixitGames/Pixit3D/PixitUnderseaCollection/LowPolyFishFree/Prefabs";
        // r11: paquetes nuevos del usuario.
        private const string LpRockRoot = "Assets/Rocks/low_poly_rocks/Prefabs";
        private const string GarbageRoot = "Assets/Garbage Heap/Prefab";
        private const string ContainerRoot = "Assets/Shipping Container Environment/Prefabs";
        private const string ReedsRoot = "Assets/ReedsGen04-Reeds01/Prefabs";

        /// <summary>
        /// Agujas verticales para el relieve del fondo (r13): variantes XXL del
        /// paquete low_poly_rocks. Los prefabs de columnas basálticas
        /// (column_*/rock_basaltic_*) traen las normales invertidas y
        /// renderizan en negro con motas; las XXL estiradas en Y leen como sea
        /// stacks y sí funcionan (el techo de la gruta es de la misma familia).
        /// </summary>
        private static readonly string[] SpirePaths =
        {
            LpRockRoot + "/bigger-rocks/rock_xxl_01.prefab",
            LpRockRoot + "/bigger-rocks/rock_xxl_03.prefab",
            LpRockRoot + "/bigger-rocks/rock_xxl_05.prefab",
            LpRockRoot + "/bigger-rocks/rock_xxl_07.prefab"
        };

        /// <summary>Rocas XXL del mismo paquete: losas gigantes para el TECHO
        /// de la gruta del tesoro (r11).</summary>
        private static readonly string[] BigRoofPaths =
        {
            LpRockRoot + "/bigger-rocks/rock_xxl_01.prefab",
            LpRockRoot + "/bigger-rocks/rock_xxl_03.prefab",
            LpRockRoot + "/bigger-rocks/rock_xxl_05.prefab",
            LpRockRoot + "/bigger-rocks/rock_xxl_07.prefab"
        };

        private static readonly string[] PolyRockPaths =
        {
            PolyRoot + "/SM_Rocks_01.prefab", PolyRoot + "/SM_Rocks_02.prefab",
            PolyRoot + "/SM_Rocks_03.prefab", PolyRoot + "/SM_Rocks_04.prefab",
            PolyRoot + "/SM_Rocks_05.prefab", PolyRoot + "/SM_Rocks_06.prefab",
            PolyRoot + "/SM_Rocks_07.prefab", PolyRoot + "/SM_Rocks_08.prefab",
            PolyRoot + "/SM_Rocks_09.prefab", PolyRoot + "/SM_Rocks_10.prefab",
            PolyRoot + "/SM_Rocks_11.prefab"
        };
        private const string RpgRocksTinyPath = RpgRoot + "/Nature/Rocks/rpgpp_lt_rocks_tiny_01.prefab";
        private const string RpgBush01Path = RpgRoot + "/Nature/Vegetation/Bushes/rpgpp_lt_bush_01.prefab";
        private const string RpgBush02Path = RpgRoot + "/Nature/Vegetation/Bushes/rpgpp_lt_bush_02.prefab";
        private const string RpgFlower01Path = RpgRoot + "/Nature/Vegetation/Flowers/rpgpp_lt_flower_01.prefab";
        private const string RpgFlower02Path = RpgRoot + "/Nature/Vegetation/Flowers/rpgpp_lt_flower_02.prefab";
        private const string RpgFlower03Path = RpgRoot + "/Nature/Vegetation/Flowers/rpgpp_lt_flower_03.prefab";
        private const string RpgWoodPathAPath = RpgRoot + "/Exterior/Wood_path/rpgpp_lt_wood_path_01a.prefab";
        private const string RpgWoodPathBPath = RpgRoot + "/Exterior/Wood_path/rpgpp_lt_wood_path_01b.prefab";
        private const string RpgFence01Path = RpgRoot + "/Exterior/Wood_path/rpgpp_lt_fence_wood_01a.prefab";
        private const string RpgFence01BPath = RpgRoot + "/Exterior/Wood_path/rpgpp_lt_fence_wood_01b.prefab";
        private const string RpgShedPath = RpgRoot + "/Exterior/Wood_path/rpgpp_lt_shed_wood_01.prefab";
        private const string RpgBarrel01Path = RpgRoot + "/Props/Containers/rpgpp_lt_barrel_01.prefab";
        private const string RpgBarrel02Path = RpgRoot + "/Props/Containers/rpgpp_lt_barrel_02.prefab";
        private const string RpgCrate01Path = RpgRoot + "/Props/Containers/rpgpp_lt_crate_01.prefab";
        private const string RpgCrate02Path = RpgRoot + "/Props/Containers/rpgpp_lt_crate_02.prefab";
        private const string RpgVase01Path = RpgRoot + "/Props/Containers/rpgpp_lt_vase_01.prefab";
        private const string RpgVase03Path = RpgRoot + "/Props/Containers/rpgpp_lt_vase_03.prefab";
        private const string RpgLogPath = RpgRoot + "/Props/Wood/rpgpp_lt_log_wood_01.prefab";
        private const string PixShellPath = PixRoot + "/SeaShell_Static_Unity.prefab";
        private const string PixEmptyShellPath = PixRoot + "/EmptyShell_Static_Unity.prefab";
        private const string PixPearlPath = PixRoot + "/PearlSeashell_Rigged_Unity.prefab";

        // ------------------------------------------------------ diseño aprobado
        // Origen de coordenadas de diseño del mapa (posición de MapRoot al generarlo).
        // El mapa es estático: su colocación definitiva en partida la fija
        // MapPlaySetup, que lo aparta en un lateral sumando un desfase y mueve el
        // casco con él para conservar las coordenadas de diseño.
        public static readonly Vector3 SpawnPose = new Vector3(-0.95f, 2.8529f, 3.0333f);

        // Confines jugables que el motor debe aplicar en Bootstrap (menú 2).
        private static readonly Bounds PlayBounds =
            new Bounds(new Vector3(0f, -95f, 575f), new Vector3(700f, 210f, 1350f));

        // Tesoro único (el hueco del hito 4 de B queda 0,5 m sobre el pedestal).
        // r18: Z del monumento — el usuario lo movió a mano +51,5 m (de 1150
        // a 1201,5, más adentro de la gruta, bajo las losas); se traslada al
        // generador para que regenerar no lo revierta.
        internal const float TreasureZ = 1201.5f;
        public static readonly Vector3 TreasureSpot = new Vector3(0f, -174.5f, TreasureZ);

        private const int Seed = 61127;

        // En uint y como campo (no constante): la aritmética de constantes de C#
        // se evalúa en modo checked y 61127 * 2246822519 desbordaría en compilación.
        private static readonly uint SeedU = (uint)Seed;

        // Conteos esperados por la validación. r11: 21 minas (15 de puertas +
        // 6 de la boca de la gruta) y 8 corrientes (las 4 del hito 3 más las
        // 4 de la banda alta que empujan hacia atrás).
        private const int RockCount = 23;
        private const int ColumnCount = 11;
        private const int ArchCount = 4;
        private const int CurrentCount = 8;
        private const int MineCount = 21;
        private const float MinMineSeparation = 12f;

        // ------------------------------------------------------------- terreno
        private const float TerrainMinX = -400f, TerrainMaxX = 400f;
        private const float TerrainMinZ = -150f, TerrainMaxZ = 1300f;
        private const float TerrainBaseY = -215f, TerrainSizeY = 260f;
        private const int HeightmapRes = 2049;

        // --------------------------------------------------------------- menús

        [MenuItem("SonarCrew/Mapa OceanMap (persona A)/1. Generar mapa completo")]
        public static void Generate()
        {
            int worldLayer = LayerMask.NameToLayer("World");
            int hazardLayer = LayerMask.NameToLayer("Hazard");
            int hullLayer = LayerMask.NameToLayer("HullProxy");
            if (worldLayer < 0 || hazardLayer < 0 || hullLayer < 0)
            {
                Debug.LogError("OceanMapSetup: faltan las capas World/Hazard/HullProxy en TagManager. Abortado.");
                return;
            }

            if (!RequireCleanScenes("OceanMapSetup/Generar")) return;

            EnsureFolders();

            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

            // Materiales propios (los Mat_* del hito 3 ya están en Assets/Materials).
            EnsureMaterial("Mat_Cadena", new Color(0.16f, 0.17f, 0.19f), 0.35f);
            EnsureMaterial("Mat_Ancla_Mina", new Color(0.20f, 0.18f, 0.16f), 0.20f);
            EnsureMaterial("Mat_Flora_Kelp", new Color(0.20f, 0.38f, 0.30f), 0.15f);
            EnsureMaterial("Mat_Flora_KelpOscuro", new Color(0.13f, 0.27f, 0.24f), 0.15f);
            EnsureMaterial("Mat_Flora_Teal", new Color(0.15f, 0.42f, 0.40f), 0.05f);
            EnsureMaterial("Mat_Coral_Apagado", new Color(0.42f, 0.45f, 0.40f), 0.05f);
            EnsureMaterial("Mat_Coral_Terro", new Color(0.55f, 0.42f, 0.28f), 0.05f);
            EnsureMaterial("Mat_Flujo", new Color(0.25f, 0.75f, 0.80f), 0.20f);
            EnsureMaterial("Mat_Perla", new Color(0.99f, 0.93f, 0.82f), 0.35f);
            EnsureMaterial("Mat_Kelp_Malla", new Color(0.13f, 0.30f, 0.22f), 0.10f);
            EnsureMaterial("Mat_Madera_Hundida", new Color(0.30f, 0.24f, 0.17f), 0.25f);
            EnsureMaterial("Mat_Sedimento", new Color(0.16f, 0.28f, 0.34f), 0.05f);

            // Corrientes de la banda alta (r18): empujan HACIA ATRÁS (−z, a
            // la bahía) para que volar sobre los obstáculos no sea la ruta
            // fácil. Fuerza reasignada SIEMPRE (trampa idempotente: un asset
            // existente con la fuerza antigua quedaba vivo para siempre).
            CurrentConfig techoAtras = AssetDatabase.LoadAssetAtPath<CurrentConfig>(CurrentTechoAtrasPath);
            if (techoAtras == null)
            {
                techoAtras = ScriptableObject.CreateInstance<CurrentConfig>();
                AssetDatabase.CreateAsset(techoAtras, CurrentTechoAtrasPath);
            }
            techoAtras.force = new Vector3(0f, 0f, -2.5f);
            EditorUtility.SetDirty(techoAtras);
            AssetDatabase.SaveAssets();

            // Emisiones y ajustes idempotentes (solo si aún no están).
            Material matFlujo = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Flujo.mat");
            if (matFlujo != null && !matFlujo.IsKeywordEnabled("_EMISSION"))
            {
                matFlujo.EnableKeyword("_EMISSION");
                matFlujo.SetColor("_EmissionColor", new Color(0.15f, 0.45f, 0.50f));
            }
            // Revisión r3: la banda de las minas emitía naranja salvavidas y leía
            // como farolillo; a rojo oscuro de peligro, y cuerpo mate sin brillo.
            Material matMina = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mat_Mina.mat");
            if (matMina != null)
            {
                matMina.SetColor("_EmissionColor", new Color(0.35f, 0.06f, 0.03f));
                EditorUtility.SetDirty(matMina);
            }
            Material matMinaCuerpo = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mat_Mina_Cuerpo.mat");
            if (matMinaCuerpo != null)
            {
                matMinaCuerpo.SetFloat("_Smoothness", 0.05f);
                matMinaCuerpo.SetColor("_BaseColor", new Color(0.15f, 0.13f, 0.14f));
                matMinaCuerpo.SetColor("_EmissionColor", new Color(0.10f, 0.06f, 0.05f));
                EditorUtility.SetDirty(matMinaCuerpo);
            }
            // Revisión r6: oro METÁLICO, no plástico amarillo — metallic alto,
            // brillo medio y emisión mínima para que la luz haga el trabajo.
            Material matTesoro = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mat_Tesoro.mat");
            if (matTesoro != null)
            {
                matTesoro.SetColor("_EmissionColor", new Color(0.10f, 0.07f, 0.02f));
                matTesoro.SetFloat("_Smoothness", 0.55f);
                matTesoro.SetFloat("_Metallic", 0.9f);
                EditorUtility.SetDirty(matTesoro);
            }
            // Revisión r4: la perla leía como bola de aluminio fría; cálida y
            // con emisión suave para que sea el punto más claro de la fosa.
            Material matPerla = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Perla.mat");
            if (matPerla != null)
            {
                matPerla.SetColor("_BaseColor", new Color(0.99f, 0.93f, 0.82f));
                matPerla.EnableKeyword("_EMISSION");
                matPerla.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                matPerla.SetColor("_EmissionColor", new Color(0.85f, 0.62f, 0.38f));
                EditorUtility.SetDirty(matPerla);
            }
            // Revisión r3: las matas teal leían "cristal"; brillo al mínimo.
            foreach (string floraName in new[] { "Mat_Flora_Kelp", "Mat_Flora_KelpOscuro", "Mat_Flora_Teal", "Mat_Coral_Apagado", "Mat_Coral_Terro" })
            {
                Material flora = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/" + floraName + ".mat");
                if (flora != null)
                {
                    flora.SetFloat("_Smoothness", 0.05f);
                    EditorUtility.SetDirty(flora);
                }
            }
            // 6a (revisión visual): los corales apagado y terro eran tan claros
            // que sus lóbulos achatados leían como cajas grises de placeholder
            // (view_13); un paso más oscuros para que lean como coral muted.
            foreach (string floraName in new[] { "Mat_Coral_Apagado", "Mat_Coral_Terro" })
            {
                Material coral = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/" + floraName + ".mat");
                if (coral == null) continue;
                coral.SetColor("_BaseColor", floraName == "Mat_Coral_Apagado"
                    ? new Color(0.32f, 0.34f, 0.30f)
                    : new Color(0.42f, 0.32f, 0.20f));
                EditorUtility.SetDirty(coral);
            }
            Material matKelp = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Kelp_Malla.mat");
            if (matKelp != null)
            {
                // Las hojas del kelp son tiras de una cara: material a doble cara.
                matKelp.SetFloat("_CullMode", 0f);
                // Pseudo-translucencia: emisión muy baja para leerse "por dentro".
                if (!matKelp.IsKeywordEnabled("_EMISSION"))
                {
                    matKelp.EnableKeyword("_EMISSION");
                    matKelp.SetColor("_EmissionColor", new Color(0.02f, 0.06f, 0.04f));
                }
            }
            AssetDatabase.SaveAssets();

            // Escena nueva con raíz de mapa en la pose de aparejo.
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject mapRootGo = new GameObject("MapRoot");
            mapRootGo.transform.position = SpawnPose;
            mapRootGo.AddComponent<MapRootAttachment>();
            Transform mapRoot = mapRootGo.transform;

            BuildTerrain(mapRoot);
            BuildTerrainSkirt(mapRoot);
            BuildStructure(mapRoot);
            BuildColumns(mapRoot, worldLayer);
            BuildArches(mapRoot, worldLayer);
            BuildRocks(mapRoot, worldLayer);
            BuildCurrents(mapRoot, hullLayer);
            BuildMines(mapRoot, worldLayer);
            WireHazards(mapRoot, hullLayer, hazardLayer);
            BuildSpires(mapRoot, worldLayer);
            BuildGrotto(mapRoot, worldLayer);
            BuildFlora(mapRoot);
            BuildDock(mapRoot, worldLayer);
            BuildStepRubble(mapRoot);
            BuildScatter(mapRoot);
            BuildJunkyard(mapRoot, worldLayer);
            BuildReeds(mapRoot);
            BuildTreasure(mapRoot, worldLayer);
            BuildAtmosphere();
            BuildFillLight(mapRoot);
            BuildPreviewUtilities();

            // Hito 6a: todo lo visible del mapa en capas del mapa (World, salvo
            // las minas en Hazard) — la cámara del gancho filtra por
            // World|Hazard|HullProxy y el vestuario en Default no se dibujaba.
            UnifyMapLayers(mapRootGo, worldLayer, hazardLayer);

            FixNonUrpMaterials(mapRootGo);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();

            clock.Stop();
            Debug.Log("OceanMapSetup: mapa generado en " + clock.Elapsed.TotalSeconds.ToString("0.0") +
                      " s. Ejecuta 'Validar escena' y recuerda aplicar los confines en Bootstrap.");

            Validate();
        }

        [MenuItem("SonarCrew/Mapa OceanMap (persona A)/2. Aplicar confines y atmósfera en Bootstrap")]
        public static void ApplyBootstrapBounds()
        {
            if (!RequireCleanScenes("OceanMapSetup/Confines")) return;

            Scene scene = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);
            GameObject submarine = GameObject.Find("Submarine");
            if (submarine == null)
            {
                Debug.LogError("OceanMapSetup: no hay un objeto 'Submarine' en Bootstrap. Abortado.");
                return;
            }

            SubmarineMotor motor = submarine.GetComponent<SubmarineMotor>();
            if (motor == null)
            {
                Debug.LogError("OceanMapSetup: falta SubmarineMotor en el proxy. Abortado.");
                return;
            }

            SerializedObject serialized = new SerializedObject(motor);
            SerializedProperty bounds = serialized.FindProperty("worldBounds");
            bounds.FindPropertyRelative("m_Center").vector3Value = PlayBounds.center;
            bounds.FindPropertyRelative("m_Extent").vector3Value = PlayBounds.extents;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            // Atmósfera del juego integrado (revisión r1): con niebla Exp2 0.02 y
            // ambiente casi negro, todo lo que no mira a la direccional se funde
            // con el fondo y no hay lectura de profundidad. Se aclara la niebla
            // (visibilidad útil ~90-110 m) y se sube el ambiente.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.013f;
            RenderSettings.fogColor = new Color(0.08f, 0.15f, 0.22f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.26f, 0.30f, 0.36f);
            RenderSettings.ambientIntensity = 1f;

            // Sombras del URP: el asset de PC trae 50 m de distancia, lo que deja
            // una costura de valor visible en la arena a 50 m del observador
            // (revisión r2). Mundo de 1350 m: sombras a 350 m.
            Object rpAsset = AssetDatabase.LoadAssetAtPath<Object>(
                "Assets/Settings/PC_RPAsset.asset");
            if (rpAsset != null)
            {
                SerializedObject rp = new SerializedObject(rpAsset);
                SerializedProperty shadowDistance = rp.FindProperty("m_ShadowDistance");
                if (shadowDistance != null && shadowDistance.intValue < 350)
                {
                    shadowDistance.intValue = 350;
                    rp.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(rpAsset);
                    AssetDatabase.SaveAssets();
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("OceanMapSetup: confines de Bootstrap actualizados a " + PlayBounds +
                      " y atmósfera aplicada (niebla 0.013, ambiente azul).");
        }

        [MenuItem("SonarCrew/Mapa OceanMap (persona A)/3. Validar escena")]
        public static void Validate()
        {
            if (!File.Exists(ScenePath))
            {
                Debug.LogError("OceanMapSetup: no existe " + ScenePath + "; genera el mapa primero.");
                return;
            }

            Scene scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            List<string> problems = ValidateScene();
            if (problems.Count == 0)
            {
                Debug.Log("OceanMapSetup: validación OK (" + RockCount + " rocas, " + ColumnCount +
                          " columnas, " + ArchCount + " arcos, " + CurrentCount + " corrientes, " +
                          MineCount + " minas).");
            }
            else
            {
                Debug.LogError("OceanMapSetup: validación con " + problems.Count + " problema(s):\n" +
                               string.Join("\n", problems));
            }
        }

        // ------------------------------------------------------------- terreno

        /// <summary>Cota del suelo de la ruta en la línea central (coordenada de diseño).</summary>
        private static float RouteFloorAt(float z)
        {
            // Pares (z, cota): bahía/paso −40, terrazas −50/−70/−90, minas −100,
            // umbral de fosa −110, meseta −140, fondo −190.
            float[,] keys =
            {
                { -300f, -40f }, { 420f, -40f },
                { 470f, -50f }, { 530f, -50f },
                { 570f, -70f }, { 620f, -70f },
                { 655f, -90f }, { 700f, -90f },
                { 735f, -100f }, { 945f, -100f },
                { 985f, -110f }, { 1030f, -110f },
                { 1065f, -140f }, { 1110f, -140f },
                { 1145f, -190f }, { 1500f, -190f }
            };
            return KeyLerp(keys, z);
        }

        /// <summary>Anchura media del corredor jugable según la Z (coordenada de diseño).
        /// Revisión r4: con niebla a 0.013 la visibilidad útil son ~100 m; para que
        /// el corredor SE VIVA desde el periscopio, las paredes tienen que existir
        /// dentro de esos 100 m: semiancho 55-90 m y flancos de 30-55 m.</summary>
        private static float CorridorHalfWidth(float z)
        {
            float[,] keys =
            {
                { -300f, 65f }, { 150f, 65f },
                { 185f, 70f }, { 400f, 70f },
                { 435f, 90f }, { 700f, 90f },
                { 735f, 120f }, { 940f, 120f },
                { 950f, 55f }, { 1048f, 55f },
                { 1092f, 38f }, { 1500f, 38f }
            };
            return KeyLerp(keys, z);
        }

        /// <summary>Anchura del flanco: distancia en la que la pared sube del suelo a la cresta.</summary>
        private static float FlankWidth(float z)
        {
            float[,] keys =
            {
                { -300f, 45f }, { 165f, 32f },
                { 405f, 32f }, { 435f, 50f },
                { 700f, 50f }, { 735f, 70f },
                { 945f, 70f }, { 975f, 30f },
                { 1500f, 30f }
            };
            return KeyLerp(keys, z);
        }

        /// <summary>Interpolación suavizada sobre una tabla (z, valor).</summary>
        private static float KeyLerp(float[,] keys, float z)
        {
            if (z <= keys[0, 0]) return keys[0, 1];
            int last = keys.GetLength(0) - 1;
            if (z >= keys[last, 0]) return keys[last, 1];
            for (int i = 0; i < last; i++)
            {
                if (z >= keys[i, 0] && z <= keys[i + 1, 0])
                {
                    float span = keys[i + 1, 0] - keys[i, 0];
                    if (span <= 0.0001f) return keys[i + 1, 1];
                    float t = (z - keys[i, 0]) / span;
                    return Mathf.Lerp(keys[i, 1], keys[i + 1, 1], Smooth01(t));
                }
            }
            return keys[last, 1];
        }

        /// <summary>Cota de cresta del terreno lejos del corredor.
        /// r11: las crestas CIERRAN el techo. El techo collider de la escena
        /// está a +15 y el casco mide ~5 m: con crestas a +14/+12/+10 el
        /// casco no cabe por encima — la única ruta es el corredor.</summary>
        private static float RidgeTop(float z)
        {
            if (z < 420f) return 14f;
            if (z < 950f) return 12f;
            return 10f;
        }

        /// <summary>Amplitud del relevo oceánico según la zona (r11). La fosa
        /// queda casi plana para no romper la plaza del tesoro.</summary>
        private static float ReliefAmp(float z)
        {
            if (z < 435f) return 7f;     // bahía y paso: arena ondulada
            if (z < 735f) return 8f;     // terrazas: lecho rugoso
            if (z < 950f) return 7f;     // campo de minas
            if (z < 1100f) return 8f;    // meseta de la fosa
            return 2f;                   // interior de la gruta del tesoro
        }

        /// <summary>
        /// Relevo ridged (r11): crestas afiladas y cuencas de fondo marino —
        /// células de ~28 m con detalle de 11 y 4,5 m. Los "planos con rampas"
        /// eran el defecto principal del mapa anterior.
        /// </summary>
        private static float RidgedRelief(float x, float z)
        {
            // R15: se revierte el ensanchado de r14 — las laderas dejaban de
            // encarar al sol y todo el mapa perdía ~40 % de luz. El "crimpado"
            // era la costura de la TEXTURA (frecuencia no tileable), ya
            // arreglada en la crevice; el relieve de 28 m era correcto.
            float r1 = 1f - Mathf.Abs(ValueNoise(x * 0.035f, z * 0.035f, 4096) * 2f - 1f);
            float r2 = 1f - Mathf.Abs(ValueNoise(x * 0.09f, z * 0.09f, 4096) * 2f - 1f);
            float n3 = ValueNoise(x * 0.13f, z * 0.13f, 4096);
            return r1 * r1 * 0.58f + r2 * r2 * 0.34f + n3 * 0.08f;   // 0 … 1
        }

        /// <summary>Altura del terreno en coordenadas de diseño (idéntico a MapPosition).</summary>
        public static float HeightAt(float x, float z)
        {
            float floor = RouteFloorAt(z);
            float halfWidth = CorridorHalfWidth(z);
            float flank = FlankWidth(z);
            float u = Mathf.InverseLerp(TerrainMinX, TerrainMaxX, x);
            float v = Mathf.InverseLerp(TerrainMinZ, TerrainMaxZ, z);

            // Revisión r2/r3: corredor sinuoso y asimétrico. El eje deriva con
            // ruido, las paredes respiran, y la bahía se ensancha al este para el
            // bosque de columnas. La fosa conserva solo un 15 % del wobble
            // (muros levemente irregulares); el eje y el portal quedan canónicos.
            float organic = 1f - Smooth01(Mathf.Clamp01((z - 900f) / 40f));
            float organicSoft = 1f - Smooth01(Mathf.Clamp01((z - 950f) / 60f)) * 0.85f;
            float axisShift = (Fbm01(0.47f, v) - 0.5f) * 50f * organic;
            float wobble = (Fbm01(0.23f, v) - 0.5f) * 60f * organicSoft;
            float eastExtra = Mathf.Max(0f, 1f - Mathf.Clamp01((z - 160f) / 100f)) * 130f;

            float xx = x - axisShift;
            float lateral = xx >= 0f
                ? Mathf.Max(0f, xx - (halfWidth + eastExtra + wobble))
                : Mathf.Max(0f, -xx - (halfWidth + wobble));
            float side = Mathf.Clamp01(lateral / flank);

            // La cresta varía con z (rompe el perfil 1D simétrico de la r2).
            float ridge = RidgeTop(z) + (Fbm01(0.31f, v) - 0.5f) * 22f;
            float y = Mathf.Lerp(floor, ridge, Smooth01(side));

            // Ruido: dunas suaves en el corredor, roca rugosa en los flancos.
            float fbm = Fbm01(u, v);
            float corridorMask = 1f - Smooth01(Mathf.Clamp01((lateral - flank * 0.35f) / (flank * 0.65f)));
            y += (fbm - 0.5f) * 2f * 4.5f * corridorMask;
            y += (fbm - 0.5f) * 2f * 9.0f * Smooth01(side);

            // Relevo oceánico ridged (r11): crestas, lomos y cuencas dentro del
            // corredor — el suelo deja de ser rampas planas.
            y += (RidgedRelief(x, z) - 0.38f) * ReliefAmp(z) * corridorMask;

            // Dique cruzado con muesca (r11, z 505-535): lomo de roca de ~9 m
            // que cruza el corredor; la muesca en x ≈ +18 baja el filo 6 m.
            // Obliga a saltarlo o enhebrar la muesca.
            if (z > 505f && z < 535f)
            {
                float s = 1f - Smooth01(Mathf.Abs(z - 520f) / 15f);
                float notch = 1f - Smooth01(Mathf.Clamp01(Mathf.Abs(x - 18f) / 14f));
                y = Mathf.Max(y, Mathf.Lerp(-49f, -41f, s) + notch * 6f);
            }

            // Pozas de la terraza 2 (r11): tres cuencas de 4 m a la entrada de
            // la terraza, para romper el piso y dar cobertura al sonar.
            CarveBowl(ref y, x, z, -14f, 592f, 10f, 4f);
            CarveBowl(ref y, x, z, 18f, 612f, 12f, 4.5f);
            CarveBowl(ref y, x, z, -30f, 575f, 9f, 3.5f);

            // Escalón dentado en la boca de la fosa (r11): el umbral de la
            // meseta gana relieve para que la bajada se lea como cornisa.
            if (z > 1030f && z < 1075f)
            {
                float t = 1f - Smooth01(Mathf.Abs(z - 1052f) / 22f);
                y += t * (RidgedRelief(x * 1.7f, z * 1.7f) - 0.4f) * 10f * corridorMask;
            }

            // Explanada del muelle y el vertedero (r12): zona plana a −140 —
            // el relieve ridged dejaba la cubierta del muelle bajo la cresta y
            // las patas en el aire; losa rígida, suelo rígido.
            {
                float padMag = new Vector2((x + 34f) / 40f, (z - 1072f) / 52f).magnitude;
                float padT = Smooth01(Mathf.Clamp01((1f - padMag) / 0.45f));
                y = Mathf.Lerp(y, -140f, padT);
            }

            // Terraza del tesoro: rellano a −185 alrededor del pedestal (0, 1150).
            float terrace = 1f - Smooth01(Mathf.Clamp01(new Vector2(x, z - TreasureZ).magnitude / 22f));
            y = Mathf.Lerp(y, Mathf.Max(y, -185f), terrace);

            // Portal de la fosa: muro sur con hueco de 26 m en x ∈ (−13, 13).
            if (z > 948f && z < 988f)
            {
                if (Mathf.Abs(x) < 13f)
                {
                    float t = Smooth01((z - 948f) / 40f);
                    y = Mathf.Min(y, Mathf.Lerp(-100f, -110f, t) + (fbm - 0.5f));
                }
                else
                {
                    y = Mathf.Max(y, -28f + (fbm - 0.5f) * 6f * Mathf.Clamp01((Mathf.Abs(x) - 13f) / 10f));
                }
            }

            // Perímetro: nunca se ve el borde del terreno.
            float edge = 0f;
            if (x < TerrainMinX + 60f) edge = Mathf.Max(edge, (TerrainMinX + 60f - x) / 60f);
            if (x > TerrainMaxX - 60f) edge = Mathf.Max(edge, (x - (TerrainMaxX - 60f)) / 60f);
            if (z < TerrainMinZ + 60f) edge = Mathf.Max(edge, (TerrainMinZ + 60f - z) / 60f);
            if (z > TerrainMaxZ - 60f) edge = Mathf.Max(edge, (z - (TerrainMaxZ - 60f)) / 60f);
            if (edge > 0f)
            {
                float wall = RidgeTop(z) + 10f + edge * 55f;
                y = Mathf.Max(y, Mathf.Lerp(y, wall, Smooth01(Mathf.Clamp01(edge * 1.4f))));
            }

            return Mathf.Clamp(y, TerrainBaseY + 1f, TerrainBaseY + TerrainSizeY);
        }

        /// <summary>Escava una poza suave de radio y profundidad dados (r11).</summary>
        private static void CarveBowl(ref float y, float x, float z,
            float cx, float cz, float radius, float depth)
        {
            float d = new Vector2(x - cx, z - cz).magnitude;
            if (d < radius)
                y -= depth * (1f - Smooth01(d / radius));
        }

        private static void BuildTerrain(Transform mapRoot)
        {
            TerrainLayer layerSand = EnsureTerrainLayer("OceanMap_TL_Arena", "tex_ocean_arena",
                new Color(0.45f, 0.44f, 0.38f), new Color(0.33f, 0.33f, 0.29f), 56f);
            TerrainLayer layerSilt = EnsureTerrainLayer("OceanMap_TL_Limo", "tex_ocean_limo",
                new Color(0.42f, 0.44f, 0.48f), new Color(0.30f, 0.32f, 0.36f), 41f);
            TerrainLayer layerRock = EnsureTerrainLayer("OceanMap_TL_Roca", "tex_ocean_roca",
                new Color(0.30f, 0.31f, 0.36f), new Color(0.20f, 0.21f, 0.26f), 72f);

            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainDataPath);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, TerrainDataPath);
            }

            data.heightmapResolution = HeightmapRes;
            data.size = new Vector3(TerrainMaxX - TerrainMinX, TerrainSizeY, TerrainMaxZ - TerrainMinZ);

            float stepX = (TerrainMaxX - TerrainMinX) / (HeightmapRes - 1);
            float stepZ = (TerrainMaxZ - TerrainMinZ) / (HeightmapRes - 1);
            float[,] heights = new float[HeightmapRes, HeightmapRes];
            float minHeight = float.MaxValue, maxHeight = float.MinValue;
            for (int iz = 0; iz < HeightmapRes; iz++)
            {
                float z = TerrainMinZ + iz * stepZ;
                for (int ix = 0; ix < HeightmapRes; ix++)
                {
                    float x = TerrainMinX + ix * stepX;
                    float y = HeightAt(x, z);
                    heights[iz, ix] = Mathf.Clamp01((y - TerrainBaseY) / TerrainSizeY);
                    if (y < minHeight) minHeight = y;
                    if (y > maxHeight) maxHeight = y;
                }
            }
            data.SetHeights(0, 0, heights);

            // Splat por pendiente y profundidad: arena en lo llano y somero, limo
            // en lo llano y profundo, roca en las paredes; jitter de fBm en los
            // umbrales y pesos normalizados a 1.
            data.terrainLayers = new[] { layerSand, layerSilt, layerRock };
            data.alphamapResolution = HeightmapRes;
            float[,,] alphamaps = new float[HeightmapRes, HeightmapRes, 3];
            for (int iz = 0; iz < HeightmapRes; iz++)
            {
                float z = TerrainMinZ + iz * stepZ;
                for (int ix = 0; ix < HeightmapRes; ix++)
                {
                    float x = TerrainMinX + ix * stepX;
                    float hL = heights[iz, Mathf.Max(0, ix - 1)];
                    float hR = heights[iz, Mathf.Min(HeightmapRes - 1, ix + 1)];
                    float hD = heights[Mathf.Max(0, iz - 1), ix];
                    float hU = heights[Mathf.Min(HeightmapRes - 1, iz + 1), ix];
                    float dx = (hR - hL) * TerrainSizeY / (2f * stepX);
                    float dz = (hU - hD) * TerrainSizeY / (2f * stepZ);
                    float slopeDeg = Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz)) * Mathf.Rad2Deg;

                    float worldY = TerrainBaseY + heights[iz, ix] * TerrainSizeY;
                    float depthT = Mathf.Clamp01((worldY + 95f) / 55f);      // −95 → 0 ; −40 → 1
                    float n = Fbm01(Mathf.InverseLerp(TerrainMinX, TerrainMaxX, x),
                                    Mathf.InverseLerp(TerrainMinZ, TerrainMaxZ, z)) - 0.5f;
                    float rockW = Smooth01(Mathf.Clamp01((slopeDeg + n * 8f - 24f) / 22f));
                    float sandW = (1f - rockW) * Mathf.Clamp01(depthT + n * 0.4f);
                    float siltW = (1f - rockW) * (1f - Mathf.Clamp01(depthT + n * 0.4f));

                    float total = sandW + siltW + rockW + 0.0001f;
                    alphamaps[iz, ix, 0] = sandW / total;
                    alphamaps[iz, ix, 1] = siltW / total;
                    alphamaps[iz, ix, 2] = rockW / total;
                }
            }
            data.SetAlphamaps(0, 0, alphamaps);
            EditorUtility.SetDirty(data);

            GameObject terrainGo = new GameObject("Terreno_Oceano");
            terrainGo.transform.SetParent(mapRoot, false);
            terrainGo.transform.localPosition = new Vector3(TerrainMinX, TerrainBaseY, TerrainMinZ);
            SetLayerRecursive(terrainGo, LayerMask.NameToLayer("World"));

            Terrain terrain = terrainGo.AddComponent<Terrain>();
            terrain.terrainData = data;
            terrain.basemapDistance = 400f;

            // El proyecto no define material de terreno por defecto y Unity caería
            // al shader de Built-in (magenta en URP): material TerrainLit de URP
            // asignado explícitamente al componente de esta escena.
            Material terrainMat = AssetDatabase.LoadAssetAtPath<Material>(
                "Packages/com.unity.render-pipelines.universal/Runtime/Materials/TerrainLit.mat");
            if (terrainMat != null) terrain.materialTemplate = terrainMat;
            else Debug.LogWarning("OceanMapSetup: no se encontró TerrainLit.mat en el paquete URP.");

            TerrainCollider collider = terrainGo.AddComponent<TerrainCollider>();
            collider.terrainData = data;

            AssetDatabase.SaveAssets();
            Debug.Log("OceanMapSetup: terreno generado (cotas " + minHeight.ToString("0") + " … " +
                      maxHeight.ToString("0") + " m).");
        }

        /// <summary>
        /// Falda del terreno (r8): anillo de malla desde el canto del heightmap
        /// hasta 30 m bajo la base, para que el mapa tenga GROSOR en las vistas
        /// de perfil. Sin ella, layout_04 mostraba el vacío bajo la malla y el
        /// canto iluminado como línea blanca sobre negro puro.
        /// </summary>
        private static void BuildTerrainSkirt(Transform mapRoot)
        {
            Material mat = EnsureMaterial("Mat_Falda_Terreno", new Color(0.15f, 0.16f, 0.19f), 0.05f);
            if (mat == null) return;
            // R9: más clara que el vacío del fondo — en r8 era invisible
            // (negro sobre negro en layout_04) y no se podía leer el grosor.
            mat.SetColor("_BaseColor", new Color(0.30f, 0.32f, 0.36f));
            mat.SetFloat("_Smoothness", 0.05f);
            mat.SetFloat("_CullMode", 0f);   // doble cara: visible desde fuera y dentro
            EditorUtility.SetDirty(mat);

            const float step = 32f;
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> triangles = new List<int>();
            float bottomY = TerrainBaseY - 30f;

            void AddEdge(bool alongX, float fixedCoord)
            {
                float from = alongX ? TerrainMinX : TerrainMinZ;
                float to = alongX ? TerrainMaxX : TerrainMaxZ;
                int prevTop = -1, prevBottom = -1;
                float u = 0f;
                for (float p = from; p <= to + 0.1f; p += step)
                {
                    float x = alongX ? p : fixedCoord;
                    float z = alongX ? fixedCoord : p;
                    float h = HeightAt(
                        Mathf.Clamp(x, TerrainMinX, TerrainMaxX),
                        Mathf.Clamp(z, TerrainMinZ, TerrainMaxZ));
                    int top = vertices.Count;
                    vertices.Add(new Vector3(x, h, z));
                    uvs.Add(new Vector2(u, 1f));
                    int bottom = vertices.Count;
                    vertices.Add(new Vector3(x, bottomY, z));
                    uvs.Add(new Vector2(u, 0f));
                    if (prevTop >= 0)
                    {
                        triangles.Add(prevTop); triangles.Add(prevBottom); triangles.Add(top);
                        triangles.Add(top); triangles.Add(prevBottom); triangles.Add(bottom);
                    }
                    prevTop = top; prevBottom = bottom;
                    u += step / 12f;
                }
            }

            AddEdge(true, TerrainMinZ);
            AddEdge(true, TerrainMaxZ);
            AddEdge(false, TerrainMinX);
            AddEdge(false, TerrainMaxX);

            Mesh mesh = new Mesh();
            mesh.name = "Falda_Terreno_Mesh";
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();

            GameObject skirtGo = new GameObject("Falda_Terreno");
            skirtGo.transform.SetParent(mapRoot, false);
            skirtGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer skirtRenderer = skirtGo.AddComponent<MeshRenderer>();
            skirtRenderer.sharedMaterial = mat;
            SetLayerRecursive(skirtGo, LayerMask.NameToLayer("World"));
        }

        /// <summary>Genera la textura tileable del terreno si no existe y su TerrainLayer.</summary>
        private static TerrainLayer EnsureTerrainLayer(string layerName, string texFileName,
            Color baseColor, Color shadowColor, float tileSize)
        {
            string texPath = MaterialFolder + "/" + texFileName + ".png";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(texPath) == null)
            {
                const int size = 256;
                Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float u = x / (float)size, v = y / (float)size;
                        float n = FbmTileable(u, v);
                        float crevice = FbmTileable(u * 3f + 13f, v * 3f + 7f);
                        float t = Mathf.Clamp01(n * 0.7f + crevice * 0.3f);
                        tex.SetPixel(x, y, Color.Lerp(shadowColor, baseColor, t));
                    }
                }
                tex.Apply();
                File.WriteAllBytes(texPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(texPath);
                TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.maxTextureSize = 256;
                importer.SaveAndReimport();
            }

            string layerPath = MaterialFolder + "/" + layerName + ".asset";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            bool created = false;
            if (layer == null)
            {
                layer = new TerrainLayer();
                created = true;
            }
            // Idempotente (r5): al regenerar la textura cambia su GUID y el
            // layer existente se quedaba apuntando a un GUID muerto, con lo que
            // el terreno renderizaba el checker blanco en las 19 capturas.
            // Se reasignan textura y tamaño SIEMPRE, no solo al crear.
            layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            layer.tileSize = new Vector2(tileSize, tileSize);
            layer.metallic = 0f;
            layer.smoothness = 0f;
            if (created) AssetDatabase.CreateAsset(layer, layerPath);
            else EditorUtility.SetDirty(layer);
            AssetDatabase.SaveAssets();
            return layer;
        }

        // ------------------------------------------------------ atmósfera

        /// <summary>
        /// Atmósfera de la escena EN SOLITARIO: la misma niebla que Bootstrap para
        /// que las capturas de Editor muestren el aspecto real del juego integrado.
        /// </summary>
        private static void BuildAtmosphere()
        {
            // Revisión r1: la niebla Exp2 0.02 y el ambiente casi negro mataban la
            // lectura de profundidad (objetos lejanos = fondo). Valores más abiertos,
            // idénticos a los que ApplyBootstrapBounds deja en el juego integrado.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.013f;
            RenderSettings.fogColor = new Color(0.08f, 0.15f, 0.22f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.26f, 0.30f, 0.36f);
            RenderSettings.ambientIntensity = 1f;
        }

        /// <summary>
        /// Luz de relleno del mapa: direccional tenue y fría que modela lo que
        /// no mira al sol (revisión r1: sin ella, media escena era negro puro).
        /// Cuelga del MapRoot y acompaña al mapa también en el juego integrado.
        /// </summary>
        private static void BuildFillLight(Transform mapRoot)
        {
            GameObject fillGo = new GameObject("Luz_Relleno");
            fillGo.transform.SetParent(mapRoot, false);
            fillGo.transform.localRotation = Quaternion.Euler(30f, 152f, 0f);
            Light fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.40f, 0.55f, 0.70f);
            fill.intensity = 0.8f;
            fill.shadows = LightShadows.None;
        }

        /// <summary>Cámara y luz apagadas para previsualizar la escena en solitario.</summary>
        private static void BuildPreviewUtilities()
        {
            GameObject camGo = new GameObject("PreviewCamera_Editor");
            camGo.transform.localPosition = new Vector3(0f, 48f, 500f);
            camGo.transform.localRotation = Quaternion.Euler(52f, 0f, 0f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.farClipPlane = 3000f;
            cam.enabled = false;

            GameObject lightGo = new GameObject("PreviewLight_Editor");
            lightGo.transform.localRotation = Quaternion.Euler(48f, -28f, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.90f, 0.94f, 1.00f);
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.8f;
            light.enabled = false;
        }

        // ------------------------------------------------------------- ruido

        private static float Smooth01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Hash determinista en [0, 1] para una celda entera.</summary>
        private static float Hash01(int x, int y)
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u + SeedU * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFu) / 65535f;
        }

        /// <summary>Ruido de valor tileable con retícula de 'period' celdas.</summary>
        private static float ValueNoise(float x, float y, int period)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            float sx = Smooth01(fx), sy = Smooth01(fy);
            int x0 = ((xi % period) + period) % period, x1 = (x0 + 1) % period;
            int y0 = ((yi % period) + period) % period, y1 = (y0 + 1) % period;
            float v00 = Hash01(x0, y0), v10 = Hash01(x1, y0);
            float v01 = Hash01(x0, y1), v11 = Hash01(x1, y1);
            return Mathf.Lerp(Mathf.Lerp(v00, v10, sx), Mathf.Lerp(v01, v11, sx), sy);
        }

        /// <summary>fBm tileable en [0, 1] sobre uv ∈ [0, 1] (texturas).</summary>
        private static float FbmTileable(float u, float v)
        {
            return ValueNoise(u * 4f, v * 4f, 4) * 0.40f
                 + ValueNoise(u * 8f, v * 8f, 8) * 0.24f
                 + ValueNoise(u * 16f, v * 16f, 16) * 0.16f
                 + ValueNoise(u * 32f, v * 32f, 32) * 0.12f
                 + ValueNoise(u * 64f, v * 64f, 64) * 0.08f;
        }

        /// <summary>fBm en [0, 1] sobre uv normalizados del mapa (alturas).</summary>
        private static float Fbm01(float u, float v)
        {
            return ValueNoise(u * 6f, v * 6f, 6) * 0.5f
                 + ValueNoise(u * 12f, v * 12f, 12) * 0.3f
                 + ValueNoise(u * 24f, v * 24f, 24) * 0.2f;
        }
    }
}
