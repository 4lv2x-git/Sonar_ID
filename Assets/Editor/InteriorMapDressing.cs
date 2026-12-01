using UnityEditor;
using UnityEngine;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Vestimenta del interior (paso 2, persona A): convierte el placeholder en
    /// un submarino viejo y oxidado sin tocar la estructura validada del paso 1.
    ///
    /// - Revestimiento: paneles texturizados (Basic Metal Texture Pack) sobre
    ///   costados, mamparos, testeros, suelo y techo, con costillas oscuras en
    ///   las juntas, zócalo y marcos de puerta de óxido (metal07).
    /// - Instalaciones: tuberías de bronce y conducciones pintadas con bridas
    ///   en cada mamparo y válvulas, bandejas de cable en el techo.
    /// - Iluminación: luminaria visible (pantalla + jaula + bombilla emisiva)
    ///   en cada luz de sala, y apliques rojos de alarma para el hito 5/6b.
    /// - Medidores e indicadores por sala: consola de proa (rumbo, profundidad,
    ///   telegrafo y lámparas), hidrofonos y lámparas en sensores, manómetros
    ///   sobre la turbina y amperímetro del cuadro en máquinas, estantería de
    ///   cartas en información e indicador de cable y lámparas en el gancho.
    /// - Props de terceros convertidos a URP (InteriorMapThirdParty), con
    ///   corrección de pivote (los FBX traen el pivote desplazado) y anclaje
    ///   por volumen.
    ///
    /// Todo es capa Interior; los colliders de la geometría propia se retiran
    /// (la estructura del paso 1 sigue siendo la que colisiona) y los props
    /// conservan los suyos.
    /// </summary>
    public static class InteriorMapDressing
    {
        private const float InnerHalfWidth = 3.825f;
        private const float InnerHalfLength = 22.825f;
        private const float WallHeight = 3.2f;
        private const float DoorHalf = 0.9f;

        // Mamparos (paso 1): Mandos|Sensores 16, Sensores|Máquinas 8,
        // Máquinas|Información -8, Información|Gancho -16.
        private static readonly float[] Bulkheads = { 16f, 8f, -8f, -16f };

        private const string MetalTex = "Assets/Basic Metal Texture Pack/Metal Textures/metal";
        private const string MaterialFolder = "Assets/Materials/Interior";

        // Props de terceros (copias URP de InteriorMapThirdParty).
        private const string PropCabinetRed = "Assets/AdventureForge/PreFab/Industrial Cabinets and Shelves/MetalCabinet01/RustedRed/512/MetalCabinetDDWalledFull04 1.prefab";
        private const string PropShelfRed = "Assets/AdventureForge/PreFab/Industrial Cabinets and Shelves/MetalCabinet01/RustedRed/512/MetalCabinetOpen02.prefab";
        private const string PropLockerA = "Assets/Locker_HQ/Prefabs/locker_rusty_a.prefab";
        private const string PropLockerC = "Assets/Locker_HQ/Prefabs/locker_rusty_c.prefab";
        private const string PropMus1 = "Assets/Garbage Heap/Prefab/Mus_1.prefab";
        private const string PropMus2 = "Assets/Garbage Heap/Prefab/Mus_2.prefab";
        private const string PropMus3 = "Assets/Garbage Heap/Prefab/Mus_3.prefab";
        private const string PropMus4 = "Assets/Garbage Heap/Prefab/Mus_4.prefab";
        private const string PropRack = "Assets/Shipping Container Environment/Prefabs/Structures/shelf_1.prefab";
        private const string PropWalkway = "Assets/Shipping Container Environment/Prefabs/Structures/panel_walkway_1.prefab";
        private const string PropPallet = "Assets/Shipping Container Environment/Prefabs/Props/pallet_1.prefab";

        private enum Anchor { Center, Bottom, Top }

        private sealed class Materials
        {
            public Material WallPlate;
            public Material WallEnd;
            public Material SkirtPlate;
            public Material FloorPlate;
            public Material FloorTread;
            public Material CeilingPlate;
            public Material BulkheadPlate;
            public Material RustFrame;
            public Material RustPatch;
            public Material RustDoor;
            public Material Soot;
            public Material BronzePipe;
            public Material PaintedPipe;
            public Material RibDark;
            public Material BulbWarm;
            public Material ScreenCrt;
            public Material ScreenAmber;
            public Material LampRed;
            public Material LampGreen;
            public Material GaugeFace;
            public Material NeedleDark;
            public Material Paper;
            public Material PaperRoll;
        }

        /// <summary>Aplica la vestimenta al raíz del interior. Idempotente: la
        /// escena se regenera entera en cada reconstrucción.</summary>
        public static void Apply(Transform root)
        {
            Transform dressing = CreateChild(root, "Vestimenta");
            Materials m = BuildMaterials();

            CladSideWalls(dressing, m);
            CladEndWalls(dressing, m);
            CladBulkheads(dressing, m);
            CladFloor(dressing, m);
            CladCeiling(dressing, m);
            BuildPipes(dressing, m);
            BuildLampFixtures(dressing, m);
            BuildConsoles(dressing, m);

            Transform props = CreateChild(dressing, "Props");
            PlaceProps(props, m);

            // La geometría propia es visual: el casco del paso 1 ya colisiona.
            // Además no proyecta sombra: con el directional de Bootstrap, vigas
            // y bandejas daban sombras dentadas sobre las salas.
            foreach (Transform child in dressing)
            {
                if (child.name == "Props") continue;
                foreach (Collider collider in child.GetComponentsInChildren<Collider>(true))
                    Object.DestroyImmediate(collider);
                foreach (Renderer renderer in child.GetComponentsInChildren<Renderer>(true))
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            ApplyInteriorLayer(dressing);
        }

        // ------------------------------------------------------------ materiales

        // El tiling son repeticiones de la textura por pieza: sin él cada panel
        // muestra una sola copia gigante del albedo y el metal lee "yeso".
        private static Materials BuildMaterials()
        {
            return new Materials
            {
                // Panel de costado 3,22 x 3,2 m: una copia cada 2,5 m.
                WallPlate = Textured("InteriorPlate_Wall", MetalTex + "06_diffuse.png",
                    new Color(0.6f, 0.58f, 0.55f), 0.4f, 0.2f, new Vector2(1.29f, 1.28f)),
                // Testeros 3,74 x 3,2 m: misma retícula de 2,5 m.
                WallEnd = Textured("InteriorPlate_WallEnd", MetalTex + "06_diffuse.png",
                    new Color(0.6f, 0.58f, 0.55f), 0.4f, 0.2f, new Vector2(1.5f, 1.28f)),
                // Banda de 45,6 x 0,6 m: una copia cada 1,5 m.
                SkirtPlate = Textured("InteriorPlate_Skirt", MetalTex + "02_diffuse.png",
                    new Color(0.45f, 0.43f, 0.42f), 0.4f, 0.2f, new Vector2(30f, 1f)),
                // Placa de suelo 2,9 x 2,26 m: metal03 picado y tiling entero:
                // con fracciones la costura del tile caía dentro de la placa
                // y dibujaba "guiones" negros que vibraban en play.
                FloorPlate = Textured("InteriorPlate_Floor", MetalTex + "03_diffuse.png",
                    new Color(0.3f, 0.27f, 0.24f), 0.45f, 0.25f, new Vector2(1f, 1f)),
                // Plancha de paso 1,78 x 20,7 m a metal02, marcada a 0,22.
                FloorTread = Textured("InteriorPlate_Tread", MetalTex + "02_diffuse.png",
                    new Color(0.22f, 0.22f, 0.22f), 0.45f, 0.25f, new Vector2(3f, 20f)),
                // Panel de techo 3,8 x 3,22 m.
                CeilingPlate = Textured("InteriorPlate_Ceiling", MetalTex + "09_diffuse.png",
                    new Color(0.35f, 0.35f, 0.35f), 0.4f, 0.2f, new Vector2(1.52f, 1.29f)),
                // Panel de mamparo 2,78 x 3,2 m.
                BulkheadPlate = Textured("InteriorPlate_Bulkhead", MetalTex + "02_diffuse.png",
                    new Color(0.55f, 0.52f, 0.5f), 0.4f, 0.2f, new Vector2(1.11f, 1.28f)),
                // Marco de óxido: recorte de la zona con más costra de metal07
                // (medida por píxel: el 0,5x0,5 caía en zona sin costra y leía
                // verde-menta). UV (0,375, 0,188), escala 0,25.
                RustFrame = Textured("InteriorPlate_Rust", MetalTex + "07_diffuse.png",
                    new Color(0.9f, 0.65f, 0.55f), 0.45f, 0.3f, new Vector2(0.25f, 0.25f),
                    new Vector2(0.375f, 0.188f)),
                // Tubo de 45,6 m: tiling 1x4 y especular tenue; a 1x20 las
                // motas del albedo dibujaban puntos blancos a lo largo.
                BronzePipe = Textured("InteriorPipe_Bronze", MetalTex + "11_diffuse.png",
                    new Color(0.85f, 0.82f, 0.78f), 0.15f, 0.15f, new Vector2(1f, 4f)),
                // Conducción y bandejas pintadas (oliva) de 45,6 m: al 0,75
                // eran lo más claro de la sala.
                PaintedPipe = Textured("InteriorPipe_Painted", MetalTex + "04_diffuse.png",
                    new Color(0.5f, 0.5f, 0.46f), 0.2f, 0.4f, new Vector2(1f, 20f)),
                // Óxido para parches y chorretones de 1-2 m. Tinte muy
                // oscuro: con luz directa cualquier tinte claro lee salmón.
                RustPatch = Textured("InteriorPlate_RustPatch", MetalTex + "07_diffuse.png",
                    new Color(0.45f, 0.28f, 0.22f), 0.4f, 0.25f, new Vector2(1.3f, 0.5f)),
                // Óxido de marcos de puerta (piezas estrechas).
                RustDoor = Textured("InteriorPlate_RustDoor", MetalTex + "07_diffuse.png",
                    new Color(0.55f, 0.32f, 0.25f), 0.4f, 0.25f, new Vector2(0.35f, 0.35f)),
                // Hollín en lo alto: al 0,3 el muro desaparecía (caja negra).
                Soot = Textured("InteriorPlate_Soot", MetalTex + "02_diffuse.png",
                    new Color(0.45f, 0.42f, 0.4f), 0.4f, 0.2f, new Vector2(30f, 0.2f)),
                RibDark = Flat("InteriorRib", new Color(0.1f, 0.105f, 0.115f), 0.5f, 0.3f),
                // Emisión contenida: a 2,2 la bombilla lavaba el techo.
                BulbWarm = Flat("InteriorBulbWarm", new Color(1f, 0.85f, 0.62f), 0f, 0.6f,
                    new Color(1f, 0.72f, 0.4f) * 1.4f),
                ScreenCrt = Flat("InteriorScreenCrt", Color.black, 0f, 0.9f,
                    new Color(0.05f, 1f, 0.45f) * 0.6f),
                ScreenAmber = Flat("InteriorScreenAmber", Color.black, 0f, 0.9f,
                    new Color(1f, 0.6f, 0.15f) * 1.1f),
                LampRed = Flat("InteriorLampRed", new Color(0.45f, 0.06f, 0.05f), 0.2f, 0.5f),
                LampGreen = Flat("InteriorLampGreen", new Color(0.1f, 0.4f, 0.15f), 0.2f, 0.5f,
                    new Color(0.1f, 1f, 0.25f) * 1.4f),
                GaugeFace = Flat("InteriorGaugeFace", new Color(0.88f, 0.84f, 0.74f), 0.1f, 0.5f,
                    new Color(1f, 0.7f, 0.3f) * 0.35f),
                NeedleDark = Flat("InteriorNeedle", new Color(0.06f, 0.06f, 0.06f), 0.2f, 0.4f),
                Paper = Flat("InteriorPaper", new Color(0.82f, 0.78f, 0.62f), 0f, 0.2f),
                // Rollos de carta envejecidos: el papel claro leía "bidón blanco".
                PaperRoll = Flat("InteriorPaperRoll", new Color(0.62f, 0.55f, 0.42f), 0f, 0.25f)
            };
        }

        private static Material Textured(string name, string texturePath, Color tint,
            float metallic, float smoothness, Vector2 tiling, Vector2? offset = null)
        {
            Material material = EnsureMaterial(name, metallic, smoothness);
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            material.SetTextureScale("_BaseMap", tiling);
            if (offset.HasValue)
                material.SetTextureOffset("_BaseMap", offset.Value);
            material.SetColor("_BaseColor", tint);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material Flat(string name, Color color, float metallic, float smoothness, Color? emission = null)
        {
            Material material = EnsureMaterial(name, metallic, smoothness);
            material.SetColor("_BaseColor", color);
            if (emission.HasValue)
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                material.SetColor("_EmissionColor", emission.Value);
            }
            else
            {
                material.DisableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material EnsureMaterial(string name, float metallic, float smoothness)
        {
            string path = MaterialFolder + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        // ------------------------------------------------------------ revestimiento

        /// <summary>Costados: paneles cada 3,26 m con costilla oscura en la junta
        /// y zócalo de 0,6 m abajo (metal02, muy sucio).</summary>
        private static void CladSideWalls(Transform parent, Materials m)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Transform wall = CreateChild(parent, side < 0 ? "RevestimientoBabor" : "RevestimientoEstribor");

                const float pitch = 3.26f;
                const float panels = 14f;
                float start = -InnerHalfLength + pitch * 0.5f;
                for (int i = 0; i < panels; i++)
                {
                    float z = start + i * pitch;
                    CreateBox(wall, "Panel" + i, new Vector3(side * 3.805f, WallHeight * 0.5f, z),
                        new Vector3(0.04f, WallHeight, pitch - 0.04f), Quaternion.identity, m.WallPlate);
                }

                for (int i = 0; i <= panels; i++)
                {
                    float z = start - pitch * 0.5f + i * pitch;
                    CreateBox(wall, "Costilla" + i, new Vector3(side * 3.775f, WallHeight * 0.5f, z),
                        new Vector3(0.1f, WallHeight, 0.16f), Quaternion.identity, m.RibDark);
                }

                // Zócalo: banda baja más oscura a lo largo del costado.
                CreateBox(wall, "Zocalo", new Vector3(side * 3.76f, 0.3f, 0f),
                    new Vector3(0.06f, 0.6f, InnerHalfLength * 2f - 0.1f), Quaternion.identity, m.SkirtPlate);

                // Hollín bajo el techo (banda continua, sí: es humo).
                CreateBox(wall, "Hollin", new Vector3(side * 3.79f, 2.93f, 0f),
                    new Vector3(0.025f, 0.55f, InnerHalfLength * 2f - 0.1f), Quaternion.identity, m.Soot);

                // Manchas de óxido sobre el zócalo, con huecos: si el paso
                // entre parches es menor que su longitud se sueldan y la
                // mancha lee "friso pintado" de proa a popa.
                for (int i = 0; i < 12; i++)
                {
                    if (i % 3 == 0) continue;
                    float len = 1.2f + (i % 5) * 0.2f;
                    float z0 = -InnerHalfLength + 0.4f + i * 3.9f + (i % 2) * 0.9f;
                    CreateBox(wall, "Oxido" + i,
                        new Vector3(side * 3.79f, 0.62f + (i % 4) * 0.13f, z0 + len * 0.5f),
                        new Vector3(0.03f, 0.22f + (i % 3) * 0.17f, len), Quaternion.identity, m.RustPatch);
                }

                // Parche de óxido al pie de cada dos costillas.
                for (int i = 0; i <= panels; i += 2)
                {
                    float zRib = start - pitch * 0.5f + i * pitch;
                    CreateBox(wall, "OxidoCostilla" + i, new Vector3(side * 3.77f, 0.5f, zRib),
                        new Vector3(0.06f, 1f, 0.22f), Quaternion.identity, m.RustPatch);
                }
            }
        }

        /// <summary>Testeros de proa y popa: dos paneles que dejan la junta en el
        /// eje (las consolas de sala la cubren).</summary>
        private static void CladEndWalls(Transform parent, Materials m)
        {
            for (int end = -1; end <= 1; end += 2)
            {
                Transform wall = CreateChild(parent, end > 0 ? "RevestimientoProa" : "RevestimientoPopa");
                float z = end * (InnerHalfLength + 0.02f);
                for (int side = -1; side <= 1; side += 2)
                {
                    CreateBox(wall, side < 0 ? "PanelBabor" : "PanelEstribor",
                        new Vector3(side * 1.95f, WallHeight * 0.5f, z),
                        new Vector3(3.74f, WallHeight, 0.04f), Quaternion.identity, m.WallEnd);
                }
                CreateBox(wall, "Zocalo", new Vector3(0f, 0.3f, z),
                    new Vector3(InnerHalfWidth * 2f - 0.1f, 0.6f, 0.06f), Quaternion.identity, m.BulkheadPlate);
            }
        }

        /// <summary>Mamparos: paneles a ambos lados, marco de puerta de óxido
        /// (metal07) y dintel revestido.</summary>
        private static void CladBulkheads(Transform parent, Materials m)
        {
            string[] names = { "Mandos_Sensores", "Sensores_Maquinas", "Maquinas_Informacion", "Informacion_Gancho" };
            for (int b = 0; b < Bulkheads.Length; b++)
            {
                Transform bulkhead = CreateChild(parent, "RevestimientoMamparo_" + names[b]);
                float z = Bulkheads[b];

                for (int face = -1; face <= 1; face += 2)
                {
                    float zFace = z + face * 0.195f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        CreateBox(bulkhead, "Panel" + (face < 0 ? "Popa" : "Proa") + (side < 0 ? "Babor" : "Estribor"),
                            new Vector3(side * 2.43f, WallHeight * 0.5f, zFace),
                            new Vector3(2.78f, WallHeight, 0.04f), Quaternion.identity, m.BulkheadPlate);
                    }

                    // Dintel sobre la puerta.
                    CreateBox(bulkhead, "Dintel" + (face < 0 ? "Popa" : "Proa"),
                        new Vector3(0f, 2.9f, zFace),
                        new Vector3(2.02f, 0.62f, 0.04f), Quaternion.identity, m.BulkheadPlate);
                }

                // Marco de puerta de óxido, a ambos lados del vano.
                for (int face = -1; face <= 1; face += 2)
                {
                    float zFrame = z + face * 0.24f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        CreateBox(bulkhead, "Jamba" + (side < 0 ? "Babor" : "Estribor") + (face < 0 ? "Popa" : "Proa"),
                            new Vector3(side * (DoorHalf + 0.1f), 1.3f, zFrame),
                            new Vector3(0.2f, 2.6f, 0.1f), Quaternion.identity, m.RustDoor);
                    }
                    CreateBox(bulkhead, "Header" + (face < 0 ? "Popa" : "Proa"),
                        new Vector3(0f, 2.72f, zFrame),
                        new Vector3(2.2f, 0.24f, 0.1f), Quaternion.identity, m.RustDoor);

                    // Chorretón de óxido bajo la porta, a ambos lados del vano.
                    for (int side = -1; side <= 1; side += 2)
                    {
                        CreateBox(bulkhead, "Chorreta" + (side < 0 ? "Babor" : "Estribor") + (face < 0 ? "Popa" : "Proa"),
                            new Vector3(side * 0.72f, 1.95f, zFrame),
                            new Vector3(0.14f, 1.1f, 0.06f), Quaternion.identity, m.RustPatch);
                    }
                }
            }
        }

        /// <summary>Suelo: columnas de placas oscuras a los lados y plancha de
        /// paso estriada (metal03) por el eje, dejando libre el pozo del gancho
        /// (el hueco y su rejilla son del paso 1).</summary>
        private static void CladFloor(Transform parent, Materials m)
        {
            Transform floor = CreateChild(parent, "RevestimientoSuelo");

            const float pitch = 2.3f;
            const float plates = 20f;
            float start = -InnerHalfLength + pitch * 0.5f;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < plates; i++)
                {
                    float z = start + i * pitch;
                    CreateBox(floor, "Placa" + (side < 0 ? "B" : "E") + i,
                        new Vector3(side * 2.3625f, 0.02f, z),
                        new Vector3(2.9f, 0.04f, pitch - 0.015f), Quaternion.identity, m.FloorPlate);
                }
            }

            // Plancha de paso por el eje, en dos tramos que rodean el pozo
            // (la rejilla con su marco cubre el hueco de 1,8 m).
            float treadHalf = (InnerHalfLength - 1.05f);
            for (int side = -1; side <= 1; side += 2)
            {
                float length = treadHalf - 1.05f;
                CreateBox(floor, "PasoEje" + (side < 0 ? "Popa" : "Proa"),
                    new Vector3(0f, 0.025f, side * (1.05f + length * 0.5f)),
                    new Vector3(1.78f, 0.05f, length), Quaternion.identity, m.FloorTread);
            }
        }

        /// <summary>Techo: paneles descascarados (metal09) con vigas en las
        /// juntas y dos bandejas de cable a los lados del eje.</summary>
        private static void CladCeiling(Transform parent, Materials m)
        {
            Transform ceiling = CreateChild(parent, "RevestimientoTecho");

            const float pitch = 3.26f;
            const float panels = 14f;
            float start = -InnerHalfLength + pitch * 0.5f;
            for (int column = -1; column <= 1; column += 2)
            {
                for (int i = 0; i < panels; i++)
                {
                    float z = start + i * pitch;
                    CreateBox(ceiling, "Panel" + (column < 0 ? "B" : "E") + i,
                        new Vector3(column * 1.9125f, WallHeight - 0.02f, z),
                        new Vector3(3.8f, 0.04f, pitch - 0.04f), Quaternion.identity, m.CeilingPlate);
                }
            }

            for (int i = 0; i <= panels; i++)
            {
                float z = start - pitch * 0.5f + i * pitch;
                CreateBox(ceiling, "Viga" + i, new Vector3(0f, WallHeight - 0.09f, z),
                    new Vector3(InnerHalfWidth * 2f + 0.2f, 0.14f, 0.16f), Quaternion.identity, m.RibDark);
            }

            for (int side = -1; side <= 1; side += 2)
            {
                // Bandeja pintada (visible): oscura sobre techo oscuro, los
                // cuatro cables parecían cilindros flotando sin estante.
                CreateBox(ceiling, "BandejaCable" + (side < 0 ? "B" : "E"),
                    new Vector3(side * 1.35f, WallHeight - 0.2f, 0f),
                    new Vector3(0.5f, 0.08f, InnerHalfLength * 2f - 0.4f), Quaternion.identity, m.PaintedPipe);
                for (int c = 0; c < 2; c++)
                {
                    CreateBox(ceiling, "Cable" + c + (side < 0 ? "B" : "E"),
                        new Vector3(side * 1.35f + (c - 0.5f) * 0.16f, WallHeight - 0.15f, 0f),
                        new Vector3(0.035f, 0.035f, InnerHalfLength * 2f - 0.6f), Quaternion.identity, m.BronzePipe);
                }

                // Grapas del cableado cada 4 m.
                for (int g = 0; g < 11; g++)
                {
                    CreateBox(ceiling, "GrapaCable" + g + (side < 0 ? "B" : "E"),
                        new Vector3(side * 1.35f, WallHeight - 0.13f, -20.5f + g * 4.1f),
                        new Vector3(0.26f, 0.05f, 0.07f), Quaternion.identity, m.RibDark);
                }
            }
        }

        // --------------------------------------------------------- instalaciones

        /// <summary>Tuberías: bronce a 2,62 m y conducción pintada a 2,82 m por
        /// costado, con bridas en cada mamparo y dos válvulas.</summary>
        private static void BuildPipes(Transform parent, Materials m)
        {
            Transform pipes = CreateChild(parent, "Tuberias");

            for (int side = -1; side <= 1; side += 2)
            {
                CreateCylinder(pipes, "TuboBronce" + (side < 0 ? "Babor" : "Estribor"),
                    new Vector3(side * 3.45f, 2.62f, 0f),
                    new Vector3(0.18f, InnerHalfLength, 0.18f), Quaternion.Euler(90f, 0f, 0f), m.BronzePipe);
                CreateCylinder(pipes, "Conduccion" + (side < 0 ? "Babor" : "Estribor"),
                    new Vector3(side * 3.45f, 2.84f, 0f),
                    new Vector3(0.26f, InnerHalfLength, 0.26f), Quaternion.Euler(90f, 0f, 0f), m.PaintedPipe);

                foreach (float bulkheadZ in Bulkheads)
                {
                    CreateCylinder(pipes, "Brida" + (side < 0 ? "B" : "E"),
                        new Vector3(side * 3.45f, 2.62f, bulkheadZ + 0.28f),
                        new Vector3(0.28f, 0.05f, 0.28f), Quaternion.Euler(90f, 0f, 0f), m.RibDark);

                    // Goterón de óxido bajando por el tubo bajo cada brida.
                    CreateBox(pipes, "Goteron" + (side < 0 ? "B" : "E"),
                        new Vector3(side * 3.45f, 2.2f, bulkheadZ + 0.28f),
                        new Vector3(0.06f, 0.78f, 0.06f), Quaternion.identity, m.RustPatch);
                }
            }

            // Válvulas accesibles sobre el tubo de bronce (estribor y babor).
            BuildValve(pipes, new Vector3(3.45f, 2.62f, 12f), m);
            BuildValve(pipes, new Vector3(-3.45f, 2.62f, -12f), m);
        }

        private static void BuildValve(Transform parent, Vector3 position, Materials m)
        {
            GameObject valve = new GameObject("Valvula");
            valve.transform.SetParent(parent, false);
            valve.transform.position = position;

            CreateBox(valve.transform, "Huso", new Vector3(-0.18f, 0f, 0f),
                new Vector3(0.22f, 0.05f, 0.05f), Quaternion.identity, m.RibDark);
            CreateCylinder(valve.transform, "Volante", new Vector3(-0.36f, 0f, 0f),
                new Vector3(0.32f, 0.03f, 0.32f), Quaternion.Euler(0f, 90f, 0f), m.RustFrame);
            CreateCylinder(valve.transform, "Tuerca", new Vector3(-0.36f, 0f, 0f),
                new Vector3(0.1f, 0.08f, 0.1f), Quaternion.Euler(0f, 90f, 0f), m.RibDark);
        }

        /// <summary>Luminaria visible en cada luz de sala: vástago, pantalla,
        /// bombilla emisiva y jaula de protección.</summary>
        private static void BuildLampFixtures(Transform parent, Materials m)
        {
            Transform fixtures = CreateChild(parent, "Luminarias");

            Light[] lights = parent.parent.GetComponentsInChildren<Light>(true);
            foreach (Light roomLight in lights)
            {
                if (roomLight.name != "Luz" && !roomLight.name.StartsWith("Luz2") && !roomLight.name.StartsWith("Luz3"))
                    continue;

                GameObject fixture = new GameObject("Luminaria_" + roomLight.transform.parent.name);
                fixture.transform.SetParent(fixtures, false);
                fixture.transform.position = roomLight.transform.position;

                CreateBox(fixture.transform, "Vastago", new Vector3(0f, 0.18f, 0f),
                    new Vector3(0.07f, 0.3f, 0.07f), Quaternion.identity, m.RibDark);
                CreateCylinder(fixture.transform, "Pantalla", new Vector3(0f, 0.03f, 0f),
                    new Vector3(0.42f, 0.05f, 0.42f), Quaternion.identity, m.RibDark);
                CreateSphere(fixture.transform, "Bombilla", new Vector3(0f, -0.09f, 0f),
                    0.17f, m.BulbWarm);

                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                    CreateBox(fixture.transform, "Barrote" + i,
                        new Vector3(Mathf.Cos(a) * 0.15f, -0.09f, Mathf.Sin(a) * 0.15f),
                        new Vector3(0.02f, 0.2f, 0.02f), Quaternion.identity, m.RibDark);
                }
            }
        }

        // -------------------------------------------------------- medidores, etc.

        /// <summary>Consolas, medidores y lámparas indicadoras por sala, más los
        /// apliques rojos de alarma (apagados; el hito 5/6b los enciende).</summary>
        private static void BuildConsoles(Transform parent, Materials m)
        {
            Transform consoles = CreateChild(parent, "Consolas");

            // --- Mandos: consola de proa sobre el testero (rumbo, profundidad,
            //     telegrafo y lámparas de indicación).
            GameObject bridge = ConsolePanel(consoles, "ConsolaProa", new Vector3(0f, 1.75f, 22.7f), 180f, 2.6f, 0.9f, m);
            CreateGauge(bridge.transform, "IndicadorTimon", new Vector3(-0.85f, 0.12f, 0.06f), 0.16f, m, 22f);
            CreateGauge(bridge.transform, "Profundimetro", new Vector3(-0.3f, 0.12f, 0.06f), 0.16f, m, -38f);
            CreateScreen(bridge.transform, "Telegrafo", new Vector3(0.62f, 0.08f, 0.06f), 0.85f, 0.5f, m.ScreenCrt, m.RibDark);
            CreateIndicator(bridge.transform, "LuzVerde", new Vector3(0.28f, -0.28f, 0.05f), m.LampGreen, m.RibDark);
            CreateIndicator(bridge.transform, "LuzAmbar", new Vector3(0.55f, -0.28f, 0.05f), m.ScreenAmber, m.RibDark);
            CreateIndicator(bridge.transform, "LuzRoja", new Vector3(0.82f, -0.28f, 0.05f), m.LampRed, m.RibDark);

            // --- Sensores: panel de hidrofonos contra babor.
            GameObject hydrophones = ConsolePanel(consoles, "PanelHidrofonos",
                new Vector3(-3.7f, 1.5f, 12.1f), 90f, 1.5f, 1.1f, m);
            CreateScreen(hydrophones.transform, "Hidrofono", new Vector3(0f, 0.18f, 0.06f), 0.7f, 0.5f, m.ScreenCrt, m.RibDark);
            CreateGauge(hydrophones.transform, "Ganancia", new Vector3(0f, -0.32f, 0.06f), 0.12f, m, 50f);
            CreateIndicator(hydrophones.transform, "Contacto", new Vector3(-0.45f, 0.3f, 0.05f), m.LampGreen, m.RibDark);
            CreateIndicator(hydrophones.transform, "Averia", new Vector3(-0.45f, 0.05f, 0.05f), m.LampRed, m.RibDark);

            // --- Máquinas: manómetros sobre la turbina del motor y amperímetro
            //     en el frente del cuadro eléctrico.
            GameObject enginePanel = ConsolePanel(consoles, "PanelMotor",
                new Vector3(-1.03f, 1.7f, 4.2f), 90f, 1.1f, 0.8f, m);
            CreateGauge(enginePanel.transform, "Presion", new Vector3(-0.28f, 0f, 0.06f), 0.07f, m, 60f);
            CreateGauge(enginePanel.transform, "Aceite", new Vector3(0.28f, 0f, 0.06f), 0.07f, m, -15f);
            CreateIndicator(enginePanel.transform, "AvisoMotor", new Vector3(0f, -0.28f, 0.05f), m.ScreenAmber, m.RibDark);

            GameObject powerPanel = ConsolePanel(consoles, "PanelCuadro",
                new Vector3(3.31f, 1.6f, 5f), 270f, 0.9f, 0.7f, m);
            CreateGauge(powerPanel.transform, "Amperimetro", new Vector3(0f, 0.08f, 0.06f), 0.08f, m, 35f);
            CreateIndicator(powerPanel.transform, "Red", new Vector3(0f, -0.2f, 0.05f), m.LampGreen, m.RibDark);

            // --- Información: estantería de cartas contra estribor.
            BuildChartRack(consoles, m);

            // --- Gancho: consola de popa sobre el testero (metros de cable,
            //     lámpara roja de carga y testigo verde).
            // A un lado del eje y a 2 m del centro: el tambor tapaba los
            // testigos incluso con la consola a 1,5 m.
            GameObject winchPanel = ConsolePanel(consoles, "ConsolaCabestrante",
                new Vector3(2f, 1.7f, -22.7f), 0f, 1.6f, 0.7f, m);
            CreateGauge(winchPanel.transform, "MetrosCable", new Vector3(0.3f, 0.12f, 0.06f), 0.14f, m, 48f);
            CreateIndicator(winchPanel.transform, "Carga", new Vector3(-0.42f, 0.12f, 0.05f), m.LampRed, m.RibDark);
            CreateIndicator(winchPanel.transform, "Listo", new Vector3(-0.42f, -0.14f, 0.05f), m.LampGreen, m.RibDark);

            // --- Apliques de alarma: uno por sala, apagados (hito 5/6b).
            BuildAlarmSconces(consoles, m);
        }

        private static GameObject ConsolePanel(Transform parent, string name, Vector3 position,
            float yaw, float width, float height, Materials m)
        {
            GameObject panel = new GameObject(name);
            panel.transform.SetParent(parent, false);
            panel.transform.position = position;
            panel.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            CreateBox(panel.transform, "Panel", Vector3.zero,
                new Vector3(width, height, 0.08f), Quaternion.identity, m.RibDark);
            return panel;
        }

        /// <summary>Manómetro: esfera retroiluminada, aro, marcas, aguja y maza.</summary>
        private static void CreateGauge(Transform parent, string name, Vector3 localPosition,
            float radius, Materials m, float needleDeg)
        {
            GameObject gauge = new GameObject(name);
            gauge.transform.SetParent(parent, false);
            gauge.transform.localPosition = localPosition;

            CreateCylinder(gauge.transform, "Aro", new Vector3(0f, 0f, -0.01f),
                new Vector3(radius * 2f + 0.09f, 0.06f, radius * 2f + 0.09f), Quaternion.Euler(90f, 0f, 0f), m.RibDark);
            CreateCylinder(gauge.transform, "Esfera", new Vector3(0f, 0f, 0.02f),
                new Vector3(radius * 2f, 0.03f, radius * 2f), Quaternion.Euler(90f, 0f, 0f), m.GaugeFace);

            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f * Mathf.Deg2Rad;
                // Marcas proporcionales al radio: a tamaño fijo leían cuñas.
                CreateBox(gauge.transform, "Marca" + i,
                    new Vector3(Mathf.Sin(a) * radius * 0.82f, Mathf.Cos(a) * radius * 0.82f, 0.045f),
                    new Vector3(0.01f, radius * 0.45f, 0.012f), Quaternion.Euler(0f, 0f, i * 90f), m.NeedleDark);
            }

            GameObject pivot = new GameObject("Aguja");
            pivot.transform.SetParent(gauge.transform, false);
            pivot.transform.localPosition = new Vector3(0f, 0f, 0.05f);
            pivot.transform.localRotation = Quaternion.Euler(0f, 0f, needleDeg);
            CreateBox(pivot.transform, "Aguja", new Vector3(0f, radius * 0.38f, 0f),
                new Vector3(0.012f, radius * 0.8f, 0.012f), Quaternion.identity, m.NeedleDark);

            CreateCylinder(gauge.transform, "Maza", new Vector3(0f, 0f, 0.055f),
                new Vector3(0.05f, 0.02f, 0.05f), Quaternion.Euler(90f, 0f, 0f), m.NeedleDark);
        }

        private static void CreateScreen(Transform parent, string name, Vector3 localPosition,
            float width, float height, Material screen, Material bezel)
        {
            GameObject screenGo = new GameObject(name);
            screenGo.transform.SetParent(parent, false);
            screenGo.transform.localPosition = localPosition;

            CreateBox(screenGo.transform, "Marco", Vector3.zero,
                new Vector3(width + 0.12f, height + 0.12f, 0.05f), Quaternion.identity, bezel);
            CreateBox(screenGo.transform, "Pantalla", new Vector3(0f, 0f, 0.04f),
                new Vector3(width, height, 0.02f), Quaternion.identity, screen);
            // Trazo del barrido: sin él la pantalla era un rectángulo plano.
            CreateBox(screenGo.transform, "Trazo", new Vector3(0f, height * 0.12f, 0.055f),
                new Vector3(width * 0.82f, 0.012f, 0.01f), Quaternion.identity, bezel);
        }

        private static void CreateIndicator(Transform parent, string name, Vector3 localPosition, Material lamp, Material bezel)
        {
            GameObject indicator = new GameObject(name);
            indicator.transform.SetParent(parent, false);
            indicator.transform.localPosition = localPosition;

            CreateBox(indicator.transform, "Casquillo", new Vector3(0f, 0f, 0.01f),
                new Vector3(0.14f, 0.14f, 0.06f), Quaternion.identity, bezel);
            CreateCylinder(indicator.transform, "Lente", new Vector3(0f, 0f, 0.05f),
                new Vector3(0.11f, 0.03f, 0.11f), Quaternion.Euler(90f, 0f, 0f), lamp);
        }

        /// <summary>Estantería de cartas: dos baldas y rollos de papel.</summary>
        private static void BuildChartRack(Transform parent, Materials m)
        {
            GameObject rack = new GameObject("EstanteriaCartas");
            rack.transform.SetParent(parent, false);

            // Postes que sostienen las baldas: sin ellas parecian flotar
            // (solo se sujetaban dentro del panel de la pared).
            for (int p = 0; p < 2; p++)
            {
                CreateBox(rack.transform, "Poste" + p,
                    new Vector3(3.55f, 0.83f, -10.8f - p * 1.4f),
                    new Vector3(0.06f, 1.66f, 0.06f), Quaternion.identity, m.RibDark);
            }

            for (int i = 0; i < 2; i++)
            {
                float y = 0.9f + i * 0.7f;
                CreateBox(rack.transform, "Balda" + i, new Vector3(3.68f, y, -11.5f),
                    new Vector3(0.4f, 0.05f, 1.6f), Quaternion.identity, m.RibDark);

                for (int c = 0; c < 3; c++)
                {
                    CreateCylinder(rack.transform, "Rollo" + i + c,
                        new Vector3(3.68f, y + 0.07f, -11.05f - c * 0.45f),
                        new Vector3(0.09f, 0.55f, 0.09f), Quaternion.Euler(90f, 0f, 0f), m.PaperRoll);
                }
            }
        }

        /// <summary>Apliques de alarma: domo rojo apagado en cada sala.</summary>
        private static void BuildAlarmSconces(Transform parent, Materials m)
        {
            (Vector3 pos, float yaw)[] sconces =
            {
                (new Vector3(3.7f, 2.3f, 19.5f), 270f),
                (new Vector3(-3.7f, 2.3f, 12f), 90f),
                (new Vector3(3.7f, 2.3f, -2f), 270f),
                (new Vector3(-3.7f, 2.3f, -12f), 90f),
                (new Vector3(3.7f, 2.3f, -19.5f), 270f)
            };

            foreach ((Vector3 pos, float yaw) in sconces)
            {
                GameObject sconce = new GameObject("Alarma");
                sconce.transform.SetParent(parent, false);
                sconce.transform.position = pos;
                sconce.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

                CreateBox(sconce.transform, "Soporte", new Vector3(0f, 0f, 0.05f),
                    new Vector3(0.2f, 0.26f, 0.1f), Quaternion.identity, m.RibDark);
                CreateSphere(sconce.transform, "Domo", new Vector3(0f, 0f, 0.14f), 0.18f, m.LampRed);
            }
        }

        // ----------------------------------------------------------------- props

        private static void PlaceProps(Transform parent, Materials m)
        {
            // --- Máquinas: pasarela de paso a babor popa (5 m), conductos contra
            //     estribor, compresor como banco, armario contra el mamparo sur
            //     y estantería de almacén reducida en estribor.
            GameObject walkway = PlaceProp(parent, PropWalkway, "PasarelaBabor",
                new Vector3(-2.6f, 0.04f, -5.1f), 0f, 5f, Anchor.Bottom, 0f);
            // Su chapa del pack es casi blanca: oscurecida a la paleta del casco.
            TintPropMaterials(walkway, 0.55f);
            PlaceProp(parent, PropMus3, "ConductosEstribor",
                new Vector3(3.05f, 0.42f, -4.5f), 0f, 0f, Anchor.Bottom, 0f);
            PlaceBrackets(parent, new Vector3(3.15f, 0.25f, -4.5f), 2.6f, m);
            PlaceProp(parent, PropMus4, "BancoCompresor",
                new Vector3(3.0f, 0.04f, 2.5f), 0f, 0f, Anchor.Bottom, 0f);
            GameObject cabinet = PlaceProp(parent, PropCabinetRed, "ArmarioSud",
                new Vector3(2.6f, 0.04f, -7.4f), 0f, 0f, Anchor.Bottom, 0f);
            // El rojo del pack leía "bombero": bajado un punto.
            TintPropMaterials(cabinet, 0.8f);
            PlaceProp(parent, PropRack, "RackEstribor",
                new Vector3(3.3f, 0.04f, -1.5f), 0f, 0f, Anchor.Bottom, 0f, uniformScale: 0.6f);

            // --- Información: estantería roja y dos taquillas en estribor,
            //     palé en la esquina de proa. La mesa queda libre.
            PlaceProp(parent, PropShelfRed, "EstanteriaRoja",
                new Vector3(3.3f, 0.04f, -10f), 270f, 0f, Anchor.Bottom, 0f);
            PlaceProp(parent, PropLockerA, "TaquillaA",
                new Vector3(-2.5f, 0.04f, -8.55f), 180f, 0f, Anchor.Bottom, 0f);
            PlaceProp(parent, PropLockerC, "TaquillaC",
                new Vector3(-1.6f, 0.04f, -8.55f), 180f, 0f, Anchor.Bottom, 0f);
            PlaceProp(parent, PropPallet, "PaleProa",
                new Vector3(2.9f, 0.04f, -8.9f), 0f, 0f, Anchor.Bottom, 0f);

            // --- Gancho: chatarra en las esquinas de popa, palé con cajas y
            //     lámpara colgante industrial sobre el cabestrante.
            // Hundidas: sus bases de "terreno" deben quedar bajo el forjado.
            // Mus_1/Mus_2 son montones grandes (3,7 y 2,1 m de largo): dentro
            // del testero de popa (z > -22,8) y del costado (|x| < 3,8).
            GameObject scrap = PlaceProp(parent, PropMus2, "ChatarraPopaBabor",
                new Vector3(-3.0f, 0.04f, -21.7f), 40f, 0f, Anchor.Bottom, -0.05f);
            // La lona salía brillante ("plástico mojado"): mate.
            ClampPropSmoothness(scrap, 0.25f);
            GameObject scrapEste = PlaceProp(parent, PropMus1, "ChatarraPopaEstribor",
                new Vector3(2.3f, 0.04f, -20.9f), -15f, 0f, Anchor.Bottom, -0.09f);
            ClampPropSmoothness(scrapEste, 0.25f);
            PlaceProp(parent, PropPallet, "PaleCajas",
                new Vector3(2.4f, 0.04f, -17.2f), 0f, 0f, Anchor.Bottom, 0f);
            BuildCrateStack(parent, new Vector3(2.4f, 0.2f, -17.2f), m);
            // light_1 es un aplique de ~0,8 m: a escala real, colgado del
            // techo, su pantalla queda a ~2,6 m sobre el cabestrante.
            // Luminaria propia (vástago+pantalla+bombilla+jaula) a un lado del
            // eje: el aplique light_1 leía "panel fluorescente" plano y quemado.
            BuildWinchLamp(parent, new Vector3(1.4f, 0f, -20.6f), m);
        }

        private static void BuildWinchLamp(Transform parent, Vector3 position, Materials m)
        {
            GameObject lamp = new GameObject("LamparaCabestrante");
            lamp.transform.SetParent(parent, false);
            lamp.transform.position = position;

            CreateBox(lamp.transform, "Vastago", new Vector3(0f, 2.95f, 0f),
                new Vector3(0.07f, 0.5f, 0.07f), Quaternion.identity, m.RibDark);
            // Pantalla pequeña y bombilla baja: de abajo, la pantalla ancha
            // tapaba la bombilla y la lámpara leía como disco plano.
            CreateCylinder(lamp.transform, "Pantalla", new Vector3(0f, 2.7f, 0f),
                new Vector3(0.32f, 0.05f, 0.32f), Quaternion.identity, m.RibDark);
            CreateSphere(lamp.transform, "Bombilla", new Vector3(0f, 2.56f, 0f), 0.17f, m.BulbWarm);

            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                CreateBox(lamp.transform, "Barrote" + i,
                    new Vector3(Mathf.Cos(a) * 0.13f, 2.56f, Mathf.Sin(a) * 0.13f),
                    new Vector3(0.02f, 0.32f, 0.02f), Quaternion.identity, m.RibDark);
            }
        }

        private static void PlaceBrackets(Transform parent, Vector3 position, float span, Materials m)
        {
            for (int i = -1; i <= 1; i += 2)
            {
                // Desde el forjado hasta el arranque del conducto (0,42 m).
                CreateBox(parent, "SoporteConducto" + (i < 0 ? "N" : "S"),
                    position + new Vector3(0f, -0.21f, i * span * 0.35f),
                    new Vector3(0.1f, 0.4f, 0.14f), Quaternion.identity, m.RibDark);
            }
        }

        private static void BuildCrateStack(Transform parent, Vector3 position, Materials m)
        {
            CreateBox(parent, "CajaA", position + new Vector3(-0.15f, 0.15f, 0f),
                new Vector3(0.5f, 0.3f, 0.45f), Quaternion.Euler(0f, 8f, 0f), m.BulkheadPlate);
            CreateBox(parent, "CajaB", position + new Vector3(0.18f, 0.1f, 0.1f),
                new Vector3(0.42f, 0.2f, 0.4f), Quaternion.Euler(0f, -12f, 0f), m.RustFrame);
        }

        private enum LongAxis { Auto, X, Y, Z }

        /// <summary>
        /// Coloca un prop de terceros: copia URP, corrección de pivote por
        /// volumen (los FBX traen el pivote desplazado hasta decenas de metros),
        /// eje largo orientado al eje del casco, escala opcional y anclaje
        /// (fondo, centro o techo). El volumen se recentra tras cada paso para
        /// que la escala y el anclaje midan sobre la geometría final, y deja en
        /// el log el tamaño alcanzado.
        /// </summary>
        private static GameObject PlaceProp(Transform parent, string sourcePath, string name,
            Vector3 position, float yaw, float targetLongMeters, Anchor anchor, float anchorOffset,
            float uniformScale = 1f, LongAxis longAxis = LongAxis.Auto)
        {
            GameObject prefab = InteriorMapThirdParty.PreparePrefab(sourcePath);
            if (prefab == null) return null;

            GameObject wrapper = new GameObject(name);
            wrapper.transform.SetParent(parent, false);
            wrapper.transform.position = position;
            wrapper.transform.rotation = Quaternion.identity;

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, wrapper.transform);
            instance.transform.localPosition = Vector3.zero;
            // La rotación raíz del prefab orienta el modelo (los FBX vienen con
            // rotX -90 compensado ahí): forzar identity tumba los props altos.

            // 1. Centrar el volumen en el origen del wrapper.
            instance.transform.position += position - ComputeBounds(wrapper).center;

            // 2. Eje largo horizontal (X o Z, nunca tumbar el prop) al Z local.
            Bounds bounds = ComputeBounds(wrapper);
            if (longAxis == LongAxis.Auto)
                longAxis = bounds.size.x > bounds.size.z ? LongAxis.X : LongAxis.Z;
            if (longAxis == LongAxis.X)
                instance.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * instance.transform.localRotation;
            else if (longAxis == LongAxis.Y)
                instance.transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * instance.transform.localRotation;
            instance.transform.position += position - ComputeBounds(wrapper).center;

            // 3. Escala (uniforme y/o largo objetivo solo en el eje largo).
            bounds = ComputeBounds(wrapper);
            Vector3 scale = new Vector3(uniformScale, uniformScale, uniformScale);
            if (targetLongMeters > 0f && bounds.size.z > 0.01f)
                scale.z *= targetLongMeters / bounds.size.z;
            wrapper.transform.localScale = scale;
            instance.transform.position += position - ComputeBounds(wrapper).center;

            // 4. Anclaje vertical sobre el volumen ya escalado.
            bounds = ComputeBounds(wrapper);
            if (anchor == Anchor.Bottom)
                instance.transform.position += Vector3.up * (bounds.extents.y + anchorOffset);
            else if (anchor == Anchor.Top)
                instance.transform.position -= Vector3.up * (bounds.extents.y + anchorOffset);

            // 5. Orientación final del conjunto.
            wrapper.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            Bounds final = ComputeBounds(wrapper);
            Debug.Log("[InteriorMap] Prop " + name + " tamano "
                + final.size.x.ToString("F2") + " " + final.size.y.ToString("F2") + " " + final.size.z.ToString("F2")
                + " centro " + final.center.x.ToString("F2") + " " + final.center.y.ToString("F2") + " " + final.center.z.ToString("F2"));
            return wrapper;
        }

        /// <summary>Oscurece los materiales compartidos de un prop (factor
        /// multiplicativo sobre el color base).</summary>
        private static void TintPropMaterials(GameObject prop, float factor)
        {
            if (prop == null) return;
            foreach (Renderer renderer in prop.GetComponentsInChildren<Renderer>(true))
            {
                Material material = renderer.sharedMaterial;
                if (material == null) continue;
                material.SetColor("_BaseColor", material.GetColor("_BaseColor") * factor);
                EditorUtility.SetDirty(material);
            }
        }

        /// <summary>Fija un tope de smoothness a los materiales de un prop.</summary>
        private static void ClampPropSmoothness(GameObject prop, float maxSmoothness)
        {
            if (prop == null) return;
            foreach (Renderer renderer in prop.GetComponentsInChildren<Renderer>(true))
            {
                Material material = renderer.sharedMaterial;
                if (material == null) continue;
                material.SetFloat("_Smoothness", Mathf.Min(material.GetFloat("_Smoothness"), maxSmoothness));
                EditorUtility.SetDirty(material);
            }
        }

        private static Bounds ComputeBounds(GameObject target)
        {
            Bounds bounds = new Bounds(target.transform.position, Vector3.zero);
            bool first = true;
            foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>())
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
            if (material != null) box.GetComponent<Renderer>().sharedMaterial = material;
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
            if (material != null) cylinder.GetComponent<Renderer>().sharedMaterial = material;
            return cylinder;
        }

        private static GameObject CreateSphere(Transform parent, string name, Vector3 localPosition,
            float diameter, Material material)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = name;
            sphere.transform.SetParent(parent, false);
            sphere.transform.localPosition = localPosition;
            sphere.transform.localScale = Vector3.one * diameter;
            if (material != null) sphere.GetComponent<Renderer>().sharedMaterial = material;
            return sphere;
        }

        private static void ApplyInteriorLayer(Transform parent)
        {
            int layer = LayerMask.NameToLayer("Interior");
            if (layer < 0) return;

            foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = layer;
        }
    }
}
