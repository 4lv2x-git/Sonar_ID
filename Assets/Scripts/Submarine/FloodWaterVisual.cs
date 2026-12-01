using UnityEngine;
using SonarCrew.Core;

namespace SonarCrew.Submarine
{
    /// <summary>
    /// Agua visible dentro del casco (hito 5): sube con el nivel de
    /// <see cref="FloodingSystem"/> para que la tripulación vea en la sala
    /// estática lo que ocurre en el casco. Es un plano grande sin collider; el
    /// nivel es único para todo el submarino, como el de la regla del agua.
    /// </summary>
    public class FloodWaterVisual : MonoBehaviour
    {
        [Tooltip("Plano de agua que sube y baja.")]
        [SerializeField] private Transform waterSurface;

        [Tooltip("Altura del plano con el casco seco (por debajo del suelo).")]
        [SerializeField] private float emptyHeight = -0.35f;

        [Tooltip("Altura del plano con la inundación completa.")]
        [SerializeField] private float floodedHeight = 2.2f;

        private FloodingSystem _flooding;

        private void Update()
        {
            FloodingSystem flooding = _flooding;
            if (flooding == null)
            {
                if (!ServiceLocator.TryGet(out flooding)) return;
                _flooding = flooding;
            }

            if (waterSurface == null) return;

            Vector3 local = waterSurface.localPosition;
            local.y = Mathf.Lerp(emptyHeight, floodedHeight, flooding.WaterLevel);
            waterSurface.localPosition = local;
        }

        /// <summary>Inyecta el plano y sus dos alturas desde la herramienta de Editor.</summary>
        public void Configure(Transform surface, float empty, float flooded)
        {
            waterSurface = surface;
            emptyHeight = empty;
            floodedHeight = flooded;
        }
    }
}
