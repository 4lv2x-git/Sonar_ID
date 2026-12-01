using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Environment;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Contenido de juego del mapa OceanMap (persona A): estructura de
    /// seguridad, columnas apiladas, arcos de dovelas de roca, rocas mate,
    /// corrientes con visuales y minas en puertas. Parte partial de
    /// OceanMapSetup.cs (constantes, menús, terreno, ruido); el vestido
    /// (flora, muelle, tesoro), la validación y los helpers viven en
    /// OceanMapSetupDressing.cs.
    /// </summary>
    public static partial class OceanMapSetup
    {
        // ------------------------------------------------------ diseño (hito 3)

        // Posiciones de columnas (x, z) del bosque/eslalom, tal cual el hito 3.
        // r18: TODAS dentro del corredor visible. Las diez de fuera (x
        // 205-415, "bosque del este") quedaban sobre las mesetas del relieve
        // ridged: el terreno alrededor creció y las tragó — assets enterrados
        // que nadie ve (mismo arreglo que las rocas de r11). Ahora son sea
        // stacks al pie del flanco o dentro del corredor, enhebrando la ruta
        // pero fuera de los huecos de las puertas de minas y de los arcos.
        private static readonly Vector2[] ColumnXZ =
        {
            new Vector2(72f, 20f),       // Z0 boca de la bahía (sujeto de view_03)
            new Vector2(-48f, 55f),     // Z0 bahía oeste
            new Vector2(55f, 205f),     // Z1 antes del arco 1 (este)
            new Vector2(-60f, 285f),    // Z1 tras el arco 1 (oeste)
            new Vector2(52f, 365f),     // Z1 paso de arcos (este)
            new Vector2(-70f, 465f),    // Z2 terraza 1 (oeste)
            new Vector2(62f, 565f),     // Z2 terraza 2 (este)
            new Vector2(-65f, 645f),    // Z2 terraza 3 (oeste, junto al arco)
            new Vector2(-95f, 745f),    // Z3 junto a la puerta A (oeste de su línea)
            new Vector2(95f, 835f),     // Z3 junto a la puerta C (este de su línea)
            new Vector2(-75f, 940f)     // Z4 meseta de la fosa (oeste)
        };

        // Arcos (x, z); la Y se muestrea del terreno en el montaje.
        private static readonly Vector2[] ArchXZ =
        {
            new Vector2(10f, 250f), new Vector2(-15f, 395f),      // Z1 paso de arcos
            new Vector2(0f, 640f),                                // Z2 terraza 3 (corriente vertical)
            new Vector2(0f, 962f)                                 // Z4 portal de la fosa
        };
        private static readonly float[] ArchYaw = { 0f, 8f, 0f, 0f };
        private static readonly string[] ArchNames = { "Arco_Z1_1", "Arco_Z1_2", "Arco_Z2_1", "Arco_Z4_1" };

        // Minas: tres líneas-puerta con hueco alternado (Z3, y = −75) y par de
        // Minas (r11): bandas ORGÁNICAS en vez de matriz — cada puerta es un
        // sembrado irregular de 5 minas a profundidades variadas, con el hueco
        // de cada puerta limpio; y 6 minas más en la boca de la gruta del
        // tesoro. Total 21. Separación mínima garantizada.
        private static readonly Vector3[] MinePositions =
        {
            // Puerta A (z ≈ 740): banda dispersa, hueco al este (x > 60).
            new Vector3(-76f, -75f, 740f), new Vector3(-45f, -78f, 734f),
            new Vector3(-12f, -72f, 746f), new Vector3(22f, -79f, 738f),
            new Vector3(54f, -74f, 744f),
            // Puerta B (z ≈ 790): hueco al oeste (x < −40).
            new Vector3(-42f, -76f, 786f), new Vector3(-8f, -79f, 792f),
            new Vector3(26f, -73f, 784f), new Vector3(60f, -77f, 794f),
            new Vector3(92f, -74f, 788f),
            // Puerta C (z ≈ 840): hueco al este (x > 42).
            new Vector3(-58f, -75f, 842f), new Vector3(-24f, -78f, 836f),
            new Vector3(8f, -72f, 844f), new Vector3(38f, -77f, 840f),
            new Vector3(-70f, -79f, 852f),
            // Boca de la gruta del tesoro (z 1062-1090): muro de minas que
            // obliga a enhebrar la entrada de la cueva. Cuelgan dentro de la
            // garganta de entrada, BAJO el techo de la gruta (−108).
            new Vector3(-26f, -112f, 1058f), new Vector3(24f, -108f, 1064f),
            new Vector3(-12f, -122f, 1072f), new Vector3(34f, -110f, 1082f),
            new Vector3(-40f, -118f, 1086f), new Vector3(16f, -128f, 1088f)
        };

        // Rocas de juego (x, z) del hito 3; Y = muestreo del terreno.
        // r11: las que estaban dentro de las paredes se traen al corredor o a
        // la base del flanco (visible y jugable), no enterradas en la roca.
        // r18: quedaban SEIS aún fuera (150/230/−96/−100 en la bahía y
        // 110/140 en terrazas-minas), sobre las mesetas del relieve ridged:
        // el terreno las creció encima (assets enterrados que nadie ve).
        // Todas dentro del corredor ahora.
        private static readonly Vector2[] RockXZ =
        {
            new Vector2(-45f, -15f), new Vector2(40f, 60f), new Vector2(66f, 96f),
            new Vector2(-50f, 35f), new Vector2(30f, 85f), new Vector2(-43f, 118f),
            new Vector2(52f, 448f), new Vector2(-80f, 470f), new Vector2(75f, 500f), new Vector2(55f, 480f),
            new Vector2(-58f, 545f), new Vector2(62f, 575f), new Vector2(-72f, 600f),
            new Vector2(48f, 685f), new Vector2(-45f, 655f), new Vector2(95f, 670f),
            new Vector2(-95f, 755f), new Vector2(85f, 790f), new Vector2(-100f, 868f),
            new Vector2(-38f, 1005f), new Vector2(40f, 1045f), new Vector2(-25f, 1102f),
            new Vector2(18f, 1180f)
        };

        // Corrientes: posición, tamaño y config (tal cual el hito 3).
        // r18: la banda ALTA del corredor lleva corrientes que empujan HACIA
        // ATRÁS (hacia la bahía, −z), no hacia abajo: volar por encima de los
        // obstáculos ya no es la ruta fácil — la corriente te frena y te
        // devuelve; para avanzar hay que descender y enhebrar arcos, agujas
        // y puertas de minas. La banda cubre y ∈ [−36, +8]: por encima de la
        // altura de vuelo libre, por debajo del techo collider (+15).
        private static readonly Vector3[] CurrentPositions =
        {
            new Vector3(0f, -25f, 360f), new Vector3(0f, -30f, 500f),
            new Vector3(0f, -83f, 640f), new Vector3(0f, -80f, 815f),
            new Vector3(0f, -14f, 130f),     // banda alta: bahía
            new Vector3(0f, -14f, 400f),     // banda alta: paso de arcos
            new Vector3(0f, -14f, 640f),     // banda alta: terrazas
            new Vector3(0f, -15f, 790f)      // banda alta: campo de minas
        };
        private static readonly Vector3[] CurrentSizes =
        {
            new Vector3(140f, 40f, 120f), new Vector3(160f, 40f, 60f),
            new Vector3(34f, 28f, 34f), new Vector3(170f, 45f, 180f),
            new Vector3(180f, 44f, 260f), new Vector3(190f, 44f, 260f),
            new Vector3(200f, 44f, 240f), new Vector3(210f, 44f, 200f)
        };
        private static readonly string[] CurrentConfigPaths =
        {
            CurrentLateralSuavePath, CurrentLateralFuertePath,
            CurrentVerticalSubidaPath, CurrentMinasLateralPath,
            CurrentTechoAtrasPath, CurrentTechoAtrasPath,
            CurrentTechoAtrasPath, CurrentTechoAtrasPath
        };
        private static readonly string[] CurrentNames =
        {
            "Corriente_Z1_LateralSuave", "Corriente_Z2_LateralFuerte",
            "Corriente_Z2_Vertical", "Corriente_Z3_MinasLateral",
            "Corriente_Alta_Bahia", "Corriente_Alta_PasoArcos",
            "Corriente_Alta_Terrazas", "Corriente_Alta_Minas"
        };

        // ---------------------------------------------------- estructura base

        /// <summary>Redes de seguridad: techo a +20 y suelo a −212, solo collider.</summary>
        private static void BuildStructure(Transform mapRoot)
        {
            int worldLayer = LayerMask.NameToLayer("World");
            AddColliderSlab(mapRoot, "Techo_Limite",
                new Vector3(0f, 20f, 575f), new Vector3(710f, 10f, 1350f), worldLayer);
            AddColliderSlab(mapRoot, "Suelo_Base",
                new Vector3(0f, -212f, 575f), new Vector3(710f, 10f, 1350f), worldLayer);
        }

        private static void AddColliderSlab(Transform parent, string name,
            Vector3 localPosition, Vector3 size, int layer)
        {
            GameObject slab = new GameObject(name);
            slab.transform.SetParent(parent, false);
            slab.transform.localPosition = localPosition;
            BoxCollider box = slab.AddComponent<BoxCollider>();
            box.size = size;
            SetLayerRecursive(slab, layer);
        }

        // ---------------------------------------------------------- columnas

        /// <summary>
        /// 11 sea stacks apilando segmentos de roca estilizada (4 tramos de
        /// diámetro decreciente, con deriva e inclinación) y derrubio al pie.
        /// </summary>
        private static void BuildColumns(Transform mapRoot, int worldLayer)
        {
            System.Random rng = new System.Random(Seed);
            Material matRoca = EnsureMatteRockMaterial();

            for (int i = 0; i < ColumnXZ.Length; i++)
            {
                // 6a: suelo MÍNIMO bajo la huella de la base (radio ~12 m); la
                // cota del centro en pendiente dejaba el primer tramo flotando
                // con aire visible (view_03, revisión visual del hito 6a).
                float groundY = MinFloorAt(ColumnXZ[i].x, ColumnXZ[i].y, 12f);

                GameObject column = new GameObject("Columna_" + (i + 1).ToString("00"));
                column.transform.SetParent(mapRoot, false);
                column.transform.localPosition = new Vector3(ColumnXZ[i].x, 0f, ColumnXZ[i].y);
                column.transform.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                SetLayerRecursive(column, worldLayer);

                // Diámetros decrecientes; se recortan si la columna asomaría
                // sobre y = +5.
                float grow = 0.85f + (float)rng.NextDouble() * 0.3f;
                float[] diameters = { 26f * grow, 19f * grow, 13f * grow, 9f * grow };
                float predictedTop = groundY - diameters[0] * 0.30f;
                foreach (float d in diameters) predictedTop += d * 0.55f;
                float cap = Mathf.Clamp((5f - groundY) / Mathf.Max(1f, predictedTop - groundY), 0.35f, 1f);

                float cursor = groundY - diameters[0] * 0.30f;
                Vector2 drift = Vector2.zero;
                for (int s = 0; s < diameters.Length; s++)
                {
                    float d = diameters[s] * cap;
                    if (s > 0)
                        drift += new Vector2((float)rng.NextDouble() * 3f - 1.5f,
                                             (float)rng.NextDouble() * 3f - 1.5f);

                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                        PolyRockPaths[(i * 4 + s) % PolyRockPaths.Length]);
                    if (prefab == null) continue;

                    Vector3 native = MeasureNativeSize(prefab);
                    GameObject seg = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    seg.name = "Tramo_" + (s + 1);
                    seg.transform.SetParent(column.transform, false);
                    seg.transform.localPosition = new Vector3(drift.x, cursor + d * 0.5f, drift.y);
                    seg.transform.localRotation = Quaternion.Euler(
                        (float)rng.NextDouble() * 10f - 5f, (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 10f - 5f);
                    seg.transform.localScale = new Vector3(
                        d / Mathf.Max(0.01f, native.x) * (0.9f + 0.2f * (float)rng.NextDouble()),
                        d / Mathf.Max(0.01f, native.y) * (0.9f + 0.2f * (float)rng.NextDouble()),
                        d / Mathf.Max(0.01f, native.z) * (0.9f + 0.2f * (float)rng.NextDouble()));
                    if (matRoca != null) Tint(seg, matRoca);
                    SetLayerRecursive(seg, worldLayer);
                    AddMeshColliders(seg);
                    FixNonUrpMaterials(seg);

                    cursor += d * 0.55f;
                }

                // Derrubio al pie (visual, sin collider).
                for (int r = 0; r < 3; r++)
                {
                    float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float rad = diameters[0] * 0.55f + 2f;
                    Vector2 offset = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rad;
                    PlaceVisualPolyRock(mapRoot, "Collar_" + (i + 1).ToString("00") + "_" + r,
                        new Vector3(ColumnXZ[i].x + offset.x, groundY - 0.8f, ColumnXZ[i].y + offset.y),
                        3f + (float)rng.NextDouble() * 2.5f, (float)rng.NextDouble() * 360f,
                        (i * 3 + r) % PolyRockPaths.Length);
                }
            }
        }

        // ---------------------------------------------------------- arcos

        /// <summary>
        /// Arcos de roca: anillo de dovelas estilizadas sobre dos bases anchas,
        /// con hueco pasable (~15 × 12 m). Irregular por construcción: cada
        /// dovela es una roca con rotación y escala propias.
        /// </summary>
        private static void BuildArches(Transform mapRoot, int worldLayer)
        {
            System.Random rng = new System.Random(Seed + 7);
            Material matRoca = EnsureMatteRockMaterial();

            for (int i = 0; i < ArchXZ.Length; i++)
            {
                float groundY = HeightAt(ArchXZ[i].x, ArchXZ[i].y);

                GameObject arch = new GameObject(ArchNames[i]);
                arch.transform.SetParent(mapRoot, false);
                arch.transform.localPosition = new Vector3(ArchXZ[i].x, groundY, ArchXZ[i].y);
                arch.transform.localRotation = Quaternion.Euler(0f, ArchYaw[i], 0f);
                SetLayerRecursive(arch, worldLayer);

                // Dovelas: semicírculo de 11 rocas, de 12º a 168º (r5: 11 y
                // más grandes para cerrar del todo las rendijas de la clave).
                // R7: una sola variante POR ARCO — con variantes mezcladas
                // siempre había una dovela beige/rosada que desentonaba.
                const float ringRadius = 10f;
                for (int d = 0; d < 11; d++)
                {
                    float ang = (12f + d * (156f / 10f)) * Mathf.Deg2Rad;
                    Vector3 local = new Vector3(Mathf.Cos(ang) * ringRadius,
                                                 Mathf.Sin(ang) * ringRadius + 2.5f, 0f);

                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                        PolyRockPaths[(i + 2) % PolyRockPaths.Length]);
                    if (prefab == null) continue;
                    Vector3 native = MeasureNativeSize(prefab);

                    GameObject keystone = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    keystone.name = "Dovela_" + (d + 1);
                    keystone.transform.SetParent(arch.transform, false);
                    keystone.transform.localPosition = local;
                    keystone.transform.localRotation = Quaternion.Euler(
                        (float)rng.NextDouble() * 20f - 10f,
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 20f - 10f);
                    // R7: la clave apenas sobresale — con +1,5 m leía como
                    // lápida apoyada en el anillo.
                    float dSize = 7.0f + (d == 5 ? 0.6f : 0f) + (float)rng.NextDouble() * 3.5f;
                    keystone.transform.localScale = new Vector3(
                        dSize / Mathf.Max(0.01f, native.x),
                        dSize / Mathf.Max(0.01f, native.y),
                        dSize / Mathf.Max(0.01f, native.z));
                    if (matRoca != null) Tint(keystone, matRoca);
                    SetLayerRecursive(keystone, worldLayer);
                    AddMeshColliders(keystone);
                    FixNonUrpMaterials(keystone);
                }

                // Bases anchas hundidas a ambos pies del arco.
                foreach (float side in new[] { -1f, 1f })
                {
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                        PolyRockPaths[(i * 2 + (side < 0f ? 0 : 1)) % PolyRockPaths.Length]);
                    if (prefab == null) continue;
                    Vector3 native = MeasureNativeSize(prefab);

                    GameObject baseRock = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    baseRock.name = side < 0f ? "Base_Oeste" : "Base_Este";
                    baseRock.transform.SetParent(arch.transform, false);
                    baseRock.transform.localPosition = new Vector3(side * 11.5f, 1.2f, 0f);
                    baseRock.transform.localRotation = Quaternion.Euler(
                        (float)rng.NextDouble() * 12f - 6f, (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 12f - 6f);
                    float bSize = 9f + (float)rng.NextDouble() * 2f;
                    baseRock.transform.localScale = new Vector3(
                        bSize / Mathf.Max(0.01f, native.x),
                        bSize / Mathf.Max(0.01f, native.y),
                        bSize / Mathf.Max(0.01f, native.z));
                    // Pies apoyados de verdad (r4): sin fórmula de pivote.
                    SnapMinToFloor(baseRock, groundY, 1.0f);

                    // R8: una segunda roca pegada a cada base para romper el
                    // bloque cúbico (leía "zócalo de hormigón").
                    GameObject cluster = AssetDatabase.LoadAssetAtPath<GameObject>(
                        PolyRockPaths[(i * 2 + (side < 0f ? 1 : 0) + 1) % PolyRockPaths.Length]);
                    if (cluster != null)
                    {
                        Vector3 native2 = MeasureNativeSize(cluster);
                        GameObject foot = (GameObject)PrefabUtility.InstantiatePrefab(cluster);
                        foot.name = side < 0f ? "Base_Oeste_Pie" : "Base_Este_Pie";
                        foot.transform.SetParent(arch.transform, false);
                        foot.transform.localPosition = new Vector3(
                            side * 13.2f, 0.6f, ((float)rng.NextDouble() * 4f - 2f));
                        foot.transform.localRotation = Quaternion.Euler(
                            (float)rng.NextDouble() * 14f - 7f, (float)rng.NextDouble() * 360f,
                            (float)rng.NextDouble() * 14f - 7f);
                        float fSize = 5.5f + (float)rng.NextDouble() * 1.5f;
                        foot.transform.localScale = new Vector3(
                            fSize / Mathf.Max(0.01f, native2.x),
                            fSize / Mathf.Max(0.01f, native2.y),
                            fSize / Mathf.Max(0.01f, native2.z));
                        if (matRoca != null) Tint(foot, matRoca);
                        SetLayerRecursive(foot, worldLayer);
                        AddMeshColliders(foot);
                        FixNonUrpMaterials(foot);
                        SnapMinToFloor(foot, groundY, 0.6f);
                    }
                    if (matRoca != null) Tint(baseRock, matRoca);
                    SetLayerRecursive(baseRock, worldLayer);
                    AddMeshColliders(baseRock);
                    FixNonUrpMaterials(baseRock);
                }

                // Derrubio a los pies (visual).
                for (int r = 0; r < 2; r++)
                {
                    float side = (r == 0) ? -1f : 1f;
                    PlaceVisualPolyRock(mapRoot, ArchNames[i] + "_Derrubio_" + r,
                        new Vector3(ArchXZ[i].x + side * 14f, groundY - 0.5f,
                            ArchXZ[i].y + ((float)rng.NextDouble() * 4f - 2f)),
                        3.5f + (float)rng.NextDouble() * 2f, (float)rng.NextDouble() * 360f,
                        (i * 2 + r) % PolyRockPaths.Length);
                }

                // Luz del portal de la fosa (r7): al SUR del arco e iluminando
                // la cara que el jugador ve — el foco central caía sobre la
                // cara interior de la pata derecha, que sigue leyendo negro.
                if (i == 3)
                {
                    GameObject lightGo = new GameObject("Luz_Portal");
                    lightGo.transform.SetParent(mapRoot, false);
                    lightGo.transform.localPosition = new Vector3(8f, -95f, 955f);
                    Light portalLight = lightGo.AddComponent<Light>();
                    portalLight.type = LightType.Point;
                    portalLight.color = new Color(0.45f, 0.80f, 0.90f);
                    portalLight.range = 80f;
                    portalLight.intensity = 5f;
                    portalLight.shadows = LightShadows.Soft;
                }
            }
        }

        // ---------------------------------------------------------- rocas

        /// <summary>23 rocas de juego con collider, hundidas ~30 % en el terreno.</summary>
        private static void BuildRocks(Transform mapRoot, int worldLayer)
        {
            System.Random rng = new System.Random(Seed + 13);
            Material matRoca = EnsureMatteRockMaterial();
            for (int i = 0; i < RockXZ.Length; i++)
            {
                string path = PolyRockPaths[i % PolyRockPaths.Length];
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                {
                    Debug.LogError("OceanMapSetup: no se encuentra " + path);
                    continue;
                }

                Vector3 native = MeasureNativeSize(prefab);
                float target = i < 6 ? 9f + (float)rng.NextDouble() * 5f    // bahía
                    : i < 19 ? 6f + (float)rng.NextDouble() * 4f             // terrazas y minas
                    : 5f + (float)rng.NextDouble() * 3f;                     // fosa

                GameObject rock = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                rock.name = "Roca_" + (i + 1).ToString("00");
                rock.transform.SetParent(mapRoot, false);

                float groundY = MinFloorAt(RockXZ[i].x, RockXZ[i].y, target * 0.5f);
                rock.transform.localScale = new Vector3(
                    target / Mathf.Max(0.01f, native.x) * (0.85f + 0.3f * (float)rng.NextDouble()),
                    target / Mathf.Max(0.01f, native.y) * (0.85f + 0.3f * (float)rng.NextDouble()),
                    target / Mathf.Max(0.01f, native.z) * (0.85f + 0.3f * (float)rng.NextDouble()));
                rock.transform.localPosition = new Vector3(RockXZ[i].x, groundY, RockXZ[i].y);
                rock.transform.localRotation = Quaternion.Euler(
                    (float)rng.NextDouble() * 8f - 4f,
                    (float)rng.NextDouble() * 360f,
                    (float)rng.NextDouble() * 8f - 4f);
                // Apoyado agnóstico de pivote (r4): los prefabs de PolyOne no
                // tienen el pivote en la base y la fórmula por altura nativa
                // dejaba rocas suspendidas; se apoya el bounds mínimo real.
                SnapMinToFloor(rock, groundY, target * 0.35f);
                if (matRoca != null) Tint(rock, matRoca);
                SetLayerRecursive(rock, worldLayer);
                AddMeshColliders(rock);
                FixNonUrpMaterials(rock);
            }
        }

        /// <summary>Roca estilizada puramente visual (dressing, sin collider).
        /// La Y se calcula con suelo mínimo bajo la huella: nunca flota.</summary>
        private static void PlaceVisualPolyRock(Transform mapRoot, string name, Vector3 localPosition,
            float targetSize, float yaw, int variantIndex)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                PolyRockPaths[Mathf.Clamp(variantIndex, 0, PolyRockPaths.Length - 1)]);
            if (prefab == null) return;

            Vector3 native = MeasureNativeSize(prefab);
            GameObject rock = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            rock.name = name;
            rock.transform.SetParent(mapRoot, false);
            float floorY = MinFloorAt(localPosition.x, localPosition.z, targetSize * 0.45f);
            rock.transform.localPosition = new Vector3(localPosition.x, floorY, localPosition.z);
            rock.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            rock.transform.localScale = new Vector3(
                targetSize / Mathf.Max(0.01f, native.x),
                targetSize / Mathf.Max(0.01f, native.y),
                targetSize / Mathf.Max(0.01f, native.z));
            SnapMinToFloor(rock, floorY, targetSize * 0.28f);
            Tint(rock, EnsureMatteRockMaterial());
            StripColliders(rock);
            FixNonUrpMaterials(rock);
        }

        /// <summary>
        /// Roca de jamba de las puertas de minas (hito 6a): igual que la visual,
        /// pero SÓLIDA — capa World y MeshCollider. Las jambas definen el paso
        /// de cada puerta: si el casco las atraviesa, la puerta deja de filtrar.
        /// </summary>
        private static void PlaceGateRock(Transform mapRoot, string name, Vector3 localPosition,
            float targetSize, float yaw, int variantIndex, int worldLayer)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                PolyRockPaths[Mathf.Clamp(variantIndex, 0, PolyRockPaths.Length - 1)]);
            if (prefab == null) return;

            Vector3 native = MeasureNativeSize(prefab);
            GameObject rock = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            rock.name = name;
            rock.transform.SetParent(mapRoot, false);
            float floorY = MinFloorAt(localPosition.x, localPosition.z, targetSize * 0.45f);
            rock.transform.localPosition = new Vector3(localPosition.x, floorY, localPosition.z);
            rock.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            rock.transform.localScale = new Vector3(
                targetSize / Mathf.Max(0.01f, native.x),
                targetSize / Mathf.Max(0.01f, native.y),
                targetSize / Mathf.Max(0.01f, native.z));
            SnapMinToFloor(rock, floorY, targetSize * 0.28f);
            Tint(rock, EnsureMatteRockMaterial());
            SetLayerRecursive(rock, worldLayer);
            AddMeshColliders(rock);
            FixNonUrpMaterials(rock);
        }

        /// <summary>
        /// Suelo más bajo bajo la huella del objeto (centro y cuatro extremos):
        /// en pendiente, la cota del centro deja los bordes en el aire; con el
        /// mínimo garantizado, alguna parte de la roca siempre toca terreno.
        /// </summary>
        private static float MinFloorAt(float x, float z, float radius)
        {
            float min = HeightAt(x, z);
            min = Mathf.Min(min, HeightAt(x - radius, z));
            min = Mathf.Min(min, HeightAt(x + radius, z));
            min = Mathf.Min(min, HeightAt(x, z - radius));
            min = Mathf.Min(min, HeightAt(x, z + radius));
            return min;
        }

        /// <summary>
        /// Apoya un objeto en el suelo usando el bounds real del renderer,
        /// agnóstico de dónde esté el pivote del prefab (r4: los prefabs de
        /// PolyOne tienen pivotes variados y las fórmulas por altura nativa
        /// dejaban rocas flotando con aire visible). Mueve el objeto para que
        /// su punto más bajo quede a floorY - sink.
        /// </summary>
        private static void SnapMinToFloor(GameObject go, float floorY, float sink)
        {
            Renderer renderer = go.GetComponentInChildren<Renderer>();
            if (renderer == null) return;
            // r18: HeightAt devuelve Y de MAPA pero bounds es mundial: el
            // objetivo se convierte con la Y real de la RAÍZ del mapa (el
            // MapRoot), donde vive el origen del sistema de diseño.
            // 6a: usar la Y del padre INMEDIATO duplicaba la Y de diseño en
            // hijos de hijos (las bases de los arcos, colgadas del GO del arco
            // que ya lleva su groundY) y las enterraba decenas de metros.
            Transform designRoot = go.transform;
            while (designRoot.parent != null) designRoot = designRoot.parent;
            float delta = (floorY + designRoot.position.y - sink) - renderer.bounds.min.y;
            Vector3 p = go.transform.position;
            go.transform.position = new Vector3(p.x, p.y + delta, p.z);
        }

        /// <summary>
        /// Copia mate del material de las rocas de PolyOne: su specular reventaba
        /// a blanco con la direccional y la textura es más clara que la paleta
        /// submarina (revisión r2: dovelas "de mármol"). Idempotente (r7): el
        /// asset existente conservaba el albedo oscuro de r2 y con él TODAS las
        /// caras en sombra caían a negro; se reasignan SIEMPRE base y brillo.
        /// </summary>
        private static Material EnsureMatteRockMaterial()
        {
            string path = MaterialFolder + "/Mat_PolyRocks_Mate.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = existing == null;
            Material copy = existing;
            if (created)
            {
                Material source = AssetDatabase.LoadAssetAtPath<Material>(
                    "Assets/PolyOne/Rocks Stylized/Materials/Rocks Stylized_M.mat");
                if (source == null) return null;
                copy = new Material(source);
                copy.name = "Mat_PolyRocks_Mate";
            }
            copy.SetFloat("_Smoothness", 0.08f);
            copy.SetColor("_BaseColor", new Color(0.58f, 0.60f, 0.66f));
            if (created) AssetDatabase.CreateAsset(copy, path);
            else EditorUtility.SetDirty(copy);
            AssetDatabase.SaveAssets();
            return copy;
        }

        // ------------------------------------------------------ corrientes

        private static void BuildCurrents(Transform mapRoot, int hullLayer)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CurrentPrefabPath);
            if (prefab == null)
            {
                Debug.LogError("OceanMapSetup: no se encuentra " + CurrentPrefabPath);
                return;
            }

            for (int i = 0; i < CurrentPositions.Length; i++)
            {
                CurrentConfig config = AssetDatabase.LoadAssetAtPath<CurrentConfig>(CurrentConfigPaths[i]);
                GameObject current = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                current.name = CurrentNames[i];
                current.transform.SetParent(mapRoot, false);
                current.transform.localPosition = CurrentPositions[i];
                current.transform.localScale = CurrentSizes[i];

                SerializedObject serialized = new SerializedObject(current.GetComponent<CurrentVolume>());
                serialized.FindProperty("config").objectReferenceValue = config;
                serialized.FindProperty("hullMask.m_Bits").intValue = 1 << hullLayer;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                AddCurrentVisuals(mapRoot, i, CurrentPositions[i], CurrentSizes[i],
                    config != null ? config.force : Vector3.zero);
            }
        }

        /// <summary>
        /// Visuales de la corriente (revisión r2): motas de sedimento en
        /// suspensión, pequeñas y de bajo contraste, repartidas por el volumen.
        /// Los hilos cian finos leían como gizmo de depuración.
        /// </summary>
        private static void AddCurrentVisuals(Transform mapRoot, int index,
            Vector3 center, Vector3 size, Vector3 force)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Sedimento.mat");
            if (mat == null || force.sqrMagnitude < 0.001f) return;

            bool vertical = Mathf.Abs(force.y) > 0.1f;
            System.Random rng = new System.Random(Seed + 61 + index);
            // 6a (revisión visual): a 22/26 motas la corriente era imperceptible
            // para el jugador; se sube la densidad sin tocar el tamaño para no
            // recaer en las "canicas" de r7.
            int count = vertical ? 30 : 34;

            for (int i = 0; i < count; i++)
            {
                GameObject mote = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                mote.name = "Flujo_" + index.ToString("00") + "_" + i.ToString("00");
                Object.DestroyImmediate(mote.GetComponent<Collider>());
                mote.GetComponent<MeshRenderer>().sharedMaterial = mat;
                mote.transform.SetParent(mapRoot, false);
                mote.transform.localPosition = new Vector3(
                    center.x + ((float)rng.NextDouble() * 2f - 1f) * size.x * 0.40f,
                    center.y + ((float)rng.NextDouble() * 2f - 1f) * size.y * 0.40f,
                    center.z + ((float)rng.NextDouble() * 2f - 1f) * size.z * 0.40f);
                // R7: motas de sedimento diminutas — de 0,12-0,42 m leían como
                // canicas azules a 3-15 m del periscopio.
                float s = 0.04f + (float)rng.NextDouble() * 0.06f;
                mote.transform.localScale = Vector3.one * s;
            }
        }

        // ---------------------------------------------------------- minas

        /// <summary>
        /// Minas en puertas con cadenas de fondeo hasta el suelo. El worldLayer
        /// llega de Generate() para las jambas sólidas (hito 6a).
        /// </summary>
        private static void BuildMines(Transform mapRoot, int worldLayer)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MinePrefabPath);
            if (prefab == null)
            {
                Debug.LogError("OceanMapSetup: no se encuentra " + MinePrefabPath);
                return;
            }

            Material matCadena = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Cadena.mat");
            Material matAncla = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Ancla_Mina.mat");

            for (int i = 0; i < MinePositions.Length; i++)
            {
                GameObject mine = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                mine.name = "Mina_" + (i + 1).ToString("00");
                mine.transform.SetParent(mapRoot, false);
                mine.transform.localPosition = MinePositions[i];

                // r11: minas GRANDES y variadas — el prefab trae escala ×3 en
                // su raíz; se multiplica, no se sustituye.
                System.Random rngSize = new System.Random(Seed + 131 + i * 7);
                mine.transform.localScale *= 1.15f + (float)rngSize.NextDouble() * 0.30f;

                // Banda de aviso (r9): fina — la de 0,14 m cruzaba el disco y
                // las minas leían como piruletas, no como peligro.
                // R13: los aros del prefab tienen radio nativo MAYOR que el
                // cuerpo y a cualquier escala asoman como púa. Fuera: el
                // peligro lee de la silueta y las cadenas.
                foreach (string ringName in new[] { "Ring", "Ring2" })
                {
                    Transform ring = mine.transform.Find(ringName);
                    if (ring != null) ring.gameObject.SetActive(false);
                }

                // Cadena y ancla como hermanas de la mina (visual, sin collider):
                // así no heredan la escala ×3 del prefab de la mina. R7: los
                // eslabones SOLAPAN un 30 % con inclinación ±8º — en r6 quedaba
                // aire entre ellos y a 10-20 m leía como línea de puntos.
                float floorY = HeightAt(MinePositions[i].x, MinePositions[i].z);
                float chainTop = MinePositions[i].y - 2.2f;
                if (chainTop - floorY > 2f && matCadena != null)
                {
                    float length = chainTop - floorY;
                    const int links = 9;
                    float linkLen = length / links;
                    const float tilt = 1.2f;
                    float tiltCos = Mathf.Cos(tilt * Mathf.Deg2Rad);
                    for (int s = 0; s < links; s++)
                    {
                        GameObject link = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        link.name = "Cadena_Mina_" + (i + 1).ToString("00") + "_" + (s + 1);
                        Object.DestroyImmediate(link.GetComponent<Collider>());
                        link.GetComponent<MeshRenderer>().sharedMaterial = matCadena;
                        link.transform.SetParent(mapRoot, false);
                        // R16: cadena RECTA y continua — el offset lateral
                        // alternado creaba huecos visibles entre eslabones, y
                        // nace SOBRE la placa del ancla (antes la atravesaba).
                        float baseY = floorY + 0.45f + s * linkLen;
                        // R17: comba de catenaria — recta leía "poste".
                        float t = (links > 1) ? (float)s / (links - 1) : 0.5f;
                        float sagX = Mathf.Sin(t * Mathf.PI) * -0.7f;
                        link.transform.localPosition = new Vector3(
                            MinePositions[i].x + sagX,
                            baseY + linkLen * 0.5f * tiltCos,
                            MinePositions[i].z);
                        link.transform.localRotation = Quaternion.Euler(
                            (s % 2 == 0 ? 1f : -1f) * tilt, 0f, (s % 2 == 0 ? 1f : -1f) * tilt);
                        // R8: ritmo de cadena: eslabones alternos finos y
                        // gruesos, casi continuos a distancia de periscopio.
                        // R11: más gruesos, a juego con las minas grandes.
                        float linkW = (s % 2 == 0) ? 0.26f : 0.17f;
                        link.transform.localScale = new Vector3(
                            linkW,
                            linkLen * 0.62f / tiltCos,
                            linkW);
                    }

                    GameObject anchor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    anchor.name = "Ancla_Mina_" + (i + 1).ToString("00");
                    Object.DestroyImmediate(anchor.GetComponent<Collider>());
                    anchor.GetComponent<MeshRenderer>().sharedMaterial =
                        matAncla != null ? matAncla : matCadena;
                    anchor.transform.SetParent(mapRoot, false);
                    anchor.transform.localPosition = new Vector3(MinePositions[i].x,
                        floorY + 0.15f, MinePositions[i].z);
                    anchor.transform.localRotation = Quaternion.Euler(0f, i * 23f, 0f);
                    anchor.transform.localScale = new Vector3(2.1f, 0.9f, 2.1f);
                }
            }

            // Flancos de las puertas (r6): rocas de 9-11 m JUSTO FUERA del
            // extremo de cada línea de minas, como la jamba de la puerta. En r5
            // quedaron entre las minas de la línea y nadie veía el hueco.
            // 6a: SÓLIDAS — son la jamba que define el paso; al ser visibles
            // pero atravesables, el jugador esquivaba la puerta por la roca.
            Vector2[] gateFlanks =
            {
                new Vector2(68f, 740f),     // puerta A: línea −78…60, hueco x > 60
                new Vector2(-48f, 790f),   // puerta B: línea −40…96, hueco x < −40
                new Vector2(50f, 840f)      // puerta C: línea −60…42, hueco x > 42
            };
            float[] gateSizes = { 9f, 10f, 11f };
            for (int g = 0; g < gateFlanks.Length; g++)
            {
                float groundY = MinFloorAt(gateFlanks[g].x, gateFlanks[g].y, 6f);
                PlaceGateRock(mapRoot, "Hito_Puerta_" + (char)('A' + g),
                    new Vector3(gateFlanks[g].x, groundY, gateFlanks[g].y),
                    gateSizes[g], (float)(g * 41.0), (g * 5 + 3) % PolyRockPaths.Length, worldLayer);
            }
        }

        // ------------------------------------------- picos y agujas (r11)

        /// <summary>Coloca una aguja/formation de roca vertical (r11).</summary>
        private static void PlaceSpire(Transform mapRoot, int worldLayer, string name,
            Vector2 xz, float height, float thickness, int variant, System.Random rng)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                SpirePaths[Mathf.Clamp(variant, 0, SpirePaths.Length - 1)]);
            if (prefab == null)
            {
                Debug.LogError("OceanMapSetup: no se encuentra el prefab de aguja " + variant);
                return;
            }
            Vector3 native = MeasureNativeSize(prefab);
            GameObject spire = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            spire.name = name;
            spire.transform.SetParent(mapRoot, false);
            float groundY = MinFloorAt(xz.x, xz.y, 4f);
            spire.transform.localPosition = new Vector3(xz.x, groundY, xz.y);
            spire.transform.localRotation = Quaternion.Euler(
                (float)rng.NextDouble() * 6f - 3f, (float)rng.NextDouble() * 360f,
                (float)rng.NextDouble() * 6f - 3f);
            float spread = height * 0.26f * thickness;
            spire.transform.localScale = new Vector3(
                spread / Mathf.Max(0.01f, native.x),
                height / Mathf.Max(0.01f, native.y),
                spread / Mathf.Max(0.01f, native.z));
            // R12: FixNonUrp ANTES del tinte — convierte el Standard de la
            // paleta y luego se tiñe; en el orden anterior deshacía el tinte
            // y las agujas salian negras.
            FixNonUrpMaterials(spire);
            Tint(spire, EnsureMatteRockMaterial());
            SetLayerRecursive(spire, worldLayer);
            AddMeshColliders(spire);
            // R17: apoyo por CONTACTO, no por porcentaje — el hundimiento por
            // fraccion de altura es dependiente del pivote del prefab y dejo
            // panzas voladas. Bounds.min a MinFloorAt(huella) - 0,5 m: la roca
            // TOCA el suelo sea cual sea su forma y su pivote (criterio de
            // cierre del revisor: que toque, no cuanto se hunda).
            SnapMinToFloor(spire, MinFloorAt(xz.x, xz.y, spread * 0.5f + 1f), 0.5f);
        }

        /// <summary>
        /// Picos basálticos y formaciones de columnas DENTRO del corredor
        /// (r11): agujas de 18-26 m con collider que hacen de slalom — volar
        /// bajo tiene recompensa y castigo. Posiciones a mano, fuera de los
        /// huecos de las puertas de minas y de los arcos.
        /// </summary>
        private static void BuildSpires(Transform mapRoot, int worldLayer)
        {
            System.Random rng = new System.Random(Seed + 151);
            (Vector2, float, float, int)[] spires =
            {
                (new Vector2(-38f, 300f), 20f, 1.0f, 0),     // paso de arcos
                (new Vector2(30f, 345f), 24f, 0.9f, 2),
                (new Vector2(-45f, 470f), 18f, 1.1f, 1),      // terraza 1
                (new Vector2(52f, 505f), 26f, 0.85f, 0),
                (new Vector2(-20f, 535f), 22f, 1.0f, 3),
                (new Vector2(40f, 585f), 24f, 1.0f, 2),       // terraza 2
                (new Vector2(-42f, 620f), 20f, 1.05f, 0),
                (new Vector2(35f, 675f), 26f, 0.9f, 1),       // terraza 3
                (new Vector2(-30f, 700f), 18f, 1.0f, 3),
                (new Vector2(-52f, 998f), 22f, 1.0f, 0),     // meseta de la fosa (r14: fuera del vertedero)
                (new Vector2(46f, 1010f), 26f, 0.95f, 2)
            };
            int i = 0;
            foreach (var s in spires)
            {
                PlaceSpire(mapRoot, worldLayer, "Aguja_" + (++i).ToString("00"),
                    s.Item1, s.Item2, s.Item3, s.Item4, rng);
            }
        }

        // -------------------------------------------------- gruta (r11)

        /// <summary>
        /// Gruta del tesoro (r11): la fosa se cubre con un techo de losas XXL
        /// de roca entre z 1102 y 1247, a ~35 m sobre el suelo — la sala del
        /// tesoro pasa de pozo abierto a CUEVA cuya única entrada (minada)
        /// está en la boca. Losas con collider y un tapón invisible encima:
        /// no se entra por arriba, solo enhebrando la boca.
        /// </summary>
        private static void BuildGrotto(Transform mapRoot, int worldLayer)
        {
            Material matRoca = EnsureMatteRockMaterial();
            System.Random rng = new System.Random(Seed + 173);

            // Sello superior de la gruta (solo collider, invisible): una
            // escalera de tapones que SIGUE LA PENDIENTE de la bajada (meseta
            // −140 → fondo −190), cada uno a suelo+30 y solapados en Z. Sin
            // esto, un hueco entre losas dejaría colarse al "desván".
            for (int t = 0; t < 7; t++)
            {
                float zt = 1058f + t * 32f;
                float yt = MinFloorAt(0f, zt, 22f) + 30f;
                AddColliderSlab(mapRoot, "Gruta_Tapon_" + (t + 1),
                    new Vector3(0f, yt, zt), new Vector3(110f, 8f, 46f), worldLayer);
            }

            // Techo: dos hileras de losas gigantes solapadas que SIGUEN LA
            // PENDIENTE, desde la garganta de entrada (z 1044) hasta el fondo
            // (z 1247) — la boca es un vano alto que se va cerrando hacia el
            // interior.
            for (int i = -2; i < 6; i++)
            {
                float z = 1102f + i * 29f;
                for (int row = 0; row < 2; row++)
                {
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                        BigRoofPaths[(i * 2 + row + BigRoofPaths.Length * 4) % BigRoofPaths.Length]);
                    if (prefab == null) continue;
                    Vector3 native = MeasureNativeSize(prefab);
                    GameObject slab = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    slab.name = "Gruta_Techo_" + i.ToString("00") + "_" + ((row == 0) ? "W" : "E");
                    slab.transform.SetParent(mapRoot, false);
                    float slabX = row == 0 ? -21f : 21f;
                    slab.transform.localRotation = Quaternion.Euler(
                        (float)rng.NextDouble() * 24f - 12f,
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 24f - 12f);
                    // R12: losas FINAS y ALTAS — con 64-80 m y 0,7 de grosor
                    // la cara inferior caia bajo la cota del tesoro y lo tapaba
                    // en las tres vistas. Ahora: grosor 0,35 y cara inferior a
                    // suelo+30. Las dos filas en x ±24 dejan un vano de luz
                    // sobre la plaza (el tesoro se ve desde dentro).
                    float cover = 44f + (float)rng.NextDouble() * 12f;
                    float thickness = cover * 0.35f;
                    float bottom = MinFloorAt(slabX, z, 20f) + 30f;
                    slab.transform.localPosition = new Vector3(slabX, bottom + thickness * 0.5f, z);
                    slab.transform.localScale = new Vector3(
                        cover / Mathf.Max(0.01f, native.x),
                        thickness / Mathf.Max(0.01f, native.y),
                        cover / Mathf.Max(0.01f, native.z));
                    FixNonUrpMaterials(slab);
                    if (matRoca != null) Tint(slab, matRoca);
                    SetLayerRecursive(slab, worldLayer);
                    AddMeshColliders(slab);
                }
            }

            // Jambas de la boca: columnas basálticas enmarcando la entrada.
            PlaceSpire(mapRoot, worldLayer, "Gruta_Jamba_O", new Vector2(-31f, 1091f), 30f, 1.15f, 0, rng);
            PlaceSpire(mapRoot, worldLayer, "Gruta_Jamba_E", new Vector2(31f, 1091f), 30f, 1.15f, 2, rng);

            // R17: talud de derrubio al pie de la boca. El canto sur del
            // techo cuelga ~30 m sobre la arena de la boca y, con las paredes
            // tragadas por la niebla, su silueta leía como losa flotante
            // (cuatro rondas de "bloque gris" en view_15). Un canchal pegado
            // a las paredes y al labio sur aterriza el techo en la silueta:
            // la boca lee cueva. Sin collider: el peligro de la boca son las
            // minas, y el carril central (x -12..+12) queda libre.
            (Vector2, float, float, int)[] talus =
            {
                (new Vector2(-46f, 1072f), 9f,  15f,  3),   // junto al muelle, oeste
                (new Vector2(-52f, 1083f), 13f, 210f, 6),   // pared oeste de la boca
                (new Vector2(-58f, 1094f), 11f, 95f,  1),   // esquina NO
                (new Vector2(44f, 1076f),  12f, 300f, 4),   // pared este de la boca
                (new Vector2(45f, 1091f),  9f,  40f,  8),   // esquina NE
                (new Vector2(-17f, 1030f), 10f, 160f, 2),   // labio sur, oeste del carril
                (new Vector2(16f, 1035f),  12f, 275f, 5)    // labio sur, este del carril
            };
            int ti = 0;
            foreach (var tr in talus)
            {
                PlaceVisualPolyRock(mapRoot, "Boca_Derrubio_" + (++ti).ToString("00"),
                    new Vector3(tr.Item1.x, 0f, tr.Item1.y), tr.Item2, tr.Item3, tr.Item4);
            }

            // Luces de la gruta: dos focos teal que modelan el interior.
            for (int l = 0; l < 2; l++)
            {
                GameObject luzGo = new GameObject("Luz_Gruta_" + (l + 1));
                luzGo.transform.SetParent(mapRoot, false);
                luzGo.transform.localPosition = new Vector3(l == 0 ? -6f : 8f, -165f, l == 0 ? 1120f : 1200f);
                Light luz = luzGo.AddComponent<Light>();
                luz.type = LightType.Point;
                luz.color = new Color(0.40f, 0.72f, 0.82f);
                luz.range = 55f;
                luz.intensity = 2f;
                luz.shadows = LightShadows.None;
            }
        }
    }
}
