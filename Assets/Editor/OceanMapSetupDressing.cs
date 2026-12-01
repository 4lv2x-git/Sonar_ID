using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Environment;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Vestido y validación del mapa OceanMap (persona A): flora (corales y
    /// kelp de malla propia), muelle hundido, plaza del tesoro, validación de
    /// escena y helpers compartidos. Parte partial de OceanMapSetup.cs.
    /// </summary>
    public static partial class OceanMapSetup
    {
        // ---------------------------------------------------------- flora

        /// <summary>
        /// Flora submarina: matas de coral bajo (bushes tintados), corales
        /// pequeños de colores (flowers), kelp de malla propia, guijarros y
        /// conchas sueltas. Todo sin collider (dressing).
        /// </summary>
        private static void BuildFlora(Transform mapRoot)
        {
            System.Random rng = new System.Random(Seed + 29);
            Material[] bushPalette =
            {
                AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Flora_Kelp.mat"),
                AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Flora_KelpOscuro.mat"),
                AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Flora_Teal.mat"),
                AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Coral_Apagado.mat"),
                AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Coral_Terro.mat")
            };

            // Matas de coral bajo: (centro xz, radio, cuántas). Revisión r3: sin
            // flores — leían como jardín y eran lo más saturado del cuadro.
            (Vector2, float, int)[] clusters =
            {
                (new Vector2(-140f, 60f), 14f, 6),      // bahía oeste
                (new Vector2(180f, 20f), 16f, 6),        // bahía este
                (new Vector2(-70f, 180f), 12f, 5),      // entrada del paso
                (new Vector2(65f, 210f), 12f, 5),
                (new Vector2(0f, 470f), 22f, 9),        // terraza 1
                (new Vector2(0f, 585f), 22f, 9),        // terraza 2
                (new Vector2(0f, 665f), 20f, 8),        // terraza 3
                (new Vector2(-120f, 780f), 14f, 4),     // borde del campo de minas
                (new Vector2(130f, 830f), 14f, 4),
                (new Vector2(0f, 1060f), 18f, 7),       // meseta de la fosa
                (new Vector2(0f, 1180f), 14f, 5)        // alrededor del tesoro
            };

            int placed = 0;
            foreach (var cluster in clusters)
            {
                for (int i = 0; i < cluster.Item3; i++)
                {
                    float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float rad = (float)rng.NextDouble() * cluster.Item2;
                    float x = cluster.Item1.x + Mathf.Cos(ang) * rad;
                    float z = cluster.Item1.y + Mathf.Sin(ang) * rad;
                    float y = HeightAt(x, z);

                    // Montículo de coral (r6): 4 lóbulos grandes a ras de suelo.
                    // En r5 eran tan pequeños que apenas aparecían y los pocos
                    // visibles leían como piedras sueltas.
                    GameObject mound = new GameObject("Flora_Coral_" + (++placed).ToString("00"));
                    mound.transform.SetParent(mapRoot, false);
                    mound.transform.localPosition = new Vector3(x, y, z);
                    mound.transform.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    Material mat = bushPalette[placed % bushPalette.Length];
                    if (mat == null) continue;
                    for (int lobe = 0; lobe < 4; lobe++)
                    {
                        GameObject blob = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        Object.DestroyImmediate(blob.GetComponent<Collider>());
                        blob.name = "Lobulo_" + (lobe + 1);
                        blob.transform.SetParent(mound.transform, false);
                        float ox = new[] { 0f, -1.4f, 1.5f, -0.6f }[lobe];
                        float oz = new[] { 0f, 0.8f, 0.2f, -1.6f }[lobe];
                        blob.transform.localPosition = new Vector3(ox, 0f, oz);
                        // 6a: bun en vez de placa (1.0-1.5 → 1.9-2.7 de alto):
                        // achatados leían como cajas de aristas rectas a 40-50 m
                        // (view_13, dos rondas de revisión visual).
                        blob.transform.localScale = new Vector3(
                            2.2f + (float)rng.NextDouble() * 1.2f,
                            1.9f + (float)rng.NextDouble() * 0.8f,
                            2.2f + (float)rng.NextDouble() * 1.2f);
                        blob.GetComponent<MeshRenderer>().sharedMaterial = mat;
                        FixNonUrpMaterials(blob);
                    }
                    SnapMinToFloor(mound, y, 0.35f);
                }
            }

            // Bosques de kelp (r8): TODAS las bolsas dentro del corredor y a
            // menos de 50 m de alguna cámara — con niebla 0.013 un sujeto a
            // más de 50 m no existe en el periscopio.
            Mesh kelpMesh = EnsureKelpMesh();
            Material kelpMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Kelp_Malla.mat");
            // r18: densidad pedida por el usuario — de 5 bolsas/62 matas a
            // 9 bolsas/122 matas cubriendo bahía, paso de arcos, las tres
            // terrazas, la aproximación a las minas y la meseta de la fosa.
            (Vector2, int)[] kelpForests =
            {
                (new Vector2(-40f, 60f), 16),     // bahía oeste (view_02 a 25 m)
                (new Vector2(30f, 30f), 12),      // bahía este
                (new Vector2(40f, 45f), 10),      // boca de la bahía (r12: fuera del sea stack)
                (new Vector2(-30f, 225f), 12),    // paso: antes del arco 1
                (new Vector2(0f, 445f), 20),      // terraza 1 (views 06/13)
                (new Vector2(45f, 530f), 14),     // terraza 2 (este)
                (new Vector2(-45f, 635f), 14),    // terraza 3, junto al arco (view_07)
                (new Vector2(-25f, 705f), 12),     // aproximación al campo de minas
                (new Vector2(-20f, 1000f), 12)    // meseta de la fosa (vertedero)
            };
            int kelp = 0;
            if (kelpMesh != null && kelpMat != null)
            {
                foreach (var forest in kelpForests)
                {
                    for (int i = 0; i < forest.Item2; i++)
                    {
                        float x = forest.Item1.x + ((float)rng.NextDouble() * 2f - 1f) * 26f;
                        float z = forest.Item1.y + ((float)rng.NextDouble() * 2f - 1f) * 26f;
                        float y = HeightAt(x, z);

                        GameObject stalk = new GameObject("Kelp_" + (++kelp).ToString("00"));
                        stalk.transform.SetParent(mapRoot, false);
                        stalk.transform.localPosition = new Vector3(x, y - 0.2f, z);
                        stalk.transform.localRotation = Quaternion.Euler(
                            (float)rng.NextDouble() * 8f - 4f, (float)rng.NextDouble() * 360f,
                            (float)rng.NextDouble() * 8f - 4f);
                        stalk.transform.localScale = Vector3.one * (0.7f + (float)rng.NextDouble() * 0.7f);
                        stalk.AddComponent<MeshFilter>().sharedMesh = kelpMesh;
                        MeshRenderer renderer = stalk.AddComponent<MeshRenderer>();
                        renderer.sharedMaterial = kelpMat;
                    }
                }
            }

            // Guijarros sueltos por el lecho (visual).
            GameObject tinyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RpgRocksTinyPath);
            if (tinyPrefab != null)
            {
                for (int i = 0; i < 24; i++)
                {
                    float x = -200f + (float)rng.NextDouble() * 400f;
                    float z = -40f + (float)rng.NextDouble() * 1240f;
                    // Zona del muelle exenta de guijarros (r2: caían sobre el tablero).
                    if (x > -42f && x < -22f && z > 1065f && z < 1105f) continue;
                    float y = HeightAt(x, z);
                    GameObject tiny = (GameObject)PrefabUtility.InstantiatePrefab(tinyPrefab);
                    tiny.name = "Guijarro_" + (i + 1).ToString("00");
                    tiny.transform.SetParent(mapRoot, false);
                    tiny.transform.localPosition = new Vector3(x, y - 0.1f, z);
                    tiny.transform.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    tiny.transform.localScale = Vector3.one * (0.8f + (float)rng.NextDouble() * 1.6f);
                    StripColliders(tiny);
                    FixNonUrpMaterials(tiny);
                    // 6a (revisión visual): el material convertido de estas
                    // rocas RPG era claro y plano y leía como placa placeholder
                    // blanca (view_05); al mate de rocas del mapa.
                    Tint(tiny, EnsureMatteRockMaterial());
                    // Apoyado por bounds (r4): el pivote del prefab no está en la
                    // base y a ojos del periscopio quedaban flotando. Hundido
                    // 0,3 m: en pendiente el centro del bounds queda alto.
                    SnapToFloor(tiny, y, 0.3f);
                }
            }

            // Conchas sueltas por bahía y terrazas (visual). r11: las que
            // quedaban dentro de las paredes se traen al corredor.
            Vector2[] shellSpots =
            {
                new Vector2(-55f, 35f), new Vector2(35f, 5f), new Vector2(120f, 25f),
                new Vector2(30f, 460f), new Vector2(-45f, 480f),
                new Vector2(55f, 670f),
                new Vector2(-20f, 1022f), new Vector2(18f, 1050f)
            };
            for (int i = 0; i < shellSpots.Length; i++)
            {
                float y = HeightAt(shellSpots[i].x, shellSpots[i].y);
                string path = (i % 2 == 0) ? PixShellPath : PixEmptyShellPath;
                PlaceShell(mapRoot, path, "Concha_Suelta_" + (i + 1).ToString("00"),
                    new Vector3(shellSpots[i].x, y + 0.1f, shellSpots[i].y),
                    0.8f + (float)rng.NextDouble() * 0.5f, (float)rng.NextDouble() * 360f, rng);
            }
        }

        /// <summary>
        /// Malla de kelp (determinista, revisión r6): eelgrass denso. R5 se pasó
        /// de "árbol" a "hierba seca de 9 cintas" — leía como cepillo de alambre.
        /// Ahora: 16 frondas largas de 8,5 m + penacho basal de 6 frondas cortas
        /// de 3 m, cintas algo más anchas y deriva continua hacia fuera.
        /// </summary>
        private static Mesh EnsureKelpMesh()
        {
            string path = MaterialFolder + "/KelpStalk.mesh";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null) return mesh;

            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();

            void AddBlade(float baseAngle, float baseRadial, float height,
                float drift, float widthBase, float twist)
            {
                int baseIndex = vertices.Count;
                for (int seg = 0; seg <= 7; seg++)
                {
                    float t = seg / 7f;
                    float ang = baseAngle + t * twist;                     // torsión progresiva
                    float outDist = baseRadial + t * drift + Mathf.Sin(t * Mathf.PI) * 0.35f;
                    float up = height * t - t * t * height * 0.14f;        // sube y se rinde
                    float width = Mathf.Lerp(widthBase, 0.012f, t);
                    Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    Vector3 side = new Vector3(-dir.z, 0f, dir.x) * width;
                    Vector3 tip = new Vector3(dir.x * outDist, up, dir.z * outDist);
                    vertices.Add(tip - side);
                    vertices.Add(tip + side);
                }
                for (int seg = 0; seg < 7; seg++)
                {
                    int v0 = baseIndex + seg * 2, v1 = v0 + 1, v2 = v0 + 2, v3 = v0 + 3;
                    triangles.Add(v0); triangles.Add(v1); triangles.Add(v2);
                    triangles.Add(v1); triangles.Add(v3); triangles.Add(v2);
                }
            }

            // R9: 30 frondas largas — con 16 leían como rayas de 1 px con
            // aliasing a 25 m ("alambre"); más densidad y algo más de ancho.
            const int longBlades = 30;
            for (int k = 0; k < longBlades; k++)
            {
                float baseAngle = k * Mathf.PI * 2f / longBlades + 0.37f;
                float baseRadial = 0.05f + 0.4f * ((k * 7) % 10) / 10f;
                AddBlade(baseAngle, baseRadial, 8.5f, 0.9f, 0.09f,
                    1.1f + 0.5f * ((k * 3) % 4) / 4f);
            }

            // Penacho basal: 10 frondas cortas que densifican la base.
            const int tuftBlades = 10;
            for (int k = 0; k < tuftBlades; k++)
            {
                float baseAngle = k * Mathf.PI * 2f / tuftBlades + 0.11f;
                float baseRadial = 0.10f + 0.25f * ((k * 5) % 7) / 7f;
                AddBlade(baseAngle, baseRadial, 3.0f, 0.55f, 0.10f,
                    0.8f + 0.4f * ((k * 2) % 3) / 3f);
            }

            mesh = new Mesh();
            mesh.name = "KelpStalk";
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        // ------------------------------------------------ muelle hundido

        /// <summary>
        /// Muelle hundido en la meseta de la fosa: tablero contiguo de dos filas
        /// con pilotes, vallas al borde del tablero, cobertizo volcado y carga.
        /// </summary>
        private static void BuildDock(Transform mapRoot, int worldLayer)
        {
            System.Random rng = new System.Random(Seed + 41);
            Material matMadera = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Madera_Hundida.mat");

            // Cubierta rígida (r3): una sola Y para todo el tablero, tomada del
            // punto más alto de su huella; los tablones nunca se apoyan por su
            // cuenta ni siguen las ondulaciones del fondo. R5: la cubierta se
            // ELEVA 2,2 m sobre el fango — a ras de suelo los pilotes no
            // asomaban y el muelle leía "tablones tirados", no estructura.
            float deckY = -1000f;
            for (int sx = 0; sx <= 4; sx++)
                for (int sz = 0; sz <= 4; sz++)
                    deckY = Mathf.Max(deckY,
                        HeightAt(-34f + (sx - 2) * 3.5f, 1082f + (sz - 2) * 5.5f));
            deckY += 2.2f;

            // Tablero (r6): tablones MEDIDOS, a tope por su eje largo. R5
            // ponía filas fijas a 2,4 m con tablones de ~2 m y se solapaban
            // en capas cruzadas; ahora las filas se espacian por la longitud
            // real del tablón (a tope, sin cruzarse) y las columnas por su
            // anchura real (el deck completo mide 7 × 21,6 m).
            GameObject plankPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RpgWoodPathAPath);
            GameObject plankPrefabB = AssetDatabase.LoadAssetAtPath<GameObject>(RpgWoodPathBPath);
            if (plankPrefab != null)
            {
                Vector3 plankNative = MeasureNativeSize(plankPrefab);
                const float plankScale = 1.5f;
                float longLen = Mathf.Max(plankNative.x, plankNative.z) * plankScale;
                float shortW = Mathf.Min(plankNative.x, plankNative.z) * plankScale;
                bool yaw90 = plankNative.x > plankNative.z;   // eje largo hacia z

                int cols = Mathf.Max(3, Mathf.RoundToInt(7.0f / Mathf.Max(0.3f, shortW)));
                float colStep = 7.0f / cols;
                // R7: filas de tamaño EXACTO de tablón, centradas — con el
                // cálculo anterior los tablones sobresalían por el extremo
                // del friso y quedaban flotando en el aire.
                float rowStep = longLen * 0.98f;
                int rows = Mathf.Max(6, Mathf.FloorToInt(21.6f / rowStep));
                float rowPad = (21.6f - rows * rowStep) * 0.5f;

                int plank = 0;
                for (int r = 0; r < rows; r++)
                {
                    float z = 1072f + rowPad + (r + 0.5f) * rowStep;
                    for (int c = 0; c < cols; c++)
                    {
                        float x = -34f + (c - (cols - 1) * 0.5f) * colStep;
                        GameObject prefab = (plank % 2 == 0) ? plankPrefab : plankPrefabB;
                        GameObject board = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                        board.name = "Muelle_Tablon_" + (++plank).ToString("00");
                        board.transform.SetParent(mapRoot, false);
                        board.transform.localPosition = new Vector3(x, deckY, z);
                        board.transform.localRotation = Quaternion.Euler(
                            (float)rng.NextDouble() * 1.5f - 0.75f,
                            (yaw90 ? 90f : 0f) + (float)rng.NextDouble() * 2f - 1f,
                            (float)rng.NextDouble() * 1.5f - 0.75f);
                        board.transform.localScale = Vector3.one * plankScale;
                        // R8: tablones teñidos de madera hundida — con su
                        // material naranja original el deck leía como escalera
                        // pintada en el suelo desde arriba.
                        if (matMadera != null) Tint(board, matMadera);
                        StripColliders(board);
                        FixNonUrpMaterials(board);
                    }
                }

                // Friso perimetral (r6): banda que remata el canto del tablero
                // por los cuatro lados — sin él, el deck leía como tablas
                // sueltas; con él, como estructura de muelle.
                if (matMadera != null)
                {
                    for (int side = 0; side < 4; side++)
                    {
                        bool alongZ = side < 2;   // lados largos (x) o cortos (z)
                        float sign = (side % 2 == 0) ? 1f : -1f;
                        GameObject rim = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        Object.DestroyImmediate(rim.GetComponent<Collider>());
                        rim.name = "Muelle_Friso_" + (char)("NESW"[side]);
                        rim.GetComponent<MeshRenderer>().sharedMaterial = matMadera;
                        rim.transform.SetParent(mapRoot, false);
                        rim.transform.localPosition = new Vector3(
                            alongZ ? -34f : -34f + sign * 3.65f,
                            deckY - 0.12f,
                            alongZ ? 1082.8f + sign * 10.85f : 1082.8f);
                        rim.transform.localScale = alongZ
                            ? new Vector3(7.9f, 0.4f, 0.32f)
                            : new Vector3(0.32f, 0.4f, 22.3f);
                    }
                }

                // Tramo colapsado al final del tablero (vocabulario de hundido).
                // R8: dos tablones, hundidos — con tres se leía como abanico.
                for (int c = 0; c < 2; c++)
                {
                    float z = 1091f + c * 1.2f;
                    float x = -33.5f + c * 1.5f;
                    float y = HeightAt(x, z);
                    GameObject prefab = (c % 2 == 0) ? plankPrefab : plankPrefabB;
                    GameObject wreck = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    wreck.name = "Muelle_Tablon_Caido_" + (c + 1);
                    wreck.transform.SetParent(mapRoot, false);
                    wreck.transform.localPosition = new Vector3(x, y + 0.4f, z);
                    wreck.transform.localRotation = Quaternion.Euler(
                        18f + c * 9f, (float)rng.NextDouble() * 60f, 12f + c * 7f);
                    wreck.transform.localScale = Vector3.one * (1.2f + c * 0.3f);
                    StripColliders(wreck);
                    FixNonUrpMaterials(wreck);
                    SnapToFloor(wreck, y, 0.8f);
                }
            }

            // Pilotes (r6): en los BORDES del deck (bajo el friso), visibles
            // desde arriba y desde el lado; en r5 quedaban escondidos bajo el
            // tablero. Del fango a +0,35 sobre la cubierta, grosor real 0,56 m.
            if (matMadera != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    float z = 1074f + i * 6.0f;
                    foreach (float row in new[] { -30.9f, -37.1f })
                    {
                        float bottom = HeightAt(row, z) - 1.2f;
                        float top = deckY + 0.35f;
                        float pileHeight = top - bottom;
                        GameObject pile = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        pile.name = "Muelle_Pilote_" + i.ToString("00") + "_" + ((row < -34f) ? "W" : "E");
                        Object.DestroyImmediate(pile.GetComponent<Collider>());
                        pile.GetComponent<MeshRenderer>().sharedMaterial = matMadera;
                        pile.transform.SetParent(mapRoot, false);
                        pile.transform.localPosition = new Vector3(row, bottom + pileHeight * 0.5f, z);
                        pile.transform.localRotation = Quaternion.Euler(
                            (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 360f,
                            (float)rng.NextDouble() * 2f - 1f);
                        // R7: grosor real de pilote de madera (0,8 m) — a 0,56
                        // leían como palos delgados.
                        pile.transform.localScale = new Vector3(0.4f, pileHeight * 0.5f, 0.4f);
                    }
                }
            }

            // Barandilla continua al borde del tablero (visual): el paso mide el
            // largo real del panel para que los tramos se toquen.
            GameObject fencePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RpgFence01Path);
            GameObject fencePrefabB = AssetDatabase.LoadAssetAtPath<GameObject>(RpgFence01BPath);
            if (fencePrefab != null)
            {
                float fenceLength = Mathf.Max(2f, MeasureNativeSize(fencePrefab).z * 1.3f);
                float fenceStep = fenceLength * 0.92f;
                int sections = Mathf.Max(3, Mathf.FloorToInt(21.6f / fenceStep));
                for (int i = 0; i < sections; i++)
                {
                    float z = 1073f + i * fenceStep;
                    foreach (float side in new[] { -30.6f, -37.4f })
                    {
                        GameObject prefab = (i % 2 == 0) ? fencePrefab : fencePrefabB;
                        GameObject fence = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                        fence.name = "Muelle_Valla_" + i.ToString("00") + "_" + ((side < -34f) ? "W" : "E");
                        fence.transform.SetParent(mapRoot, false);
                        fence.transform.localPosition = new Vector3(side, deckY + 0.3f, z);
                        fence.transform.localRotation = Quaternion.Euler(
                            (float)rng.NextDouble() * 4f - 2f, 90f, (float)rng.NextDouble() * 4f - 2f);
                        fence.transform.localScale = Vector3.one * 1.3f;
                        StripColliders(fence);
                        FixNonUrpMaterials(fence);
                    }
                }
            }

            // Cobertizo hundido y volcado (r6): más grande, más tumbado y más
            // enterrado — en r5, a escala 2.2 y casi vertical leía como mesa de
            // picnic. Con collider, apoyado en el fondo.
            GameObject shedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RpgShedPath);
            if (shedPrefab != null)
            {
                // R8: suelo mínimo bajo la huella completa — en pendiente, la
                // cota del centro dejaba las cuatro patas en el aire.
                float y = MinFloorAt(-40f, 1060f, 5f);
                GameObject shed = (GameObject)PrefabUtility.InstantiatePrefab(shedPrefab);
                shed.name = "Muelle_Cobertizo";
                shed.transform.SetParent(mapRoot, false);
                shed.transform.localPosition = new Vector3(-40f, y + 1f, 1060f);
                shed.transform.localRotation = Quaternion.Euler(8f, 35f, 10f);
                shed.transform.localScale = Vector3.one * 2.8f;
                SetLayerRecursive(shed, worldLayer);
                AddMeshColliders(shed);
                FixNonUrpMaterials(shed);
                // R9: madera hundida — con su material verde-oliva original leía
                // como táper de plástico y era lo más claro del cuadro.
                if (matMadera != null) Tint(shed, matMadera);
                SnapToFloor(shed, y, 3.0f);
            }

            // Carga hundida: barriles y cajas con collider; vasos y troncos visuales.
            (string, float, float, float, bool)[] cargo =
            {
                (RpgBarrel01Path, -24f, 1084f, 1.9f, true),
                (RpgBarrel02Path, -44f, 1104f, 1.9f, true),
                (RpgBarrel01Path, -16f, 1096f, 1.9f, true),
                (RpgCrate01Path, -28f, 1092f, 1.6f, true),
                (RpgCrate02Path, -40f, 1080f, 1.6f, true),
                (RpgCrate01Path, -12f, 1078f, 1.6f, true),
                (RpgVase01Path, -20f, 1070f, 1.7f, false),
                (RpgVase03Path, -46f, 1112f, 1.7f, false),
                (RpgLogPath, -8f, 1088f, 1.8f, false),
                (RpgLogPath, -58f, 1078f, 1.8f, false)
            };
            for (int i = 0; i < cargo.Length; i++)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(cargo[i].Item1);
                if (prefab == null) continue;
                float y = HeightAt(cargo[i].Item2, cargo[i].Item3);
                GameObject prop = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                prop.name = "Carga_" + (i + 1).ToString("00");
                prop.transform.SetParent(mapRoot, false);
                prop.transform.localPosition = new Vector3(cargo[i].Item2, y - 0.3f, cargo[i].Item3);
                prop.transform.localRotation = Quaternion.Euler(
                    (float)rng.NextDouble() * 16f - 8f, (float)rng.NextDouble() * 360f,
                    (float)rng.NextDouble() * 16f - 8f);
                prop.transform.localScale = Vector3.one * cargo[i].Item4;
                if (cargo[i].Item5)
                {
                    SetLayerRecursive(prop, worldLayer);
                    AddMeshColliders(prop);
                }
                else
                {
                    StripColliders(prop);
                }
                FixNonUrpMaterials(prop);
                // Apoyado por bounds (r6): los pivotes de estos prefabs no
                // están en la base y varios quedaban flotando 0,3-0,8 m.
                SnapToFloor(prop, y, 0.15f);
            }
        }

        // ---------------------------------------------------------- tesoro

        /// <summary>
        /// Plaza del tesoro: pedestal con hueco a −174.5 (contrato del hito 4 de
        /// B), plaza escalonada de dos anillos, aro dorado, perla brillante y
        /// luces cálidas. Sin los pilares antiguos (revisión r1: leían como
        /// varillas de cerca y cruzaban la perla).
        /// </summary>
        private static void BuildTreasure(Transform mapRoot, int worldLayer)
        {
            Material matRoca = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mat_Roca.mat");
            Material matRocaOscura = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mat_Roca_Oscura.mat");
            Material matTesoro = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mat_Tesoro.mat");
            Material matPiedraClara = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mat_PiedraClara.mat");
            Material matPiedraMedia = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Mat_PiedraMedia.mat");
            Material matPerla = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Perla.mat");

            // Pedestal: cara superior a −175; el hueco del tesoro queda 0.5 m encima.
            GameObject pedestal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pedestal.name = "Pedestal_Tesoro";
            pedestal.GetComponent<MeshRenderer>().sharedMaterial = matRoca;
            pedestal.transform.SetParent(mapRoot, false);
            pedestal.transform.localPosition = new Vector3(0f, -182.5f, TreasureZ);
            pedestal.transform.localScale = new Vector3(10f, 15f, 10f);
            SetLayerRecursive(pedestal, worldLayer);

            // Plaza escalonada apoyada nivel a nivel (r5: en r4 el anillo
            // interior levitaba 2,6 m sobre el exterior — voladizo visible):
            // el exterior descansa en el fondo de la fosa (−190, top −188,6),
            // el interior sobre el exterior (bottom −188,6), el faldón sube
            // desde el fondo por dentro del anillo interior.
            GameObject plazaInner = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plazaInner.name = "Plaza_Tesoro_A";
            Object.DestroyImmediate(plazaInner.GetComponent<Collider>());
            plazaInner.GetComponent<MeshRenderer>().sharedMaterial = matPiedraMedia;
            plazaInner.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            plazaInner.transform.SetParent(mapRoot, false);
            plazaInner.transform.localPosition = new Vector3(0f, -188.0f, TreasureZ);
            plazaInner.transform.localScale = new Vector3(24f, 1.2f, 24f);

            GameObject plazaOuter = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plazaOuter.name = "Plaza_Tesoro_B";
            Object.DestroyImmediate(plazaOuter.GetComponent<Collider>());
            plazaOuter.GetComponent<MeshRenderer>().sharedMaterial = matPiedraClara;
            plazaOuter.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            plazaOuter.transform.SetParent(mapRoot, false);
            plazaOuter.transform.localPosition = new Vector3(0f, -189.3f, TreasureZ);
            plazaOuter.transform.localScale = new Vector3(34f, 1.4f, 34f);

            // Faldón en piedra media: collar que rodea el pedestal, desde el
            // suelo de la fosa hasta −181,5 (esconde la base del pedestal).
            GameObject faldon = GameObject.CreatePrimitive(PrimitiveType.Cube);
            faldon.name = "Pedestal_Faldon";
            Object.DestroyImmediate(faldon.GetComponent<Collider>());
            faldon.GetComponent<MeshRenderer>().sharedMaterial = matPiedraMedia;
            faldon.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            faldon.transform.SetParent(mapRoot, false);
            faldon.transform.localPosition = new Vector3(0f, -185.75f, TreasureZ);
            faldon.transform.localScale = new Vector3(16f, 8.5f, 16f);

            // Aro dorado HUECO (r5): en r4 era un cubo macizo y leía como losa
            // amarilla quemada que tapaba el hueco y eclipsaba la perla; ahora
            // es un marco de cuatro barras que corona el pedestal sin cerrar
            // el hueco del tesoro (contrato del hito 4: spot a −174,5).
            const float aroOuter = 11f, aroInner = 8.2f, aroHeight = 0.7f;
            float barW = (aroOuter - aroInner) * 0.5f;
            float aroOffset = aroInner * 0.5f + barW * 0.5f;
            for (int side = 0; side < 4; side++)
            {
                GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(bar.GetComponent<Collider>());
                bar.name = "Pedestal_Aro_" + (char)("NESW"[side]);
                bar.GetComponent<MeshRenderer>().sharedMaterial = matTesoro;
                bar.transform.SetParent(mapRoot, false);
                bool northSouth = side < 2;
                float sign = (side % 2 == 0) ? 1f : -1f;
                bar.transform.localPosition = new Vector3(
                    northSouth ? 0f : sign * aroOffset, -174.9f,
                    northSouth ? TreasureZ + sign * aroOffset : TreasureZ);
                bar.transform.localScale = northSouth
                    ? new Vector3(aroOuter, aroHeight, barW)
                    : new Vector3(barW, aroHeight, aroOuter);
            }

            // Perla del tesoro (r6): esfera LISA de 3,5 m en el centro del
            // hueco. El prefab de Pixit es low-poly y a 3 m leía como bola de
            // papel arrugado; una esfera primitiva con el material cálido lee
            // perla de verdad y ocupa el hueco sobre el spot del hito 4.
            GameObject pearl = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(pearl.GetComponent<Collider>());
            pearl.name = "Perla_Tesoro";
            pearl.GetComponent<MeshRenderer>().sharedMaterial =
                matPerla != null ? matPerla : AssetDatabase.GetBuiltinExtraResource<Material>("Default-Material.mat");
            pearl.transform.SetParent(mapRoot, false);
            pearl.transform.localPosition = new Vector3(0f, -173.9f, TreasureZ);
            pearl.transform.localScale = Vector3.one * 3.5f;

            // Objetivo del juego (hito 4): la perla del mapa es el ÚNICO tesoro de
            // la partida, el que captura el gancho del casco. Sin collider: el
            // obstáculo contra el que choca el submarino es el pedestal, no el
            // premio. En capa World para que salga en el sónar y en la cámara del
            // gancho como el resto del contenido del mapa.
            SetLayerRecursive(pearl, worldLayer);
            TreasureCollectible collectible = pearl.AddComponent<TreasureCollectible>();
            SerializedObject serializedPearl = new SerializedObject(collectible);
            serializedPearl.FindProperty("displayName").stringValue = "Perla del tesoro";
            serializedPearl.ApplyModifiedPropertiesWithoutUndo();

            // Conchas alrededor de la plaza (r6: a escala real — a 2-3 m leían
            // como caracolas gigantes; antes 1,6-2,8 m).
            System.Random rng = new System.Random(Seed + 53);
            for (int i = 0; i < 7; i++)
            {
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float rad = 6f + (float)rng.NextDouble() * 9f;
                float x = Mathf.Cos(ang) * rad;
                float z = TreasureZ + Mathf.Sin(ang) * rad;
                float y = HeightAt(x, z);
                string path = (i % 2 == 0) ? PixShellPath : PixEmptyShellPath;
                PlaceShell(mapRoot, path, "Concha_Tesoro_" + (i + 1).ToString("00"),
                    new Vector3(x, y + 0.1f, z), 0.8f + (float)rng.NextDouble() * 0.5f,
                    (float)rng.NextDouble() * 360f, rng);
            }

            // Faro del tesoro: luz cálida visible desde la fosa.
            GameObject luzGo = new GameObject("Luz_Tesoro");
            luzGo.transform.SetParent(mapRoot, false);
            luzGo.transform.localPosition = new Vector3(0f, -168f, TreasureZ);
            Light luz = luzGo.AddComponent<Light>();
            luz.type = LightType.Point;
            luz.color = new Color(1f, 0.72f, 0.32f);
            luz.intensity = 3.5f;
            luz.range = 40f;
            luz.shadows = LightShadows.None;

            GameObject luzCercaGo = new GameObject("Luz_Tesoro_Cerca");
            luzCercaGo.transform.SetParent(mapRoot, false);
            luzCercaGo.transform.localPosition = new Vector3(0f, -173f, TreasureZ);
            Light luzCerca = luzCercaGo.AddComponent<Light>();
            luzCerca.type = LightType.Point;
            luzCerca.color = new Color(1f, 0.78f, 0.47f);
            luzCerca.intensity = 2.5f;
            luzCerca.range = 25f;
            luzCerca.shadows = LightShadows.None;

            // R9: luz cálida lateral para la vista desde el sur — el monumento
            // quedaba en silueta y el marco degeneraba en bandeja a contraluz.
            GameObject luzSurGo = new GameObject("Luz_Tesoro_Sur");
            luzSurGo.transform.SetParent(mapRoot, false);
            luzSurGo.transform.localPosition = new Vector3(-8f, -178f, TreasureZ - 8f);
            Light luzSur = luzSurGo.AddComponent<Light>();
            luzSur.type = LightType.Point;
            luzSur.color = new Color(1f, 0.75f, 0.45f);
            luzSur.range = 30f;
            luzSur.intensity = 2.5f;
            luzSur.shadows = LightShadows.None;

            // R16: luz cálida dedicada en la perla — el objetivo del juego
            // tiene que leerse como lo más luminoso de la cueva.
            GameObject luzPerlaGo = new GameObject("Luz_Perla");
            luzPerlaGo.transform.SetParent(mapRoot, false);
            luzPerlaGo.transform.localPosition = new Vector3(0f, -171.5f, TreasureZ);
            Light luzPerla = luzPerlaGo.AddComponent<Light>();
            luzPerla.type = LightType.Point;
            luzPerla.color = new Color(1f, 0.85f, 0.6f);
            luzPerla.range = 9f;
            luzPerla.intensity = 1.5f;
            luzPerla.shadows = LightShadows.None;

            GameObject spot = new GameObject("TreasureSpot");
            spot.transform.SetParent(mapRoot, false);
            spot.transform.localPosition = TreasureSpot;
        }

        /// <summary>
        /// Vertedero hundido en la meseta de la fosa (r11): contenedores de
        /// carga volcados y montones de basura alrededor del muelle — la
        /// entrada de la gruta del tesoro se lee como cementerio de barcos.
        /// Los contenedores llevan collider (obstáculos del submarino).
        /// </summary>
        private static void BuildJunkyard(Transform mapRoot, int worldLayer)
        {
            System.Random rng = new System.Random(Seed + 193);

            // Contenedores: 5 volcados a la entrada de la gruta.
            (string, Vector2, float, float, bool)[] containers =
            {
                // R17: concentrados en el nucleo plano de la explanada y
                // SOBRE el eje de mirada de view_15 (4-24 grados de
                // desviacion). Regados alrededor del pad viejo, 3 de 5
                // quedaban fuera de encuadre a 60+ grados y nadie los veia.
                (ContainerRoot + "/Containers/container_1.prefab",  new Vector2(-47f, 1078f), 1.1f, 104f, true),
                (ContainerRoot + "/Containers/container_2.prefab",  new Vector2(-45f, 1088f), 1.0f, 76f,  true),
                (ContainerRoot + "/Containers/container_3_open.prefab", new Vector2(-19f, 1078f), 1.1f, -15f, true),
                (ContainerRoot + "/Containers/container_4.prefab",  new Vector2(-17f, 1090f), 0.9f, 140f, true),
                (ContainerRoot + "/Containers/container_2_open.prefab",  new Vector2(-24f, 1066f), 1.0f, -64f, true)
            };
            for (int i = 0; i < containers.Length; i++)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(containers[i].Item1);
                if (prefab == null)
                {
                    Debug.LogWarning("OceanMapSetup: no se encuentra el contenedor " + containers[i].Item1);
                    continue;
                }
                // R17: radio 3 = la huella propia. Con radio 8 el muestreo
                // pescaba cunetas del relieve FUERA de la explanada y el snap
                // de 1,2 m enterraba el contenedor bajo el suelo local.
                float y = MinFloorAt(containers[i].Item2.x, containers[i].Item2.y, 3f);
                GameObject container = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                container.name = "Cargamento_Contenedor_" + (i + 1).ToString("00");
                container.transform.SetParent(mapRoot, false);
                container.transform.localPosition = new Vector3(containers[i].Item2.x, y, containers[i].Item2.y);
                container.transform.localRotation = Quaternion.Euler(
                    (float)rng.NextDouble() * 14f - 7f, containers[i].Item4 + (float)rng.NextDouble() * 10f - 5f,
                    (float)rng.NextDouble() * 14f - 7f);
                container.transform.localScale = Vector3.one * containers[i].Item3;
                SetLayerRecursive(container, worldLayer);
                AddMeshColliders(container);
                // R12: Fix ANTES del tinte — con el orden anterior la conversion
                // URP deshacia el material y quedaban "placas azuladas".
                FixNonUrpMaterials(container);
                Material matOxido = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/Mat_Coral_Terro.mat");
                if (matOxido != null) Tint(container, matOxido);
                SnapMinToFloor(container, y, 0.6f);
            }

            // Montones de basura (visual, sin collider) entre los contenedores.
            // R13: los prefabs de basura (Mus_*) renderizan con normales
            // invertidas como las columnas basalticas; se sustituyen por
            // atrezzo del kit RPGPP, cuyo material ya funciona.
            string[] garbagePaths =
            {
                RpgCrate02Path, RpgBarrel02Path, RpgVase03Path, RpgCrate01Path,
                RpgVase01Path, RpgBarrel01Path
            };
            Vector2[] garbageSpots =
            {
                new Vector2(-58f, 1068f), new Vector2(8f, 1058f),
                new Vector2(-30f, 1035f), new Vector2(42f, 1082f),
                new Vector2(-66f, 1052f), new Vector2(28f, 1030f)
            };
            for (int i = 0; i < garbageSpots.Length; i++)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(garbagePaths[i % garbagePaths.Length]);
                if (prefab == null) continue;
                float y = HeightAt(garbageSpots[i].x, garbageSpots[i].y);
                GameObject garbage = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                garbage.name = "Cargamento_Basura_" + (i + 1).ToString("00");
                garbage.transform.SetParent(mapRoot, false);
                garbage.transform.localPosition = new Vector3(garbageSpots[i].x, y, garbageSpots[i].y);
                garbage.transform.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                garbage.transform.localScale = Vector3.one * (1.1f + (float)rng.NextDouble() * 0.6f);
                StripColliders(garbage);
                FixNonUrpMaterials(garbage);
                SnapToFloor(garbage, y, 0.35f);
            }

            // Cajas de cartón deshechas junto al muelle.
            string[] boxPaths =
            {
                ContainerRoot + "/Props/cardboard_box.prefab",
                ContainerRoot + "/Props/cardboard_box_2.prefab",
                ContainerRoot + "/Props/cardboard_box_3.prefab"
            };
            for (int i = 0; i < 5; i++)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(boxPaths[i % boxPaths.Length]);
                if (prefab == null) continue;
                float x = -28f + (float)rng.NextDouble() * 44f;
                float z = 1038f + (float)rng.NextDouble() * 18f;
                float y = HeightAt(x, z);
                GameObject box = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                box.name = "Cargamento_Caja_" + (i + 1).ToString("00");
                box.transform.SetParent(mapRoot, false);
                box.transform.localPosition = new Vector3(x, y, z);
                box.transform.localRotation = Quaternion.Euler(
                    (float)rng.NextDouble() * 30f - 15f, (float)rng.NextDouble() * 360f,
                    (float)rng.NextDouble() * 30f - 15f);
                box.transform.localScale = Vector3.one * (1.2f + (float)rng.NextDouble() * 0.8f);
                StripColliders(box);
                FixNonUrpMaterials(box);
                SnapToFloor(box, y, 0.25f);
            }
        }

        /// <summary>
        /// Juncos submarinos (r11): matas altas y finas del paquete ReedsGen,
        /// entre los bosques de kelp, para densificar el lecho a media altura
        /// sin collider. Escala ×2-3: a tamaño real no se ven.
        /// </summary>
        private static void BuildReeds(Transform mapRoot)
        {
            System.Random rng = new System.Random(Seed + 211);
            Vector2[] clusters =
            {
                new Vector2(20f, 15f), new Vector2(-60f, 30f),      // bahía
                new Vector2(-30f, 415f), new Vector2(15f, 375f),    // paso de arcos
                new Vector2(35f, 455f), new Vector2(-40f, 505f),    // terraza 1
                new Vector2(25f, 610f), new Vector2(-50f, 650f),    // terrazas 2-3
                new Vector2(70f, 800f), new Vector2(-75f, 730f),   // campo de minas
                new Vector2(-10f, 970f), new Vector2(-55f, 1040f)  // meseta de la fosa
            };
            int placed = 0;
            for (int c = 0; c < clusters.Length; c++)
            {
                for (int i = 0; i < 5; i++)
                {
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                        ReedsRoot + "/Reeds01-" + ((c * 5 + i) % 10 + 1).ToString("00") + ".prefab");
                    if (prefab == null) continue;
                    float x = clusters[c].x + ((float)rng.NextDouble() * 2f - 1f) * 9f;
                    float z = clusters[c].y + ((float)rng.NextDouble() * 2f - 1f) * 9f;
                    float y = HeightAt(x, z);
                    GameObject reed = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    reed.name = "Junco_" + (++placed).ToString("00");
                    reed.transform.SetParent(mapRoot, false);
                    reed.transform.localPosition = new Vector3(x, y, z);
                    reed.transform.localRotation = Quaternion.Euler(
                        (float)rng.NextDouble() * 8f - 4f, (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 8f - 4f);
                    reed.transform.localScale = Vector3.one * (2.0f + (float)rng.NextDouble() * 1.2f);
                    StripColliders(reed);
                    FixNonUrpMaterials(reed);
                    SnapToFloor(reed, y, 0.2f);
                }
            }
        }

        /// <summary>
        /// Derrubio en los escalones de las terrazas (r2): filas de rocas pequeñas
        /// a lo largo de cada ruptura de pendiente, para que los escalones se lean
        /// como geología y no como pliegues de una lámina.
        /// </summary>
        private static void BuildStepRubble(Transform mapRoot)
        {
            System.Random rng = new System.Random(Seed + 71);
            float[] stepLines = { 445f, 545f, 635f, 715f, 1000f, 1048f, 1125f };
            int placed = 0;
            foreach (float zLine in stepLines)
            {
                float half = CorridorHalfWidth(zLine) * 0.75f;
                for (int i = 0; i < 8; i++)
                {
                    float x = ((float)rng.NextDouble() * 2f - 1f) * half;
                    float z = zLine + ((float)rng.NextDouble() * 2f - 1f) * 6f;
                    float y = HeightAt(x, z);
                    PlaceVisualPolyRock(mapRoot, "Derrubio_" + (++placed).ToString("00"),
                        new Vector3(x, y - 0.5f, z),
                        2.5f + (float)rng.NextDouble() * 2.5f,
                        (float)rng.NextDouble() * 360f,
                        (placed * 3) % PolyRockPaths.Length);
                }
            }
        }

        /// <summary>
        /// Dispersión media por el corredor (r8): la revisión midió ~1 prop por
        /// 2000 m² y el suelo jugable era una llanura vacía. Rocas visuales de
        /// 1,5-4,5 m, guijarros y conchas cada 15-25 m DENTRO del corredor,
        /// determinista y sin colliders (los de juego ya existen aparte).
        /// </summary>
        private static void BuildScatter(Transform mapRoot)
        {
            System.Random rng = new System.Random(Seed + 97);
            int placed = 0;
            List<Vector2> taken = new List<Vector2>();

            bool TooClose(float x, float z, float minDist)
            {
                foreach (Vector2 t in taken)
                    if ((t.x - x) * (t.x - x) + (t.y - z) * (t.y - z) < minDist * minDist)
                        return true;
                return false;
            }

            // Rocas visuales pequeñas y medianas EN BANDA sobre el eje de ruta
            // (r9): repartidas por todo el semiancho eran 1/2500 m² y ninguna
            // caía en el encuadre del periscopio; en banda de ±25 m del eje
            // hay 2-3 rocas visibles en cada vista y a 15-25 m de la ruta.
            for (int i = 0; i < 240; i++)
            {
                float z = -60f + (float)rng.NextDouble() * 1310f;
                float half = Mathf.Min(25f, CorridorHalfWidth(z) * 0.35f);
                float x = ((float)rng.NextDouble() * 2f - 1f) * half;
                if (TooClose(x, z, 12f)) continue;
                // Zona del muelle exenta (r2) y plaza del tesoro limpia.
                if (x > -44f && x < -24f && z > 1060f && z < 1110f) continue;
                if (Mathf.Abs(x) < 22f && z > 1135f && z < 1165f) continue;
                float y = HeightAt(x, z);
                PlaceVisualPolyRock(mapRoot, "Dispersa_" + (++placed).ToString("00"),
                    new Vector3(x, y, z),
                    1.5f + (float)rng.NextDouble() * 3.0f,
                    (float)rng.NextDouble() * 360f,
                    (placed * 7 + 3) % PolyRockPaths.Length);
                taken.Add(new Vector2(x, z));
            }

            // Guijarros extra por el corredor (además de los 24 de r2).
            GameObject tinyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RpgRocksTinyPath);
            if (tinyPrefab != null)
            {
                for (int i = 0; i < 40; i++)
                {
                    float z = -40f + (float)rng.NextDouble() * 1240f;
                    float half = CorridorHalfWidth(z) * 0.85f;
                    float x = ((float)rng.NextDouble() * 2f - 1f) * half;
                    float y = HeightAt(x, z);
                    GameObject tiny = (GameObject)PrefabUtility.InstantiatePrefab(tinyPrefab);
                    tiny.name = "Guijarro_Suelto_" + (i + 1).ToString("00");
                    tiny.transform.SetParent(mapRoot, false);
                    tiny.transform.localPosition = new Vector3(x, y, z);
                    tiny.transform.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    tiny.transform.localScale = Vector3.one * (0.8f + (float)rng.NextDouble() * 1.6f);
                    StripColliders(tiny);
                    FixNonUrpMaterials(tiny);
                    // 6a: mismo mate que el resto de rocas (ver Guijarro_ en
                    // BuildFlora): las losas planas del prefab leían como
                    // placeholders blancos sobre la arena.
                    Tint(tiny, EnsureMatteRockMaterial());
                    SnapToFloor(tiny, y, 0.3f);
                }
            }
        }

        /// <summary>Apoya el objeto en el terreno: desplaza su Y local para que
        /// su bounds mínimo quede a floorY − sink (nada flota, nada se esconde).</summary>
        private static void SnapToFloor(GameObject go, float floorY, float sink)
        {
            Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool any = false;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            if (!any) return;
            // r18: mismo fix de coordenadas que SnapMinToFloor — floorY es Y de
            // mapa y bounds es mundial; se convierte con la Y del padre y el
            // delta se aplica en mundo, no sobre localPosition.
            float parentY = go.transform.parent != null ? go.transform.parent.position.y : 0f;
            float delta = (floorY + parentY - sink) - bounds.min.y;
            Vector3 p = go.transform.position;
            go.transform.position = new Vector3(p.x, p.y + delta, p.z);
        }

        private static void PlaceShell(Transform mapRoot, string path, string name,
            Vector3 localPosition, float scale, float yaw, System.Random rng)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning("OceanMapSetup: no se encuentra " + path);
                return;
            }
            GameObject shell = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            shell.name = name;
            shell.transform.SetParent(mapRoot, false);
            shell.transform.localPosition = localPosition;
            shell.transform.localRotation = Quaternion.Euler(
                (float)rng.NextDouble() * 20f - 10f, yaw, (float)rng.NextDouble() * 20f - 10f);
            shell.transform.localScale = Vector3.one * scale;
            StripColliders(shell);
            // Los prefabs de Pixit traen Animator para fauna: fuera (concha estática).
            Animator animator = shell.GetComponentInChildren<Animator>();
            if (animator != null) Object.DestroyImmediate(animator);
            Animation animation = shell.GetComponentInChildren<Animation>();
            if (animation != null) Object.DestroyImmediate(animation);
            FixNonUrpMaterials(shell);
            // Apoyada por bounds (r7): el pivote de estas conchas no está en la
            // base y alguna quedaba flotando en el encuadre del tesoro.
            SnapToFloor(shell, localPosition.y - 0.1f, 0.12f);
        }

        // ------------------------------------------------------- validación

        private static List<string> ValidateScene()
        {
            List<string> problems = new List<string>();
            int hazardLayer = LayerMask.NameToLayer("Hazard");

            GameObject rootGo = GameObject.Find("MapRoot");
            if (rootGo == null)
            {
                problems.Add("No hay MapRoot en la escena.");
                return problems;
            }
            Transform mapRoot = rootGo.transform;

            if (!Mathf.Approximately(mapRoot.position.x, SpawnPose.x) ||
                !Mathf.Approximately(mapRoot.position.y, SpawnPose.y) ||
                !Mathf.Approximately(mapRoot.position.z, SpawnPose.z))
                problems.Add("MapRoot no está en la pose de aparejo " + SpawnPose);

            if (mapRoot.GetComponent<MapRootAttachment>() == null)
                problems.Add("MapRoot no tiene MapRootAttachment.");

            if (mapRoot.childCount == 0)
                problems.Add("MapRoot no tiene hijos: ¿se generó el mapa?");

            Terrain terrain = Object.FindAnyObjectByType<Terrain>();
            if (terrain == null) problems.Add("No hay Terrain en la escena.");
            else if (terrain.transform.parent != mapRoot)
                problems.Add("El Terrain no cuelga de MapRoot.");

            int rocks = 0, columns = 0, arches = 0, currents = 0, mines = 0;
            List<Vector3> minePositions = new List<Vector3>();
            foreach (Transform child in mapRoot)
            {
                string n = child.name;
                if (n.StartsWith("Roca_")) rocks++;
                else if (n.StartsWith("Columna_")) columns++;
                else if (System.Array.Exists(ArchNames, a => a == n)) arches++;
                else if (n.StartsWith("Corriente_"))
                {
                    currents++;
                    if (child.GetComponent<CurrentVolume>() == null)
                        problems.Add("Corriente '" + n + "' sin CurrentVolume.");
                }
                else if (n.StartsWith("Mina_"))
                {
                    mines++;
                    minePositions.Add(child.position);
                    if (child.gameObject.layer != hazardLayer)
                        problems.Add("Mina '" + n + "' no está en capa Hazard.");
                }
                else if (n.StartsWith("Flora_") || n.StartsWith("Kelp_") || n.StartsWith("Concha_") ||
                         n.StartsWith("Guijarro_") || n.StartsWith("Collar_") || n.StartsWith("Flujo_") ||
                         n.StartsWith("Cadena_Mina_") || n.StartsWith("Ancla_Mina_"))
                {
                    if (child.GetComponent<Collider>() != null)
                        problems.Add("Dressing '" + n + "' tiene collider y ensucia el sónar.");
                }
            }

            if (rocks != RockCount) problems.Add("Rocas: " + rocks + " (esperadas " + RockCount + ").");
            if (columns != ColumnCount) problems.Add("Columnas: " + columns + " (esperadas " + ColumnCount + ").");
            if (arches != ArchCount) problems.Add("Arcos: " + arches + " (esperados " + ArchCount + ").");
            if (currents != CurrentCount) problems.Add("Corrientes: " + currents + " (esperadas " + CurrentCount + ").");
            if (mines != MineCount) problems.Add("Minas: " + mines + " (esperadas " + MineCount + ").");

            for (int i = 0; i < minePositions.Count; i++)
                for (int j = i + 1; j < minePositions.Count; j++)
                    if (Vector3.Distance(minePositions[i], minePositions[j]) < MinMineSeparation)
                        problems.Add("Minas " + i + " y " + j + " más cerca de " + MinMineSeparation + " m.");

            GameObject spot = GameObject.Find("TreasureSpot");
            if (spot == null) problems.Add("No hay TreasureSpot.");
            else if ((spot.transform.localPosition - TreasureSpot).magnitude > 0.01f)
                problems.Add("TreasureSpot desplazado (local): " + spot.transform.localPosition);

            // Hito 6a: cableado de corrientes/minas, capas de todo lo sólido y
            // visible, terreno, raíces de escena y props hundidos.
            ValidateHazards6a(mapRoot, problems);

            GameObject pearl = GameObject.Find("Perla_Tesoro");
            if (pearl == null) problems.Add("No hay Perla_Tesoro: sin ella no se puede ganar la partida.");
            else
            {
                if (pearl.transform.parent != mapRoot)
                    problems.Add("La perla no cuelga de MapRoot.");
                if (pearl.GetComponent<TreasureCollectible>() == null)
                    problems.Add("La perla no tiene TreasureCollectible: el gancho no puede recuperarla.");
                if (pearl.GetComponent<Collider>() != null)
                    problems.Add("La perla tiene collider: el casco no debe chocar con el objetivo.");
                if (pearl.gameObject.layer != LayerMask.NameToLayer("World"))
                    problems.Add("La perla no está en capa World.");
            }

            return problems;
        }

        // ---------------------------------------------------------- helpers

        private static bool RequireCleanScenes(string tool)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (s.isDirty)
                {
                    Debug.LogError(tool + ": guarda antes las escenas abiertas (hay cambios sin guardar). Abortado.");
                    return false;
                }
            }
            return true;
        }

        private static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "OceanMap");
            if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
                AssetDatabase.CreateFolder("Assets", "Prefabs");
            if (!AssetDatabase.IsValidFolder("Assets/Data"))
                AssetDatabase.CreateFolder("Assets", "Data");
            if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
                AssetDatabase.CreateFolder("Assets", "Scenes");
        }

        private static Material EnsureMaterial(string name, Color color, float smoothness)
        {
            string path = MaterialFolder + "/" + name + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            AssetDatabase.CreateAsset(mat, path);
            AssetDatabase.SaveAssets();
            return mat;
        }

        /// <summary>Tamaño nativo del prefab a escala 1 (mide bounds de render).</summary>
        private static Vector3 MeasureNativeSize(GameObject prefab)
        {
            GameObject probe = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            probe.transform.position = Vector3.zero;
            probe.transform.rotation = Quaternion.identity;
            probe.transform.localScale = Vector3.one;
            Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool any = false;
            foreach (Renderer r in probe.GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            Vector3 size = any ? bounds.size : Vector3.one;
            Object.DestroyImmediate(probe);
            return size;
        }

        /// <summary>MeshCollider exacto (no convexo) por cada malla del objeto.</summary>
        private static void AddMeshColliders(GameObject go)
        {
            foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>())
            {
                GameObject owner = filter.gameObject;
                if (owner.GetComponent<Collider>() != null) continue;
                if (filter.sharedMesh == null) continue;
                MeshCollider collider = owner.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;
                collider.convex = false;
            }
        }

        private static void StripColliders(GameObject go)
        {
            foreach (Collider collider in go.GetComponentsInChildren<Collider>())
                Object.DestroyImmediate(collider);
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }

        /// <summary>Asigna un material tintado a todos los renderers del objeto.</summary>
        private static void Tint(GameObject go, Material mat)
        {
            if (mat == null) return;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
                r.sharedMaterial = mat;
        }

        /// <summary>
        /// Sustituye materiales con shader no-URP (p.ej. Standard de un importador
        /// de FBX) por un URP Lit que conserva la textura y el color base.
        /// </summary>
        private static void FixNonUrpMaterials(GameObject go)
        {
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    if (m == null) continue;
                    if (m.shader != null && m.shader.name.StartsWith("Universal Render Pipeline")) continue;

                    string fixedName = "FixURP_" + m.name.Replace(" ", "_");
                    string fixedPath = MaterialFolder + "/" + fixedName + ".mat";
                    Material fixedMat = AssetDatabase.LoadAssetAtPath<Material>(fixedPath);
                    if (fixedMat == null)
                    {
                        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                        fixedMat = new Material(shader);
                        Texture mainTex = m.HasProperty("_MainTex")
                            ? m.GetTexture("_MainTex")
                            : (m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null);
                        Color baseColor = m.HasProperty("_Color")
                            ? m.GetColor("_Color")
                            : (m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white);
                        if (mainTex != null) fixedMat.SetTexture("_BaseMap", mainTex);
                        fixedMat.SetColor("_BaseColor", baseColor);
                        fixedMat.SetFloat("_Smoothness", 0.1f);
                        AssetDatabase.CreateAsset(fixedMat, fixedPath);
                        AssetDatabase.SaveAssets();
                    }
                    mats[i] = fixedMat;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }
    }
}
