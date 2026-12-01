using UnityEngine;

namespace SonarCrew.Submarine
{
    /// <summary>
    /// Regla del agua (§5 de AGENTS.md). El modo se elige **antes** de empezar y
    /// queda bloqueado durante la partida; el valor por defecto es el nivel de
    /// agua que baja lentamente mientras el casco no tenga fugas.
    /// </summary>
    [CreateAssetMenu(fileName = "WaterConfig", menuName = "SonarCrew/Water Config")]
    public class WaterConfig : ScriptableObject
    {
        [Header("Modo del agua")]
        [Tooltip("Desactivado por defecto: sin daños el nivel baja lentamente. " +
                 "Activado: el agua nunca baja, ni siquiera con el casco sano.")]
        public bool aguaNuncaBaja;

        [Header("Ritmo (fracción del casco por segundo)")]
        [Tooltip("Subida por cada fuga abierta.")]
        public float risePerSecondPerLeak = 0.012f;

        [Tooltip("Tope de subida con varias fugas a la vez.")]
        public float maxRisePerSecond = 0.05f;

        [Tooltip("Bajada mientras no hay ninguna fuga abierta y el modo lo permite.")]
        public float drainPerSecond = 0.008f;

        private void OnValidate()
        {
            risePerSecondPerLeak = Mathf.Max(0f, risePerSecondPerLeak);
            maxRisePerSecond = Mathf.Max(risePerSecondPerLeak, maxRisePerSecond);
            drainPerSecond = Mathf.Max(0f, drainPerSecond);
        }
    }
}
