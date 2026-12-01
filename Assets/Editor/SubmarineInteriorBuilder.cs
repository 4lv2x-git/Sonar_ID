using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Core;
using SonarCrew.Stations;
using SonarCrew.Submarine;
using SonarCrew.UI;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Genera el interior del submarino (mapa del interior, persona A): casco
    /// largo y estrecho (46,4 x 8,4 m exteriores; 45,7 x 7,65 m practicables)
    /// con la sala de máquinas en el centro y el resto de salas en fila:
    ///
    ///   Mandos (+z, proa) · Sensores · Maquinas (z = 0) · Informacion · Gancho (-z, popa)
    ///
    /// Sustituye a la maqueta en cruz del hito 2 y conserva todo su cableado:
    /// las nueve estaciones con sus prefabs, la red eléctrica, el estado de
    /// mandos, el HUD, la depuración F1-F8 y el aparejo del gancho del hito 4.
    ///
    /// El pozo del gancho queda en (0, 0): el aparejo del hito 4 captura el
    /// tesoro alineado con el origen del marco estático (el cofre se dibuja
    /// bajo el casco cuando el proxy está encima), así que la rejilla marca el
    /// punto por donde cuelga el cable en la sala de máquinas.
    ///
    /// No toca `Bootstrap.unity` ni `TagManager.asset`: la escena del interior
    /// se construye aparte, se guarda y se cierra, dejando abierta la que hubo.
    /// (La alineación de `Bootstrap` con este layout vive en `InteriorMapAlign`.)
    /// Es idempotente: cada ejecución rehace la escena y los prefabs `Station_*`.
    /// Se puede lanzar en lote con
    /// -executeMethod SonarCrew.EditorTools.SubmarineInteriorBuilder.BuildInterior
    /// </summary>
    public static class SubmarineInteriorBuilder
    {
        private const string InteriorScenePath = "Assets/Scenes/SubmarineInterior.unity";
        private const string RootName = "SubmarineInterior";
        private const string MaterialFolder = "Assets/Materials/Interior";
        private const string MetalTexPath = "Assets/Basic Metal Texture Pack/Metal Textures/metal";
        private const string PrefabFolder = "Assets/Prefabs";
        private const string SceneFolder = "Assets/Scenes";

        private const float WallThickness = 0.35f;
        private const float WallHeight = 3.2f;
        // Puertas de mamparo estrechas, de submarino: pasan 1,8 m de hueco.
        private const float DoorWidth = 1.8f;
        private const float DoorHeight = 2.6f;

        // Casco: eslora 46,4 m a lo largo del eje Z (proa en +Z), manga 8,4 m.
        // El interior practicable es 45,7 x 7,65 m (x = -3,825 a +3,825).
        private const float HullHalfWidth = 4.0f;
        private const float HullHalfLength = 23.0f;
        private const float InnerHalfWidth = HullHalfWidth - WallThickness * 0.5f;

        // Hueco del pozo del gancho en el forjado, centrado en (0, 0): por ahí
        // baja el cable y la rejilla se apoya en sus barras.
        private const float WellHalfSize = 0.9f;

        // Mamparos entre salas (con puerta en el eje). Las salas quedan:
        // Mandos [16, 23] · Sensores [8, 16] · Maquinas [-8, 8] ·
        // Informacion [-16, -8] · Gancho [-23, -16].
        private const float BulkheadMandosZ = 16f;
        private const float BulkheadSensoresZ = 8f;
        private const float BulkheadInformacionZ = -8f;
        private const float BulkheadGanchoZ = -16f;

        // Hito 4: el gancho arranca justo debajo del forjado (ocupa y = -1 a 0)
        // y cuelga del pozo central (0, 0) de la sala de máquinas.
        private const float HookDropBelowFloor = -1.05f;
        private const float HookMaxDepth = 7.5f;
        private const float HookWinchSpeed = 2.5f;
        private const float HookCaptureRadius = 1.2f;

        /// <summary>Vista fija del gancho: en el casco, a un lado del cable.</summary>
        private static readonly Vector3 HookCameraOffset = new Vector3(0.55f, -1.3f, 0.55f);

        /// <summary>Punto al que mira la cámara del gancho (marco del gancho).</summary>
        private static readonly Vector3 HookCameraTarget = new Vector3(0f, -4.95f, 0f);

        private enum StationKind
        {
            Wheel,
            Levers,
            Periscope,
            Sonar,
            Sensors,
            Engine,
            Power,
            Map,
            Grapple
        }

        private sealed class Palette
        {
            public Material Wall;
            public Material Body;
            public Material Accent;
            public Material Screen;
            public Material Well;
            public Material Paper;
            public Material Rust;
        }

        private sealed class RoomSpec
        {
            public HullZone Id;
            public string NodeName;
            public string DisplayName;
            public Vector2 Center;
            public Vector2 Size;
            public Color LightColor;
            public bool DependsOnPower = true;

            /// <summary>Luces extra de la sala (x, z) locales al nodo, además de la central.</summary>
            public Vector2[] ExtraLights = new Vector2[0];
        }

        private sealed class StationSpec
        {
            public StationKind Kind;
            public HullZone Room;
            public Vector3 Position;
            public float Yaw;
        }

        [MenuItem("SonarCrew/Mapa interior (persona A)/1. Reconstruir SubmarineInterior", false, 20)]
        public static void BuildInterior()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Mapa interior] Sal del modo Play antes de reconstruir el interior.");
                return;
            }

            EnsureFolder(SceneFolder);
            EnsureFolder(MaterialFolder);
            EnsureFolder(PrefabFolder);

            Palette palette = BuildPalette();
            Dictionary<StationKind, GameObject> prefabs = BuildStationPrefabs(palette);

            Scene previousScene = SceneManager.GetActiveScene();
            bool additively = !string.IsNullOrEmpty(previousScene.path);

            if (!additively && !Application.isBatchMode)
            {
                Debug.LogWarning("[Mapa interior] La escena abierta no está guardada. Abre una escena guardada " +
                                 "(por ejemplo Bootstrap) y vuelve a lanzar el comando.");
                return;
            }

            // Con una escena guardada abierta el interior se construye aparte y no
            // se toca lo que hubiera; en lote no hay escena que preservar.
            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                additively ? NewSceneMode.Additive : NewSceneMode.Single);

            SceneManager.SetActiveScene(scene);

            try
            {
                GameObject root = new GameObject(RootName);
                Transform structure = CreateChild(root.transform, "Estructura");
                Transform roomsRoot = CreateChild(root.transform, "Salas");
                Transform systems = CreateChild(root.transform, "Sistemas");

                BuildHull(structure, palette);
                BuildRooms(roomsRoot, root.transform, palette, prefabs);
                PowerSystem powerSystem = BuildSystems(systems, palette);
                WireEngineRoom(roomsRoot, systems, powerSystem);

                // Paso 2: vestimenta (paneles, tuberías, luminarias, medidores
                // y props de terceros) sobre la estructura validada del paso 1.
                InteriorMapDressing.Apply(root.transform);

                if (!EditorSceneManager.SaveScene(scene, InteriorScenePath))
                    Debug.LogError("[Mapa interior] No se pudo guardar " + InteriorScenePath);
            }
            finally
            {
                if (additively)
                {
                    EditorSceneManager.CloseScene(scene, true);
                    if (previousScene.IsValid())
                        SceneManager.SetActiveScene(previousScene);
                }
            }

            AssetDatabase.SaveAssets();
            EnsureSceneInBuildSettings(InteriorScenePath);

            Debug.Log("[Mapa interior] SubmarineInterior reconstruida: casco de 46,4 x 8,4 m (util 45,7 x 7,65), 5 salas en fila " +
                      "(maquinas en el centro), 9 estaciones, red electrica, pozo del gancho en (0, 0) y HUD " +
                      "instalado en runtime. GameFlow la carga de forma aditiva. " +
                      "Prueba con F1-F5 (daño grave por sala), F6 (reparar), F7 (red) y F8 (avería eléctrica).");
        }

        /// <summary>
        /// Deja la escena del interior en Build Settings (sin tocar el resto de
        /// entradas) para que GameFlow pueda cargarla de forma aditiva.
        /// </summary>
        private static void EnsureSceneInBuildSettings(string scenePath)
        {
            AssetDatabase.ImportAsset(scenePath);
            GUID guid = AssetDatabase.GUIDFromAssetPath(scenePath);
            if (guid.Empty())
            {
                Debug.LogWarning("[Mapa interior] No se pudo obtener el GUID de " + scenePath);
                return;
            }

            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene.path == scenePath) return;
            }

            EditorBuildSettingsScene[] current = EditorBuildSettings.scenes;
            EditorBuildSettingsScene[] updated = new EditorBuildSettingsScene[current.Length + 1];
            current.CopyTo(updated, 0);
            updated[current.Length] = new EditorBuildSettingsScene(scenePath, true);
            EditorBuildSettings.scenes = updated;
            Debug.Log("[Mapa interior] " + scenePath + " añadida a Build Settings.");
        }

        /// <summary>Abre la escena del interior para inspeccionarla.</summary>
        [MenuItem("SonarCrew/Mapa interior (persona A)/Abrir SubmarineInterior", false, 25)]
        public static void OpenInterior()
        {
            if (!System.IO.File.Exists(InteriorScenePath))
            {
                Debug.LogWarning("[Mapa interior] Todavía no existe " + InteriorScenePath + ". Reconstrúyela primero.");
                return;
            }

            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(InteriorScenePath, OpenSceneMode.Additive);
        }

        // ---------------------------------------------------------------- casco

        /// <summary>
        /// Casco cerrado y autocontenido: forjado, costados, testeros, mamparos
        /// con puerta, techo y el pozo del gancho. La escena ya no depende del
        /// suelo de pruebas de `Bootstrap` (la limpieza de esos placeholders
        /// está en `InteriorMapAlign`).
        /// </summary>
        private static void BuildHull(Transform parent, Palette palette)
        {
            // Forjado: y = -1 a 0, mismo canto que tenía el placeholder del hito 0.
            // Se construye en cuatro piezas para dejar el hueco del pozo del
            // gancho en (0, 0); la rejilla de `BuildHookWell` lo cubre.
            float inner = WellHalfSize;
            float outerX = HullHalfWidth + WallThickness * 0.5f;
            float outerZ = HullHalfLength + WallThickness * 0.5f;
            CreateBox(parent, "ForjadoNorte", new Vector3(0f, -0.5f, (inner + outerZ) * 0.5f),
                new Vector3(HullHalfWidth * 2f + WallThickness, 1f, outerZ - inner), Quaternion.identity, palette.Wall);
            CreateBox(parent, "ForjadoSur", new Vector3(0f, -0.5f, (-inner - outerZ) * 0.5f),
                new Vector3(HullHalfWidth * 2f + WallThickness, 1f, outerZ - inner), Quaternion.identity, palette.Wall);
            CreateBox(parent, "ForjadoEste", new Vector3((inner + outerX) * 0.5f, -0.5f, 0f),
                new Vector3(outerX - inner, 1f, inner * 2f), Quaternion.identity, palette.Wall);
            CreateBox(parent, "ForjadoOeste", new Vector3((-inner - outerX) * 0.5f, -0.5f, 0f),
                new Vector3(outerX - inner, 1f, inner * 2f), Quaternion.identity, palette.Wall);

            // Costados largos y testeros: el casco es un prisma de 46 x 8,7 m.
            BuildWallBlock(parent, "CascoBabor", true, -HullHalfWidth,
                -HullHalfLength - WallThickness * 0.5f, HullHalfLength + WallThickness * 0.5f, palette.Wall);
            BuildWallBlock(parent, "CascoEstribor", true, HullHalfWidth,
                -HullHalfLength - WallThickness * 0.5f, HullHalfLength + WallThickness * 0.5f, palette.Wall);
            BuildWallBlock(parent, "CascoProa", false, HullHalfLength,
                -HullHalfWidth - WallThickness * 0.5f, HullHalfWidth + WallThickness * 0.5f, palette.Wall);
            BuildWallBlock(parent, "CascoPopa", false, -HullHalfLength,
                -HullHalfWidth - WallThickness * 0.5f, HullHalfWidth + WallThickness * 0.5f, palette.Wall);

            // Mamparos de sala con puerta en el eje del casco.
            BuildSegmentedWall(parent, "Mamparo_Mandos_Sensores", false, BulkheadMandosZ,
                -InnerHalfWidth, InnerHalfWidth, new[] { 0f }, palette.Wall);
            BuildSegmentedWall(parent, "Mamparo_Sensores_Maquinas", false, BulkheadSensoresZ,
                -InnerHalfWidth, InnerHalfWidth, new[] { 0f }, palette.Wall);
            BuildSegmentedWall(parent, "Mamparo_Maquinas_Informacion", false, BulkheadInformacionZ,
                -InnerHalfWidth, InnerHalfWidth, new[] { 0f }, palette.Wall);
            BuildSegmentedWall(parent, "Mamparo_Informacion_Gancho", false, BulkheadGanchoZ,
                -InnerHalfWidth, InnerHalfWidth, new[] { 0f }, palette.Wall);

            CreateBox(parent, "Techo", new Vector3(0f, WallHeight + 0.1f, 0f),
                new Vector3(HullHalfWidth * 2f + WallThickness, 0.2f, HullHalfLength * 2f + WallThickness),
                Quaternion.identity, palette.Wall);

            BuildHookWell(parent, palette);

            // Toda la estructura es capa Interior: el sónar, el gancho y la sonda
            // de terreno la excluyen por máscara (AGENTS §3.1).
            ApplyInteriorLayer(parent);
        }

        /// <summary>
        /// Pozo del gancho en (0, 0): el forjado tiene aquí su hueco (las cuatro
        /// piezas de `BuildHull` dejan libre 1,8 x 1,8 m). Bajo la rejilla se
        /// ve el faldón oscuro del pozo y el cable del aparejo del hito 4
        /// descendiendo; las barras de la rejilla sostienen al tripulante.
        /// </summary>
        private static void BuildHookWell(Transform parent, Palette palette)
        {
            Transform well = CreateChild(parent, "PozoGancho");

            // Faldón del pozo: tubo oscuro que cierra el hueco hasta bajo el
            // forjado. Solo visual: los colliders se retiran.
            float shaftTop = 0.03f;
            float shaftBottom = -1.3f;
            float shaftHeight = shaftTop - shaftBottom;
            float shaftCenterY = (shaftTop + shaftBottom) * 0.5f;
            CreateBox(well, "FaldonNorte", new Vector3(0f, shaftCenterY, WellHalfSize + 0.05f),
                new Vector3(WellHalfSize * 2f + 0.2f, shaftHeight, 0.1f), Quaternion.identity, palette.Well);
            CreateBox(well, "FaldonSur", new Vector3(0f, shaftCenterY, -WellHalfSize - 0.05f),
                new Vector3(WellHalfSize * 2f + 0.2f, shaftHeight, 0.1f), Quaternion.identity, palette.Well);
            CreateBox(well, "FaldonEste", new Vector3(WellHalfSize + 0.05f, shaftCenterY, 0f),
                new Vector3(0.1f, shaftHeight, WellHalfSize * 2f), Quaternion.identity, palette.Well);
            CreateBox(well, "FaldonOeste", new Vector3(-WellHalfSize - 0.05f, shaftCenterY, 0f),
                new Vector3(0.1f, shaftHeight, WellHalfSize * 2f), Quaternion.identity, palette.Well);
            foreach (Collider collider in well.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);

            // Rejilla: siete barras a ras del forjado que sostienen al tripulante
            // (conservan su collider) y dejan ver el pozo entre hueco y hueco.
            for (int i = 0; i < 7; i++)
            {
                float z = -WellHalfSize + 0.18f + i * 0.24f;
                CreateBox(well, "Barra" + (i + 1), new Vector3(0f, 0.01f, z),
                    new Vector3(WellHalfSize * 2f, 0.06f, 0.06f), Quaternion.identity, palette.Well);
            }

            // Marco del pozo a ras de suelo: óxido; en bronce leía "claro".
            CreateBox(well, "MarcoNorte", new Vector3(0f, 0.015f, WellHalfSize + 0.1f),
                new Vector3(WellHalfSize * 2f + 0.4f, 0.06f, 0.2f), Quaternion.identity, palette.Rust);
            CreateBox(well, "MarcoSur", new Vector3(0f, 0.015f, -WellHalfSize - 0.1f),
                new Vector3(WellHalfSize * 2f + 0.4f, 0.06f, 0.2f), Quaternion.identity, palette.Rust);
            CreateBox(well, "MarcoEste", new Vector3(WellHalfSize + 0.1f, 0.015f, 0f),
                new Vector3(0.2f, 0.06f, WellHalfSize * 2f), Quaternion.identity, palette.Rust);
            CreateBox(well, "MarcoOeste", new Vector3(-WellHalfSize - 0.1f, 0.015f, 0f),
                new Vector3(0.2f, 0.06f, WellHalfSize * 2f), Quaternion.identity, palette.Rust);
        }

        private static void ApplyInteriorLayer(Transform parent)
        {
            int layer = LayerMask.NameToLayer("Interior");
            if (layer < 0)
            {
                Debug.LogWarning("[Mapa interior] No existe la capa 'Interior'; la estructura queda en Default.");
                return;
            }

            foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = layer;
        }

        /// <summary>Muro recto con huecos de puerta: tramos de pared y dinteles.</summary>
        private static void BuildSegmentedWall(Transform parent, string name, bool alongZ, float fixedCoord,
            float from, float to, float[] doorCenters, Material material)
        {
            List<Vector2> gaps = new List<Vector2>();
            if (doorCenters != null)
            {
                foreach (float center in doorCenters)
                    gaps.Add(new Vector2(center - DoorWidth * 0.5f, center + DoorWidth * 0.5f));
            }
            gaps.Sort((a, b) => a.x.CompareTo(b.x));

            int index = 0;
            float cursor = from;
            foreach (Vector2 gap in gaps)
            {
                if (gap.x > cursor + 0.01f)
                    BuildWallBlock(parent, name + "_" + index++, alongZ, fixedCoord, cursor, gap.x, material);

                BuildLintel(parent, name + "_Dintel" + index, alongZ, fixedCoord, gap.x, gap.y, material);
                cursor = Mathf.Max(cursor, gap.y);
            }

            if (to > cursor + 0.01f)
                BuildWallBlock(parent, name + "_" + index, alongZ, fixedCoord, cursor, to, material);
        }

        private static void BuildWallBlock(Transform parent, string name, bool alongZ, float fixedCoord,
            float from, float to, Material material)
        {
            float length = to - from;
            if (length <= 0.01f) return;

            Vector3 size = alongZ
                ? new Vector3(WallThickness, WallHeight, length)
                : new Vector3(length, WallHeight, WallThickness);
            Vector3 center = alongZ
                ? new Vector3(fixedCoord, WallHeight * 0.5f, (from + to) * 0.5f)
                : new Vector3((from + to) * 0.5f, WallHeight * 0.5f, fixedCoord);

            CreateBox(parent, name, center, size, Quaternion.identity, material);
        }

        private static void BuildLintel(Transform parent, string name, bool alongZ, float fixedCoord,
            float from, float to, Material material)
        {
            float length = to - from;
            float height = WallHeight - DoorHeight;
            if (length <= 0.01f || height <= 0.01f) return;

            Vector3 size = alongZ
                ? new Vector3(WallThickness, height, length)
                : new Vector3(length, height, WallThickness);
            Vector3 center = alongZ
                ? new Vector3(fixedCoord, DoorHeight + height * 0.5f, (from + to) * 0.5f)
                : new Vector3((from + to) * 0.5f, DoorHeight + height * 0.5f, fixedCoord);

            CreateBox(parent, name, center, size, Quaternion.identity, material);
        }

        // --------------------------------------------------------------- salas

        private static void BuildRooms(Transform roomsRoot, Transform hullRoot, Palette palette,
            Dictionary<StationKind, GameObject> prefabs)
        {
            foreach (RoomSpec room in BuildRoomSpecs())
            {
                GameObject roomNode = new GameObject(room.NodeName);
                roomNode.transform.SetParent(roomsRoot, false);
                roomNode.transform.localPosition = new Vector3(room.Center.x, 0f, room.Center.y);

                HullRoom zone = roomNode.AddComponent<HullRoom>();
                SetEnumField(zone, "zone", (int)room.Id);
                SetStringField(zone, "displayName", room.DisplayName);
                SetBoolField(zone, "dependsOnPower", room.DependsOnPower);

                BoxCollider bounds = roomNode.AddComponent<BoxCollider>();
                bounds.isTrigger = true;
                bounds.center = new Vector3(0f, WallHeight * 0.5f, 0f);
                bounds.size = new Vector3(room.Size.x, WallHeight, room.Size.y);

                BuildRoomLights(roomNode.transform, room);

                foreach (StationSpec spec in BuildStationSpecs())
                {
                    if (spec.Room != room.Id) continue;
                    if (!prefabs.TryGetValue(spec.Kind, out GameObject prefab)) continue;
                    InstantiateStation(spec, prefab, roomNode.transform, hullRoot);
                }
            }
        }

        private static void BuildRoomLights(Transform roomNode, RoomSpec room)
        {
            CreateRoomLight(roomNode, "Luz", Vector2.zero, room.LightColor);
            for (int i = 0; i < room.ExtraLights.Length; i++)
                CreateRoomLight(roomNode, "Luz" + (i + 2), room.ExtraLights[i], room.LightColor);
        }

        private static void CreateRoomLight(Transform roomNode, string name, Vector2 offset, Color color)
        {
            GameObject lightObject = new GameObject(name);
            lightObject.transform.SetParent(roomNode, false);
            lightObject.transform.localPosition = new Vector3(offset.x, WallHeight - 0.3f, offset.y);

            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 14f;
            light.intensity = 3.0f;
            light.color = color;
            light.shadows = LightShadows.None;
        }

        /// <summary>
        /// Salas en fila de proa (+Z) a popa (-Z), con la sala de máquinas en el
        /// centro exacto del casco. Los centros de sala coinciden con el orden de
        /// los volúmenes `HullZone` del proxy (alineados por `InteriorMapAlign`).
        /// </summary>
        private static List<RoomSpec> BuildRoomSpecs()
        {
            return new List<RoomSpec>
            {
                new RoomSpec
                {
                    Id = HullZone.Mandos, NodeName = "Sala_Mandos", DisplayName = "Sala de mandos",
                    Center = new Vector2(0f, 19.5f), Size = new Vector2(InnerHalfWidth * 2f, 7f),
                    LightColor = new Color(1f, 0.85f, 0.58f)
                },
                new RoomSpec
                {
                    Id = HullZone.Sensores, NodeName = "Sala_Sensores", DisplayName = "Sala de sensores",
                    Center = new Vector2(0f, 12f), Size = new Vector2(InnerHalfWidth * 2f, 8f),
                    LightColor = new Color(0.55f, 0.82f, 1f)
                },
                new RoomSpec
                {
                    Id = HullZone.Maquinas, NodeName = "Sala_Maquinas", DisplayName = "Sala de máquinas",
                    Center = new Vector2(0f, 0f), Size = new Vector2(InnerHalfWidth * 2f, 16f),
                    LightColor = new Color(1f, 0.68f, 0.38f),
                    // Sala central y más larga: tres puntos de luz.
                    ExtraLights = new[] { new Vector2(0f, 5f), new Vector2(0f, -5f) }
                },
                new RoomSpec
                {
                    Id = HullZone.Informacion, NodeName = "Sala_Informacion", DisplayName = "Sala de información y documentación",
                    Center = new Vector2(0f, -12f), Size = new Vector2(InnerHalfWidth * 2f, 8f),
                    LightColor = new Color(0.62f, 1f, 0.72f)
                },
                new RoomSpec
                {
                    Id = HullZone.Gancho, NodeName = "Sala_Gancho", DisplayName = "Sala del gancho recolector",
                    Center = new Vector2(0f, -19.5f), Size = new Vector2(InnerHalfWidth * 2f, 7f),
                    LightColor = new Color(1f, 0.58f, 0.68f)
                }
            };
        }

        private static List<StationSpec> BuildStationSpecs()
        {
            return new List<StationSpec>
            {
                // Sala de mandos (proa): timón y palancas contra el testero, el
                // tripulante mirando a proa; periscopio en el eje, tras la puerta.
                new StationSpec { Kind = StationKind.Wheel, Room = HullZone.Mandos, Position = new Vector3(-1.5f, 0f, 21.4f), Yaw = 0f },
                new StationSpec { Kind = StationKind.Levers, Room = HullZone.Mandos, Position = new Vector3(1.5f, 0f, 21.4f), Yaw = 0f },
                new StationSpec { Kind = StationKind.Periscope, Room = HullZone.Mandos, Position = new Vector3(0f, 0f, 18f), Yaw = 0f },
                // Sala de sensores: sónar en el eje, con la pantalla hacia la
                // puerta sur (la de máquinas), que es por donde se entra.
                new StationSpec { Kind = StationKind.Sonar, Room = HullZone.Sensores, Position = new Vector3(0f, 0f, 12.8f), Yaw = 180f },
                // Sala de máquinas: motor a babor (deja libre el cuadrado de
                // aparición de los 4 tripulantes) y cuadro eléctrico a estribor,
                // con su frente hacia la sala (yaw 270: contra el casco de
                // estribor, mirando a babor).
                new StationSpec { Kind = StationKind.Engine, Room = HullZone.Maquinas, Position = new Vector3(-2.2f, 0f, 4.2f), Yaw = 90f },
                new StationSpec { Kind = StationKind.Power, Room = HullZone.Maquinas, Position = new Vector3(3.6f, 0f, 5f), Yaw = 270f },
                // Sala de información: mapa en el eje y sensores contra babor.
                new StationSpec { Kind = StationKind.Map, Room = HullZone.Informacion, Position = new Vector3(0f, 0f, -11.5f), Yaw = 0f },
                new StationSpec { Kind = StationKind.Sensors, Room = HullZone.Informacion, Position = new Vector3(-3.6f, 0f, -14f), Yaw = 90f },
                // Sala del gancho (popa): cabestrante contra el testero de popa.
                new StationSpec { Kind = StationKind.Grapple, Room = HullZone.Gancho, Position = new Vector3(0f, 0f, -21.6f), Yaw = 0f }
            };
        }

        private static void InstantiateStation(StationSpec spec, GameObject prefab, Transform roomNode,
            Transform hullRoot)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, roomNode);
            instance.transform.position = spec.Position;
            instance.transform.rotation = Quaternion.Euler(0f, spec.Yaw, 0f);
            instance.name = "Estacion_" + spec.Kind;

            SensorStation sensor = instance.GetComponent<SensorStation>();
            if (sensor != null)
                SetObjectField(sensor, "referencePoint", hullRoot);
        }

        // ------------------------------------------------------------- sistemas

        private static PowerSystem BuildSystems(Transform systems, Palette palette)
        {
            GameObject powerObject = new GameObject("RedElectrica");
            powerObject.transform.SetParent(systems, false);
            PowerSystem powerSystem = powerObject.AddComponent<PowerSystem>();

            GameObject controlsObject = new GameObject("MandosSubmarino");
            controlsObject.transform.SetParent(systems, false);
            SubmarineControlState controls = controlsObject.AddComponent<SubmarineControlState>();
            // El motor arranca en marcha para no bloquear el pilotaje del hito 1;
            // la estación de motor de la sala de máquinas lo para y lo vuelve a arrancar.
            SetBoolField(controls, "engineRunningAtStart", true);

            GameObject hudObject = new GameObject("InstaladorHUD");
            hudObject.transform.SetParent(systems, false);
            hudObject.AddComponent<StationHudInstaller>();

            // Hito 4: el gancho es equipo del casco y cuelga por debajo del forjado,
            // en el marco estático del interior (nunca de un transform móvil).
            BuildGrappleRig(systems, palette);

            return powerSystem;
        }

        /// <summary>
        /// Gancho del hito 4: cable, punta y cámara fija por debajo del pozo
        /// central de la sala de máquinas. La estación de la sala del gancho (en
        /// popa) lo acciona en remoto y cede su vista al ocupante, igual que el
        /// periscopio. El aparejo se queda en el (0, 0) del marco estático: ahí
        /// es donde el mundo dibujado coloca el tesoro cuando el proxy pasa sobre
        /// él, así que no se puede mover a la sala de popa con la estación.
        /// </summary>
        private static void BuildGrappleRig(Transform systems, Palette palette)
        {
            GameObject rig = new GameObject("GanchoRecolector");
            rig.transform.SetParent(systems, false);
            rig.transform.localPosition = new Vector3(0f, HookDropBelowFloor, 0f);
            GrappleHook hook = rig.AddComponent<GrappleHook>();

            GameObject cable = CreateBox(rig.transform, "Cable", new Vector3(0f, -HookMaxDepth * 0.5f, 0f),
                new Vector3(0.1f, HookMaxDepth, 0.1f), Quaternion.identity, palette.Accent);

            GameObject head = new GameObject("Punta");
            head.transform.SetParent(rig.transform, false);
            head.transform.localPosition = new Vector3(0f, -HookMaxDepth, 0f);
            CreateBox(head.transform, "Garfio", new Vector3(0f, -0.05f, 0f), new Vector3(0.45f, 0.3f, 0.45f), Quaternion.identity, palette.Body);
            CreateBox(head.transform, "PuaA", new Vector3(-0.28f, -0.32f, 0f), new Vector3(0.08f, 0.32f, 0.08f), Quaternion.Euler(0f, 0f, -25f), palette.Accent);
            CreateBox(head.transform, "PuaB", new Vector3(0.28f, -0.32f, 0f), new Vector3(0.08f, 0.32f, 0.08f), Quaternion.Euler(0f, 0f, 25f), palette.Accent);

            // Vista fija bajo el casco: muestra el cable, la punta y el fondo. No la
            // mueve el jugador; solo se enciende mientras ocupa la estación.
            GameObject cameraObject = new GameObject("CamaraGancho", typeof(Camera));
            cameraObject.transform.SetParent(rig.transform, false);
            cameraObject.transform.localPosition = HookCameraOffset;
            cameraObject.transform.LookAt(rig.transform.TransformPoint(HookCameraTarget));
            Camera viewCamera = cameraObject.GetComponent<Camera>();
            viewCamera.enabled = false;
            viewCamera.fieldOfView = 70f;
            viewCamera.nearClipPlane = 0.05f;
            viewCamera.farClipPlane = 120f;

            // El gancho no es física: los primitivos traen collider y no debe chocar.
            foreach (Collider collider in rig.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);

            // Capa del casco: su propia cámara la dibuja y el sónar la ignora.
            int hullLayer = LayerMask.NameToLayer("HullProxy");
            if (hullLayer >= 0)
            {
                foreach (Transform child in rig.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = hullLayer;
            }

            SerializedObject serialized = new SerializedObject(hook);
            serialized.FindProperty("cable").objectReferenceValue = cable.transform;
            serialized.FindProperty("hookHead").objectReferenceValue = head.transform;
            serialized.FindProperty("viewCamera").objectReferenceValue = viewCamera;
            serialized.FindProperty("maxDepth").floatValue = HookMaxDepth;
            serialized.FindProperty("winchSpeed").floatValue = HookWinchSpeed;
            serialized.FindProperty("captureRadius").floatValue = HookCaptureRadius;
            SetLayerMask(serialized, "worldMask", new[] { "World", "Hazard", "HullProxy" });
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Escribe una máscara de capas por nombre (el campo se serializa como m_Bits).</summary>
        private static void SetLayerMask(SerializedObject serialized, string fieldName, string[] layerNames)
        {
            SerializedProperty property = serialized.FindProperty(fieldName + ".m_Bits") ?? serialized.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogWarning("[Mapa interior] Máscara no encontrada: " + fieldName);
                return;
            }

            int mask = 0;
            foreach (string layerName in layerNames)
            {
                int layer = LayerMask.NameToLayer(layerName);
                if (layer >= 0) mask |= 1 << layer;
            }
            property.intValue = mask;
        }

        private static void WireEngineRoom(Transform roomsRoot, Transform systems, PowerSystem powerSystem)
        {
            Transform engineRoom = roomsRoot.Find("Sala_Maquinas");
            if (engineRoom == null)
            {
                Debug.LogWarning("[Mapa interior] No se encontró la sala de máquinas para cablear el fallo 50/50.");
                return;
            }

            EngineStation engineStation = engineRoom.GetComponentInChildren<EngineStation>(true);
            if (engineStation == null)
                Debug.LogWarning("[Mapa interior] La sala de máquinas no tiene estación de motor.");

            EngineRoomFailure failure = engineRoom.GetComponent<EngineRoomFailure>();
            if (failure == null)
                failure = engineRoom.gameObject.AddComponent<EngineRoomFailure>();

            SetObjectField(failure, "engineStation", engineStation);
            SetObjectField(failure, "powerSystem", powerSystem);

            GameObject debugObject = new GameObject("DepuracionHito2");
            debugObject.transform.SetParent(systems, false);
            InteriorDebugControls debug = debugObject.AddComponent<InteriorDebugControls>();

            SerializedObject serialized = new SerializedObject(debug);
            SerializedProperty zones = serialized.FindProperty("zones");
            zones.arraySize = 5;
            for (int i = 0; i < 5; i++)
                zones.GetArrayElementAtIndex(i).objectReferenceValue = FindRoom(engineRoom.parent, (HullZone)i);
            serialized.FindProperty("powerSystem").objectReferenceValue = powerSystem;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static HullRoom FindRoom(Transform roomsRoot, HullZone zone)
        {
            foreach (HullRoom room in roomsRoot.GetComponentsInChildren<HullRoom>(true))
            {
                if (room.Zone == zone) return room;
            }
            return null;
        }

        // ----------------------------------------------------------- estaciones

        private static Dictionary<StationKind, GameObject> BuildStationPrefabs(Palette palette)
        {
            Dictionary<StationKind, GameObject> prefabs = new Dictionary<StationKind, GameObject>();

            foreach (StationKind kind in BuildStationKinds())
            {
                EnsureFolder(PrefabFolder);
                GameObject prototype = BuildStationPrototype(kind, palette);
                string path = PrefabFolder + "/Station_" + kind + ".prefab";

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(prototype, path);
                Object.DestroyImmediate(prototype);

                if (prefab == null)
                    Debug.LogError("[Mapa interior] No se pudo guardar el prefab " + path);
                else
                    prefabs[kind] = prefab;
            }

            return prefabs;
        }

        private static IEnumerable<StationKind> BuildStationKinds()
        {
            yield return StationKind.Wheel;
            yield return StationKind.Levers;
            yield return StationKind.Periscope;
            yield return StationKind.Sonar;
            yield return StationKind.Sensors;
            yield return StationKind.Engine;
            yield return StationKind.Power;
            yield return StationKind.Map;
            yield return StationKind.Grapple;
        }

        private static GameObject BuildStationPrototype(StationKind kind, Palette palette)
        {
            switch (kind)
            {
                case StationKind.Wheel: return BuildWheel(palette);
                case StationKind.Levers: return BuildLevers(palette);
                case StationKind.Periscope: return BuildPeriscope(palette);
                case StationKind.Sonar: return BuildSonar(palette);
                case StationKind.Sensors: return BuildSensors(palette);
                case StationKind.Engine: return BuildEngine(palette);
                case StationKind.Power: return BuildPower(palette);
                case StationKind.Map: return BuildMap(palette);
                default: return BuildGrapple(palette);
            }
        }

        private static GameObject BuildWheel(Palette palette)
        {
            GameObject root = NewStationRoot("Station_Wheel");
            WheelStation station = root.AddComponent<WheelStation>();
            SetStringField(station, "stationName", "Timón");

            CreateBox(root.transform, "Pedestal", new Vector3(0f, 0.55f, 0f), new Vector3(0.7f, 1.1f, 0.5f), Quaternion.identity, palette.Body);
            CreateBox(root.transform, "Consola", new Vector3(0f, 1.05f, 0.28f), new Vector3(0.8f, 0.16f, 0.24f), Quaternion.identity, palette.Accent);

            GameObject wheel = new GameObject("Volante");
            wheel.transform.SetParent(root.transform, false);
            wheel.transform.localPosition = new Vector3(0f, 1.32f, 0.3f);
            CreateCylinder(wheel.transform, "Disco", Vector3.zero, new Vector3(0.8f, 0.05f, 0.8f), new Quaternion(0.7071f, 0f, 0f, 0.7071f), palette.Accent);
            // Radios a ambas caras del disco (si van al centro del canto, el
            // disco de 0,1 m se los come y el timón no se lee como rueda).
            CreateBox(wheel.transform, "RadioV_Trasero", new Vector3(0f, 0f, -0.06f), new Vector3(0.06f, 0.8f, 0.06f), Quaternion.identity, palette.Body);
            CreateBox(wheel.transform, "RadioH_Trasero", new Vector3(0f, 0f, -0.06f), new Vector3(0.8f, 0.06f, 0.06f), Quaternion.identity, palette.Body);
            CreateBox(wheel.transform, "RadioV_Frontal", new Vector3(0f, 0f, 0.06f), new Vector3(0.06f, 0.8f, 0.06f), Quaternion.identity, palette.Body);
            CreateBox(wheel.transform, "RadioH_Frontal", new Vector3(0f, 0f, 0.06f), new Vector3(0.8f, 0.06f, 0.06f), Quaternion.identity, palette.Body);
            CreateCylinder(wheel.transform, "Maza_Trasera", new Vector3(0f, 0f, -0.09f), new Vector3(0.16f, 0.06f, 0.16f), new Quaternion(0.7071f, 0f, 0f, 0.7071f), palette.Body);
            CreateCylinder(wheel.transform, "Maza_Frontal", new Vector3(0f, 0f, 0.09f), new Vector3(0.16f, 0.06f, 0.16f), new Quaternion(0.7071f, 0f, 0f, 0.7071f), palette.Body);

            SetObjectField(station, "wheelVisual", wheel.transform);
            return root;
        }

        private static GameObject BuildLevers(Palette palette)
        {
            GameObject root = NewStationRoot("Station_Levers");
            LeversStation station = root.AddComponent<LeversStation>();
            SetStringField(station, "stationName", "Palancas");

            CreateBox(root.transform, "Base", new Vector3(0f, 0.5f, 0f), new Vector3(1.2f, 1f, 0.55f), Quaternion.identity, palette.Body);
            CreateBox(root.transform, "Panel", new Vector3(0f, 1.02f, 0.16f), new Vector3(1.1f, 0.08f, 0.3f), Quaternion.identity, palette.Accent);

            GameObject throttle = new GameObject("PalancaAvance");
            throttle.transform.SetParent(root.transform, false);
            throttle.transform.localPosition = new Vector3(-0.28f, 1.04f, 0f);
            CreateBox(throttle.transform, "Mango", new Vector3(0f, 0.28f, 0f), new Vector3(0.09f, 0.56f, 0.09f), Quaternion.identity, palette.Accent);

            GameObject vertical = new GameObject("PalancaCota");
            vertical.transform.SetParent(root.transform, false);
            vertical.transform.localPosition = new Vector3(0.28f, 1.04f, 0f);
            CreateBox(vertical.transform, "Mango", new Vector3(0f, 0.28f, 0f), new Vector3(0.09f, 0.56f, 0.09f), Quaternion.identity, palette.Accent);

            SetObjectField(station, "throttleLever", throttle.transform);
            SetObjectField(station, "verticalLever", vertical.transform);
            return root;
        }

        private static GameObject BuildPeriscope(Palette palette)
        {
            GameObject root = NewStationRoot("Station_Periscope");
            PeriscopeStation station = root.AddComponent<PeriscopeStation>();
            SetStringField(station, "stationName", "Periscopio");

            CreateCylinder(root.transform, "Base", new Vector3(0f, 0.5f, 0f), new Vector3(0.9f, 0.5f, 0.9f), Quaternion.identity, palette.Body);
            CreateBox(root.transform, "Pedestal", new Vector3(0f, 0.35f, 0f), new Vector3(0.6f, 0.7f, 0.6f), Quaternion.identity, palette.Body);

            GameObject head = new GameObject("Cabeza");
            head.transform.SetParent(root.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.05f, 0f);
            CreateCylinder(head.transform, "Tubo", new Vector3(0f, 1.6f, 0f), new Vector3(0.2f, 1.6f, 0.2f), Quaternion.identity, palette.Accent);
            CreateBox(head.transform, "Optica", new Vector3(0f, 3.1f, 0.16f), new Vector3(0.5f, 0.3f, 0.4f), Quaternion.identity, palette.Body);
            CreateBox(head.transform, "Lente", new Vector3(0f, 3.1f, 0.38f), new Vector3(0.3f, 0.18f, 0.06f), Quaternion.identity, palette.Screen);

            GameObject cameraObject = new GameObject("CamaraPeriscopio", typeof(Camera));
            cameraObject.transform.SetParent(head.transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, 3.1f, 0.45f);
            Camera periscopeCamera = cameraObject.GetComponent<Camera>();
            periscopeCamera.enabled = false;
            periscopeCamera.fieldOfView = 50f;
            periscopeCamera.nearClipPlane = 0.05f;
            periscopeCamera.farClipPlane = 400f;

            SetObjectField(station, "periscopeHead", head.transform);
            SetObjectField(station, "periscopeCamera", periscopeCamera);
            return root;
        }

        private static GameObject BuildSonar(Palette palette)
        {
            GameObject root = NewStationRoot("Station_Sonar");
            SonarStation station = root.AddComponent<SonarStation>();
            SetStringField(station, "stationName", "Sónar");

            CreateBox(root.transform, "Mesa", new Vector3(0f, 0.45f, 0f), new Vector3(1.9f, 0.9f, 0.65f), Quaternion.identity, palette.Body);
            CreateBox(root.transform, "Marco", new Vector3(0f, 1.25f, 0.05f), new Vector3(1.2f, 1.1f, 0.12f), Quaternion.identity, palette.Body);
            // Bisel: sin él el disco de sónar se leía como una bola de frente.
            // Pantalla reducida a 0,7 m: a 1 m seguía leyéndose como globo.
            CreateCylinder(root.transform, "Biseldo", new Vector3(0f, 1.25f, 0.1f), new Vector3(0.8f, 0.05f, 0.8f), new Quaternion(0.7071f, 0f, 0f, 0.7071f), palette.Well);
            CreateCylinder(root.transform, "Pantalla", new Vector3(0f, 1.25f, 0.14f), new Vector3(0.7f, 0.03f, 0.7f), new Quaternion(0.7071f, 0f, 0f, 0.7071f), palette.Screen);

            // Retícula: cruz y marcas sobre la pantalla, como un CRT de sónar.
            // Trazos de 3 cm: a 1,2 quedaban por debajo del píxel.
            CreateBox(root.transform, "ReticulaV", new Vector3(0f, 1.25f, 0.165f),
                new Vector3(0.03f, 0.62f, 0.01f), Quaternion.identity, palette.Well);
            CreateBox(root.transform, "ReticulaH", new Vector3(0f, 1.25f, 0.165f),
                new Vector3(0.62f, 0.03f, 0.01f), Quaternion.identity, palette.Well);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f * Mathf.Deg2Rad;
                CreateBox(root.transform, "MarcaReticula" + i,
                    new Vector3(Mathf.Sin(a) * 0.25f, 1.25f + Mathf.Cos(a) * 0.25f, 0.165f),
                    new Vector3(0.03f + Mathf.Abs(Mathf.Sin(a)) * 0.07f, 0.03f + Mathf.Abs(Mathf.Cos(a)) * 0.07f, 0.01f),
                    Quaternion.identity, palette.Well);
            }
            return root;
        }

        private static GameObject BuildSensors(Palette palette)
        {
            GameObject root = NewStationRoot("Station_Sensors");
            SensorStation station = root.AddComponent<SensorStation>();
            SetStringField(station, "stationName", "Sensores");

            CreateBox(root.transform, "Armario", new Vector3(0f, 1f, -0.1f), new Vector3(1.7f, 2f, 0.45f), Quaternion.identity, palette.Body);
            // Bisel + panel pequeño: a 1,3 x 0,65 leía "televisor".
            CreateBox(root.transform, "BiselSensores", new Vector3(0f, 1.3f, 0.13f), new Vector3(0.67f, 0.42f, 0.06f), Quaternion.identity, palette.Well);
            CreateBox(root.transform, "Panel", new Vector3(0f, 1.3f, 0.17f), new Vector3(0.55f, 0.3f, 0.04f), Quaternion.identity, palette.Screen);
            CreateBox(root.transform, "Repisa", new Vector3(0f, 0.75f, 0.25f), new Vector3(1.4f, 0.08f, 0.3f), Quaternion.identity, palette.Accent);
            return root;
        }

        private static GameObject BuildEngine(Palette palette)
        {
            GameObject root = NewStationRoot("Station_Engine");
            EngineStation station = root.AddComponent<EngineStation>();
            SetStringField(station, "stationName", "Motor");

            GameObject motor = CreateBox(root.transform, "Motor", new Vector3(0f, 1f, 0f), new Vector3(2f, 2f, 1.4f), Quaternion.identity, palette.Body);
            CreateBox(root.transform, "Bancada", new Vector3(0f, 0.15f, 0f), new Vector3(2.4f, 0.3f, 1.7f), Quaternion.identity, palette.Accent);
            // Turbina sobresaliendo de la cara del motor: a canto coplanario
            // habría z-fighting con el bloque (0,7 x 2 = 1,4 de grosor).
            CreateCylinder(root.transform, "Turbina", new Vector3(0f, 1.7f, 0.85f), new Vector3(0.7f, 0.25f, 0.7f), new Quaternion(0.7071f, 0f, 0f, 0.7071f), palette.Accent);
            // Bandas mecanizadas alrededor del bloque: sin ellas el flanco
            // de 2 x 2 m era una caja lisa.
            for (int i = 0; i < 3; i++)
            {
                CreateBox(root.transform, "CostillaMotor" + i, new Vector3(0f, 0.55f + i * 0.45f, 0f),
                    new Vector3(2.06f, 0.09f, 1.24f), Quaternion.identity, palette.Well);
            }

            // Palanca apoyada en la cara del motor (su base toca el bloque,
            // no flota) y apartada de la turbina.
            CreateBox(root.transform, "Lever", new Vector3(0.55f, 1.1f, 0.72f), new Vector3(0.12f, 0.6f, 0.12f), Quaternion.identity, palette.Accent);
            CreateBox(root.transform, "BrazoLever", new Vector3(0.55f, 0.82f, 0.45f), new Vector3(0.16f, 0.24f, 0.5f), Quaternion.identity, palette.Body);

            SetObjectField(station, "motorVisual", motor.transform);
            return root;
        }

        private static GameObject BuildPower(Palette palette)
        {
            GameObject root = NewStationRoot("Station_Power");
            PowerStation station = root.AddComponent<PowerStation>();
            SetStringField(station, "stationName", "Suministro eléctrico");

            CreateBox(root.transform, "Cuadro", new Vector3(0f, 1f, -0.1f), new Vector3(1.4f, 2f, 0.45f), Quaternion.identity, palette.Body);
            CreateBox(root.transform, "Fusibles", new Vector3(-0.25f, 1.5f, 0.15f), new Vector3(0.5f, 0.35f, 0.08f), Quaternion.identity, palette.Screen);
            CreateBox(root.transform, "Aviso", new Vector3(0.3f, 1.5f, 0.15f), new Vector3(0.3f, 0.3f, 0.08f), Quaternion.identity, palette.Accent);

            GameObject breaker = new GameObject("Interruptor");
            breaker.transform.SetParent(root.transform, false);
            breaker.transform.localPosition = new Vector3(0f, 1.05f, 0.2f);
            CreateBox(breaker.transform, "Palanca", new Vector3(0f, 0.12f, 0.04f), new Vector3(0.12f, 0.3f, 0.1f), Quaternion.identity, palette.Accent);

            SetObjectField(station, "breakerLever", breaker.transform);
            return root;
        }

        private static GameObject BuildMap(Palette palette)
        {
            GameObject root = NewStationRoot("Station_Map");
            MapTableStation station = root.AddComponent<MapTableStation>();
            SetStringField(station, "stationName", "Mapa y documentación");

            CreateBox(root.transform, "Tablero", new Vector3(0f, 0.92f, 0f), new Vector3(2.3f, 0.1f, 1.4f), Quaternion.identity, palette.Body);
            CreateBox(root.transform, "Mapa", new Vector3(0f, 0.99f, 0f), new Vector3(2.1f, 0.02f, 1.2f), Quaternion.identity, palette.Paper);
            // Carta impresa: sin dibujo la mesa leía "losa de billar".
            Texture2D chart = EnsureChartTexture();
            if (chart != null)
            {
                palette.Paper.SetTexture("_BaseMap", chart);
                palette.Paper.SetTextureScale("_BaseMap", Vector2.one);
                EditorUtility.SetDirty(palette.Paper);
            }
            CreateBox(root.transform, "PataA", new Vector3(-1f, 0.45f, -0.55f), new Vector3(0.12f, 0.9f, 0.12f), Quaternion.identity, palette.Body);
            CreateBox(root.transform, "PataB", new Vector3(1f, 0.45f, -0.55f), new Vector3(0.12f, 0.9f, 0.12f), Quaternion.identity, palette.Body);
            CreateBox(root.transform, "PataC", new Vector3(-1f, 0.45f, 0.55f), new Vector3(0.12f, 0.9f, 0.12f), Quaternion.identity, palette.Body);
            CreateBox(root.transform, "PataD", new Vector3(1f, 0.45f, 0.55f), new Vector3(0.12f, 0.9f, 0.12f), Quaternion.identity, palette.Body);
            return root;
        }

        private static GameObject BuildGrapple(Palette palette)
        {
            GameObject root = NewStationRoot("Station_Grapple");
            GrappleStation station = root.AddComponent<GrappleStation>();
            SetStringField(station, "stationName", "Gancho recolector");

            CreateBox(root.transform, "Cabestrante", new Vector3(0f, 0.6f, 0f), new Vector3(1.5f, 1.2f, 1f), Quaternion.identity, palette.Body);
            // Tambor APOYADO sobre la caja del cabestrante, no medio enterrado
            // en ella; la consola queda libre delante, a la altura del pecho.
            CreateCylinder(root.transform, "Tambor", new Vector3(0f, 1.65f, 0f), new Vector3(0.9f, 0.8f, 0.9f), new Quaternion(0f, 0f, 0.7071f, 0.7071f), palette.Accent);
            // Cable enrollado: anillos oscuros alrededor del tambor para que
            // se lea como cabestrante de cable.
            CreateCylinder(root.transform, "CableCarreteA", new Vector3(-0.45f, 1.65f, 0f), new Vector3(1.02f, 0.03f, 1.02f), new Quaternion(0f, 0f, 0.7071f, 0.7071f), palette.Body);
            CreateCylinder(root.transform, "CableCarreteB", new Vector3(0f, 1.65f, 0f), new Vector3(1.02f, 0.03f, 1.02f), new Quaternion(0f, 0f, 0.7071f, 0.7071f), palette.Body);
            CreateCylinder(root.transform, "CableCarreteC", new Vector3(0.45f, 1.65f, 0f), new Vector3(1.02f, 0.03f, 1.02f), new Quaternion(0f, 0f, 0.7071f, 0.7071f), palette.Body);
            CreateBox(root.transform, "Consola", new Vector3(0f, 1.25f, 0.78f), new Vector3(0.9f, 0.2f, 0.36f), Quaternion.identity, palette.Accent);
            CreateBox(root.transform, "GuiaCable", new Vector3(0f, 1.32f, 0.5f), new Vector3(0.5f, 0.06f, 0.06f), Quaternion.identity, palette.Body);

            // Hito 4: el puesto solo manda en remoto. El cable y el garfio cuelgan
            // del pozo central de la sala de máquinas (GanchoRecolector) y la vista
            // del gancho se cede al ocupante como la del periscopio.
            return root;
        }

        // ----------------------------------------------------------- utilidades

        private static GameObject NewStationRoot(string name)
        {
            GameObject root = new GameObject(name);
            root.transform.position = Vector3.zero;
            return root;
        }

        private static Transform CreateChild(Transform parent, string name)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(parent, false);
            return child.transform;
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 localPosition, Vector3 size,
            Quaternion rotation, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPosition;
            box.transform.localRotation = rotation;
            box.transform.localScale = size;
            SetMaterial(box, material);
            return box;
        }

        private static GameObject CreateCylinder(Transform parent, string name, Vector3 localPosition, Vector3 size,
            Quaternion rotation, Material material)
        {
            GameObject cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = name;
            cylinder.transform.SetParent(parent, false);
            cylinder.transform.localPosition = localPosition;
            cylinder.transform.localRotation = rotation;
            cylinder.transform.localScale = size;
            SetMaterial(cylinder, material);
            return cylinder;
        }

        private static void SetMaterial(GameObject target, Material material)
        {
            if (material == null) return;

            Renderer renderer = target.GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = material;
        }

        private static Palette BuildPalette()
        {
            Palette palette = new Palette
            {
                Wall = EnsureMaterial("InteriorWall", new Color(0.14f, 0.15f, 0.17f), 0.55f, 0.35f),
                // Chapa sucia (metal02): motor, consolas y mesas ganan grano.
                Body = EnsureMaterial("StationBody", new Color(0.5f, 0.47f, 0.45f), 0.45f, 0.3f,
                    MetalTexPath + "02_diffuse.png", 1f),
                // Latón vetado (metal11): sin textura, el color liso leía
                // "madera" en bancada, volante, marco del pozo y mangos.
                Accent = EnsureMaterial("StationAccent", new Color(0.62f, 0.5f, 0.4f), 0.7f, 0.35f,
                    MetalTexPath + "11_diffuse.png", 0.5f),
                // Pantallas emisivas: sónar, fusibles y paneles de estación.
                Screen = EnsureMaterial("StationScreen", new Color(0.08f, 0.25f, 0.28f), 0.1f, 0.9f),
                // Faldón y barras del pozo: muy oscuro y mate para que el hueco
                // se lea como profundidad y no como bandeja metálica.
                Well = EnsureMaterial("InteriorWell", new Color(0.05f, 0.05f, 0.06f), 0.2f, 0.4f),
                Paper = EnsureMaterial("StationPaper", new Color(0.82f, 0.78f, 0.62f), 0f, 0.2f),
                // Óxido del marco del pozo (costras de metal07, recorte medido
                // por píxel); tinte muy oscuro: la lámpara de máquinas sube
                // cualquier óxido claro a salmón.
                Rust = EnsureMaterial("StationRust", new Color(0.4f, 0.24f, 0.19f), 0.4f, 0.25f,
                    MetalTexPath + "07_diffuse.png", 0.25f, new Vector2(0.375f, 0.188f))
            };

            palette.Screen.EnableKeyword("_EMISSION");
            palette.Screen.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            // A 0,9 el disco saturaba y tapaba la retícula.
            palette.Screen.SetColor("_EmissionColor", new Color(0.1f, 0.9f, 0.8f) * 0.6f);
            EditorUtility.SetDirty(palette.Screen);
            return palette;
        }

        private static Material EnsureMaterial(string name, Color color, float metallic, float smoothness,
            string texturePath = null, float textureTiling = 1f, Vector2? textureOffset = null)
        {
            string path = MaterialFolder + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    Debug.LogError("[Mapa interior] No se encontró el shader URP/Lit; revisa el render pipeline.");
                    shader = Shader.Find("Standard");
                }

                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.SetColor("_BaseColor", color);
            if (!string.IsNullOrEmpty(texturePath))
            {
                // Con textura el material deja de leer "madera pintada" y gana
                // el grano del metal viejo (latón vetado, chapa sucia).
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
                material.SetTextureScale("_BaseMap", Vector2.one * textureTiling);
                if (textureOffset.HasValue)
                    material.SetTextureOffset("_BaseMap", textureOffset.Value);
            }
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Carta náutica procedural para la mesa del mapa: papel
        /// envejecido, costa quebrada, islas, rejilla, rosa y la X del tesoro.
        /// Se genera una sola vez y queda importada en el proyecto.</summary>
        private static Texture2D EnsureChartTexture()
        {
            const string path = "Assets/Art/Interior/CartaNautica.png";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;

            const int width = 512;
            const int height = 256;
            Texture2D chart = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            Color[] pixels = new Color[width * height];

            Color paper = new Color(0.88f, 0.84f, 0.7f);
            Color land = new Color(0.76f, 0.7f, 0.52f);
            Color ink = new Color(0.16f, 0.18f, 0.21f);
            Color grid = new Color(0.3f, 0.36f, 0.44f);
            Color cross = new Color(0.5f, 0.12f, 0.1f);

            for (int y = 0; y < height; y++)
            {
                // Costa quebrada vertical a un tercio del mapa.
                float coast = 150f + Mathf.Sin(y * 0.05f) * 26f + Mathf.Sin(y * 0.13f + 2f) * 9f;

                for (int x = 0; x < width; x++)
                {
                    Color c = paper;
                    // Suciedad determinista del papel.
                    c.r += ((x * 29 + y * 17) % 7 - 3) * 0.004f;
                    c.g += ((x * 11 + y * 53) % 5 - 2) * 0.003f;

                    if (x < coast - 2f) c = land;
                    else if (x < coast + 2f) c = ink;

                    // Islas: dos islotes con orilla entintada.
                    float d1 = Mathf.Sqrt((x - 330) * (x - 330) + (y - 80) * (y - 80));
                    float d2 = Mathf.Sqrt((x - 300) * (x - 300) + (y - 190) * (y - 190));
                    if (d1 < 9f || d2 < 6f) c = land;
                    if (Mathf.Abs(d1 - 9f) < 1.5f || Mathf.Abs(d2 - 6f) < 1.5f) c = ink;

                    // Rejilla fina cada 64 px, gruesa cada 128.
                    if (x % 128 == 0 || y % 128 == 0) c = grid;
                    else if (x % 64 == 0 || y % 64 == 0) c = grid * 0.6f + c * 0.4f;

                    // La X del tesoro.
                    if (Mathf.Abs(x - 420) < 22 && Mathf.Abs(y - 130) < 22 &&
                        (Mathf.Abs((x - 420) - (y - 130)) < 3 || Mathf.Abs((x - 420) + (y - 130)) < 3))
                        c = cross;

                    // Rosa de los vientos arriba a la derecha.
                    float rose = Mathf.Sqrt((x - 460) * (x - 460) + (y - 40) * (y - 40));
                    if (Mathf.Abs(rose - 20f) < 1.5f) c = ink;
                    if (x == 460 && Mathf.Abs(y - 40) <= 26) c = ink;

                    pixels[y * width + x] = c;
                }
            }

            chart.SetPixels(pixels);
            chart.Apply();
            Directory.CreateDirectory("Assets/Art/Interior");
            File.WriteAllBytes(path, chart.EncodeToPNG());
            Object.DestroyImmediate(chart);
            AssetDatabase.ImportAsset(path);
            Texture2D imported = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (imported != null)
                Debug.Log("[Mapa interior] Carta náutica generada en " + path);
            return imported;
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

        private static void SetStringField(Object target, string fieldName, string value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogWarning("[Mapa interior] Campo no encontrado: " + fieldName + " en " + target.name);
                return;
            }
            property.stringValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetObjectField(Object target, string fieldName, Object value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogWarning("[Mapa interior] Campo no encontrado: " + fieldName + " en " + target.name);
                return;
            }
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetBoolField(Object target, string fieldName, bool value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null) return;
            property.boolValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetEnumField(Object target, string fieldName, int value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null) return;
            property.intValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
