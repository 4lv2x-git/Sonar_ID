using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Core;
using SonarCrew.Submarine;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Montaje del hito 5 (persona B) sobre el interior que construye el mapa
    /// interior de A: daño del casco, fugas, agua y reparación.
    /// <b>No regenera</b> `SubmarineInterior` (es un artefacto manual de A): abre
    /// la escena y le añade lo que falte (`Integridad`, `Inundacion`, el plano de
    /// agua y una `Fuga` por sala con su chorro), sin tocar la vestimenta. En
    /// `Bootstrap` garantiza el `DamageSystem` del casco, que es quien recibe las
    /// colisiones y escribe el daño en las salas.
    /// Es idempotente: reejecutarlo rehace las piezas sin duplicarlas.
    /// Menú: SonarCrew > Hito 5 (persona B) > Montar escena.
    /// Entrada por lotes: -executeMethod SonarCrew.EditorTools.Hito5Setup.Setup
    /// </summary>
    public static class Hito5Setup
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string InteriorPath = "Assets/Scenes/SubmarineInterior.unity";
        private const string DataFolder = "Assets/Data";
        private const string DamageConfigPath = DataFolder + "/DamageConfig.asset";
        private const string WaterConfigPath = DataFolder + "/WaterConfig.asset";

        private const string RootName = "SubmarineInterior";
        private const string SystemsName = "Sistemas";
        private const string RoomsName = "Salas";
        private const string IntegrityName = "Integridad";
        private const string FloodingName = "Inundacion";
        private const string WaterName = "Agua";
        private const string LeakName = "Fuga";
        private const string SubmarineName = "Submarine";

        private const string MaterialFolder = "Assets/Materials/Interior";
        private const string WaterMaterialPath = MaterialFolder + "/FloodWater.mat";
        private const string JetMaterialPath = MaterialFolder + "/Mat_Fuga_Agua.mat";

        /// <summary>Segundos que hay que mantener el botón de reparar para cerrar una fuga.</summary>
        private const float RepairSeconds = 5f;

        /// <summary>Altura del agua con el casco seco (por debajo del suelo) y anegado.</summary>
        private const float WaterEmptyHeight = -0.35f;
        private const float WaterFloodedHeight = 2.2f;

        /// <summary>Alcance del chorro de la fuga, en metros.</summary>
        private const float JetReach = 2.2f;

        [MenuItem("SonarCrew/Hito 5 (persona B)/Montar escena", false, 50)]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Hito 5] Sal del modo Play antes de montar la escena.");
                return;
            }

            DamageConfig damage = EnsureDamageConfig();
            WaterConfig water = EnsureWaterConfig();

            PatchInterior(damage, water);
            PatchBootstrap(damage);

            AssetDatabase.SaveAssets();

            Debug.Log("[Hito 5] Montado: DamageSystem en el casco, IntegrityState e inundación en el interior, " +
                      "una fuga por sala con chorro de agua visible y HUD de integridad. " +
                      "Config: " + DamageConfigPath + " y " + WaterConfigPath + ".");
        }

        // ------------------------------------------------------------- interior

        /// <summary>
        /// Añade al interior existente los sistemas del hito 5 y una fuga por sala.
        /// La vestimenta y los ajustes a mano de A se quedan como están: aquí no se
        /// reconstruye nada.
        /// </summary>
        private static void PatchInterior(DamageConfig damage, WaterConfig water)
        {
            Scene scene = EditorSceneManager.OpenScene(InteriorPath, OpenSceneMode.Single);

            GameObject root = GameObject.Find(RootName);
            if (root == null)
            {
                Debug.LogError("[Hito 5] No hay '" + RootName + "' en el interior. Abortado.");
                return;
            }

            Transform systems = root.transform.Find(SystemsName);
            if (systems == null)
            {
                systems = new GameObject(SystemsName).transform;
                systems.SetParent(root.transform, false);
            }

            Transform rooms = root.transform.Find(RoomsName);
            HullRoom[] hullRooms = rooms != null
                ? rooms.GetComponentsInChildren<HullRoom>(true)
                : root.GetComponentsInChildren<HullRoom>(true);
            System.Array.Sort(hullRooms, (left, right) => ((int)left.Zone).CompareTo((int)right.Zone));

            if (hullRooms.Length < 5)
                Debug.LogWarning("[Hito 5] Se esperaban 5 salas (HullRoom) en '" + RoomsName + "' y hay " +
                                 hullRooms.Length + ".");

            IntegrityState integrity = EnsureIntegrity(systems, hullRooms);
            EnsureFlooding(systems, water, damage, integrity, hullRooms);
            EnsureWaterPlane(systems, hullRooms);

            foreach (HullRoom room in hullRooms)
                EnsureLeak(room);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Hito 5] Interior: integridad, inundación, agua visible y " + hullRooms.Length +
                      " fugas con chorro montadas sobre la escena de A.");
        }

        private static IntegrityState EnsureIntegrity(Transform systems, HullRoom[] rooms)
        {
            Transform existing = systems.Find(IntegrityName);
            IntegrityState integrity = existing != null ? existing.GetComponent<IntegrityState>() : null;
            if (integrity == null)
            {
                GameObject integrityObject = existing != null
                    ? existing.gameObject
                    : new GameObject(IntegrityName);
                integrityObject.transform.SetParent(systems, false);
                integrity = integrityObject.GetComponent<IntegrityState>();
                if (integrity == null) integrity = integrityObject.AddComponent<IntegrityState>();
            }

            SerializedObject serialized = new SerializedObject(integrity);
            SerializedProperty array = serialized.FindProperty("rooms");
            array.arraySize = rooms.Length;
            for (int i = 0; i < rooms.Length; i++)
                array.GetArrayElementAtIndex(i).objectReferenceValue = rooms[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();

            return integrity;
        }

        private static void EnsureFlooding(Transform systems, WaterConfig water, DamageConfig damage,
            IntegrityState integrity, HullRoom[] rooms)
        {
            Transform existing = systems.Find(FloodingName);
            GameObject floodingObject = existing != null ? existing.gameObject : new GameObject(FloodingName);
            floodingObject.transform.SetParent(systems, false);

            FloodingSystem flooding = floodingObject.GetComponent<FloodingSystem>();
            if (flooding == null) flooding = floodingObject.AddComponent<FloodingSystem>();
            flooding.Configure(water, damage, integrity);
        }

        /// <summary>
        /// Plano de agua del casco: uno solo para todo el submarino, del tamaño de
        /// la planta de las salas. Sube con el nivel de la inundación.
        /// </summary>
        private static void EnsureWaterPlane(Transform systems, HullRoom[] rooms)
        {
            Bounds plan = PlanOf(rooms);

            Transform existing = systems.Find(WaterName);
            GameObject water = existing != null ? existing.gameObject : GameObject.CreatePrimitive(PrimitiveType.Cube);
            water.name = WaterName;
            water.transform.SetParent(systems, false);
            water.transform.localPosition = new Vector3(plan.center.x, WaterEmptyHeight, plan.center.z);
            water.transform.localRotation = Quaternion.identity;
            water.transform.localScale = new Vector3(
                Mathf.Max(1f, plan.size.x - 0.5f), 0.06f, Mathf.Max(1f, plan.size.z - 0.5f));

            Collider collider = water.GetComponent<Collider>();
            if (collider != null) Object.DestroyImmediate(collider);

            Renderer renderer = water.GetComponent<Renderer>();
            if (renderer != null) renderer.sharedMaterial = EnsureWaterMaterial();

            int interiorLayer = LayerMask.NameToLayer("Interior");
            if (interiorLayer >= 0) water.layer = interiorLayer;

            FloodWaterVisual visual = water.GetComponent<FloodWaterVisual>();
            if (visual == null) visual = water.AddComponent<FloodWaterVisual>();
            visual.Configure(water.transform, WaterEmptyHeight, WaterFloodedHeight);
        }

        /// <summary>
        /// Fuga de la sala: un boquete en la banda de babor por el que entra agua,
        /// con su chorro y el punto donde el tripulante mantiene [Y] para poner la
        /// chapa. Se coloca a partir de los bounds de la sala, así que sigue
        /// funcionando si A cambia el tamaño de las salas.
        /// </summary>
        private static void EnsureLeak(HullRoom room)
        {
            Transform parent = room.transform;
            Transform existing = parent.Find(LeakName);
            GameObject point = existing != null ? existing.gameObject : new GameObject(LeakName);
            point.transform.SetParent(parent, false);

            BoxCollider bounds = room.GetComponent<BoxCollider>();
            Vector3 half = bounds != null ? bounds.size * 0.5f : new Vector3(3.8f, 1.6f, 3.5f);
            Vector3 center = bounds != null ? bounds.center : new Vector3(0f, 1.6f, 0f);

            // Boquete en la pared de babor, a la altura del pecho y hacia proa.
            float height = Mathf.Min(1.55f, Mathf.Max(1.1f, half.y * 1.4f));
            point.transform.localPosition = new Vector3(
                center.x - half.x + 0.25f, height, center.z + half.z - Mathf.Min(1.4f, half.z * 0.5f));

            // El chorro entra en la sala (hacia el eje) y cae: la boca mira al
            // interior, no a la pared.
            Vector3 inward = new Vector3(1f, -0.45f, 0f).normalized;
            point.transform.localRotation = Quaternion.LookRotation(inward, Vector3.up);

            SphereCollider reach = point.GetComponent<SphereCollider>();
            if (reach == null) reach = point.AddComponent<SphereCollider>();
            reach.isTrigger = true;
            reach.radius = 1.8f;
            reach.center = new Vector3(0f, 0.6f, 0f);

            LeakJet jet = BuildJet(point.transform);
            RepairPoint repair = point.GetComponent<RepairPoint>();
            if (repair == null) repair = point.AddComponent<RepairPoint>();
            repair.Configure(room, jet, RepairSeconds);
        }

        /// <summary>Sistema de partículas del chorro, con el material del agua de la fuga.</summary>
        private static LeakJet BuildJet(Transform nozzle)
        {
            Transform existing = nozzle.Find("Chorro");
            GameObject jetObject = existing != null ? existing.gameObject : new GameObject("Chorro");
            jetObject.transform.SetParent(nozzle, false);
            jetObject.transform.localPosition = Vector3.zero;
            jetObject.transform.localRotation = Quaternion.identity;

            // El chorro va delante de la boca para que las gotas no nazcan dentro
            // de la pared.
            jetObject.transform.localPosition = new Vector3(0f, 0f, 0.05f);

            ParticleSystem particles = jetObject.GetComponent<ParticleSystem>();
            if (particles == null) particles = jetObject.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            LeakJet jet = jetObject.GetComponent<LeakJet>();
            if (jet == null) jet = jetObject.AddComponent<LeakJet>();
            jet.Configure(EnsureJetMaterial(), 0.07f, JetReach);

            int interiorLayer = LayerMask.NameToLayer("Interior");
            if (interiorLayer >= 0) jetObject.layer = interiorLayer;

            return jet;
        }

        /// <summary>Planta que ocupan las salas en coordenadas del interior.</summary>
        private static Bounds PlanOf(HullRoom[] rooms)
        {
            bool any = false;
            Bounds plan = default;
            foreach (HullRoom room in rooms)
            {
                BoxCollider bounds = room != null ? room.GetComponent<BoxCollider>() : null;
                Vector3 center = room.transform.localPosition +
                                 (bounds != null ? bounds.center : new Vector3(0f, 0f, 0f));
                Vector3 size = bounds != null ? bounds.size : new Vector3(7.65f, 3.2f, 45.7f);
                Bounds roomBounds = new Bounds(center, new Vector3(size.x, size.y, size.z));
                if (!any)
                {
                    plan = roomBounds;
                    any = true;
                }
                else plan.Encapsulate(roomBounds);
            }

            return any ? plan : new Bounds(Vector3.zero, new Vector3(7.65f, 3.2f, 45.7f));
        }

        // ------------------------------------------------------------- bootstrap

        /// <summary>El casco necesita su `DamageSystem`: es quien traduce la colisión en daño de sala.</summary>
        private static void PatchBootstrap(DamageConfig damage)
        {
            Scene scene = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            GameObject submarine = GameObject.Find(SubmarineName);
            if (submarine == null)
            {
                Debug.LogError("[Hito 5] No hay un objeto '" + SubmarineName + "' en Bootstrap. Abortado.");
                return;
            }

            DamageSystem system = submarine.GetComponent<DamageSystem>();
            if (system == null) system = Undo.AddComponent<DamageSystem>(submarine);

            int interiorLayer = LayerMask.NameToLayer("Interior");
            int ignored = interiorLayer >= 0 ? 1 << interiorLayer : 0;
            system.Configure(damage, ignored);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        // ----------------------------------------------------------- materiales

        private static Material EnsureWaterMaterial()
        {
            EnsureFolder(MaterialFolder);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(WaterMaterialPath);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, WaterMaterialPath);
            }

            material.SetColor("_BaseColor", new Color(0.16f, 0.52f, 0.82f, 0.45f));
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0.9f);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Material del chorro: partículas URP sin iluminar y con transparencia.</summary>
        private static Material EnsureJetMaterial()
        {
            EnsureFolder(MaterialFolder);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(JetMaterialPath);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, JetMaterialPath);
            }

            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", new Color(0.72f, 0.9f, 1f, 0.85f));
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", new Color(0.72f, 0.9f, 1f, 0.85f));
            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);   // transparente
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
            if (material.HasProperty("_SrcBlend"))
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend"))
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        // --------------------------------------------------------------- config

        /// <summary>Balance del daño: umbrales de impulso, guarda entre impactos y chapas.</summary>
        public static DamageConfig EnsureDamageConfig()
        {
            EnsureFolder(DataFolder);
            DamageConfig asset = AssetDatabase.LoadAssetAtPath<DamageConfig>(DamageConfigPath);
            if (asset != null) return asset;

            asset = ScriptableObject.CreateInstance<DamageConfig>();
            AssetDatabase.CreateAsset(asset, DamageConfigPath);
            AssetDatabase.SaveAssets();
            return asset;
        }

        /// <summary>Regla del agua: modo y ritmo de subida y bajada.</summary>
        public static WaterConfig EnsureWaterConfig()
        {
            EnsureFolder(DataFolder);
            WaterConfig asset = AssetDatabase.LoadAssetAtPath<WaterConfig>(WaterConfigPath);
            if (asset != null) return asset;

            asset = ScriptableObject.CreateInstance<WaterConfig>();
            AssetDatabase.CreateAsset(asset, WaterConfigPath);
            AssetDatabase.SaveAssets();
            return asset;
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
