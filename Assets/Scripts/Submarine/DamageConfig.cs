using UnityEngine;
using SonarCrew.Core;

namespace SonarCrew.Submarine
{
    /// <summary>
    /// Balance del daño del casco (hito 5). Los umbrales se miden en impulso de
    /// colisión (kg·m/s); con la masa 1 del proxy equivalen a m/s de impacto.
    /// Vive en un ScriptableObject para no repetir literales entre el
    /// <c>DamageSystem</c>, las pruebas y el balanceo (§4 de AGENTS.md).
    /// </summary>
    [CreateAssetMenu(fileName = "DamageConfig", menuName = "SonarCrew/Damage Config")]
    public class DamageConfig : ScriptableObject
    {
        [Header("Umbrales de impulso (kg·m/s)")]
        [Tooltip("Por debajo de este impulso el golpe no hace daño: solo el roce del casco.")]
        public float lightImpulse = 2f;

        [Tooltip("A partir de aquí el daño es grave: alarma, fuga e impacto en la función de la sala.")]
        public float severeImpulse = 5.5f;

        [Tooltip("A partir de aquí el daño es extremo: derrota inmediata.")]
        public float extremeImpulse = 13f;

        [Header("Repetición")]
        [Tooltip("Tiempo mínimo entre dos impactos con daño en la misma sala (una colisión no debe contar por frame).")]
        public float impactCooldown = 0.5f;

        [Header("Reparación")]
        [Tooltip("Chapas metálicas disponibles al empezar la partida.")]
        public int plateCapacity = 6;

        /// <summary>Severidad que corresponde a un impulso de colisión.</summary>
        public DamageLevel Classify(float impulse)
        {
            if (impulse >= extremeImpulse) return DamageLevel.Extremo;
            if (impulse >= severeImpulse) return DamageLevel.Grave;
            if (impulse >= lightImpulse) return DamageLevel.Leve;
            return DamageLevel.None;
        }

        private void OnValidate()
        {
            // Los tres umbrales deben quedar ordenados: el balanceo los edita a mano.
            lightImpulse = Mathf.Max(0f, lightImpulse);
            severeImpulse = Mathf.Max(lightImpulse, severeImpulse);
            extremeImpulse = Mathf.Max(severeImpulse, extremeImpulse);
            plateCapacity = Mathf.Max(0, plateCapacity);
            impactCooldown = Mathf.Max(0f, impactCooldown);
        }
    }
}
