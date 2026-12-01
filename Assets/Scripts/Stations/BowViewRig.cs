using UnityEngine;
using SonarCrew.Core;
using SonarCrew.Multiplayer;

namespace SonarCrew.Stations
{
    /// <summary>
    /// Vista de proa montada en el casco: una cámara fija que mira al frente desde
    /// la posición real del submarino y no la mueve el jugador. Es una ayuda de
    /// pilotaje mientras se manejan las palancas o el timón: se enciende solo
    /// mientras alguien ocupa una de esas estaciones y le cede su rect de pantalla,
    /// igual que el periscopio. No ve el interior estático ni el propio casco.
    /// Las dos estaciones de mando pueden compartirla, así que se apaga cuando la
    /// suelta el último ocupante.
    /// <para>
    /// Es <b>temporal</b>: existe para probar el pilotaje, las colisiones y el
    /// sistema de daño. Cuando el hito esté cerrado se retira junto con
    /// <see cref="SonarCrew.EditorTools.BowSetup"/> y las llamadas de cesión de
    /// vista de <see cref="LeversStation"/> y <see cref="WheelStation"/>.
    /// </para>
    /// </summary>
    public class BowViewRig : MonoBehaviour
    {
        [Header("Montaje")]
        [SerializeField] private Camera viewCamera;

        [Header("Visión")]
        [Tooltip("Capas que ve la vista de proa. El interior y el casco se descartan siempre.")]
        [SerializeField] private LayerMask worldMask;

        private int _holders;

        public Camera ViewCamera => viewCamera;
        public bool CameraEnabled => viewCamera != null && viewCamera.enabled;

        private void Awake()
        {
            ServiceLocator.Register(this);

            if (viewCamera == null) return;

            int mask = worldMask.value;
            if (mask == 0) mask = MaskOf("World") | MaskOf("Hazard");
            viewCamera.cullingMask = mask & ~MaskOf("Interior") & ~MaskOf("HullProxy");
            viewCamera.enabled = false;
        }

        /// <summary>
        /// Cede la vista al ocupante de una estación de mando: mismo rect que su
        /// cámara y por encima, para taparla solo en su trozo de pantalla dividida.
        /// </summary>
        public bool CedeTo(CrewController crew)
        {
            if (viewCamera == null || crew == null) return false;

            Camera crewCamera = crew.CrewCamera;
            if (crewCamera == null) return false;

            viewCamera.rect = crewCamera.rect;
            viewCamera.depth = crewCamera.depth + 10;
            viewCamera.enabled = true;
            _holders++;
            return true;
        }

        /// <summary>Suelta la vista; se apaga cuando ya no la retiene nadie.</summary>
        public void Release()
        {
            _holders = Mathf.Max(0, _holders - 1);
            if (_holders > 0 || viewCamera == null) return;
            viewCamera.enabled = false;
        }

        private static int MaskOf(string layerName)
        {
            int layer = LayerMask.NameToLayer(layerName);
            return layer >= 0 ? 1 << layer : 0;
        }
    }
}
