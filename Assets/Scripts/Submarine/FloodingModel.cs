using System.Collections.Generic;
using UnityEngine;
using SonarCrew.Core;

namespace SonarCrew.Submarine
{
    /// <summary>
    /// Reglas de inundación sin MonoBehaviour: fugas por sala, subida y bajada del
    /// nivel y bloqueo del modo de agua. Separarlas del sistema que las conduce
    /// permite comprobarlas sin Play mode (§8 de AGENTS.md).
    /// El nivel es una fracción 0..1 del casco; 1 es la inundación total y la
    /// derrota. Reparar una fuga no baja el agua: solo cierra la fuga (§5).
    /// </summary>
    public sealed class FloodingModel
    {
        private readonly HashSet<HullZone> _leaks = new HashSet<HullZone>();

        public FloodingModel(bool neverFalls)
        {
            NeverFalls = neverFalls;
        }

        /// <summary>El nivel nunca baja, ni siquiera sin daños.</summary>
        public bool NeverFalls { get; private set; }

        /// <summary>El modo ya no se puede cambiar: la partida ha empezado.</summary>
        public bool ModeLocked { get; private set; }

        /// <summary>Nivel de agua 0..1.</summary>
        public float Level { get; private set; }

        public int OpenLeaks => _leaks.Count;

        public bool IsFlooded => Level >= 1f;

        public bool HasLeak(HullZone zone) => _leaks.Contains(zone);

        /// <summary>Cambia el modo antes del inicio. Falso si la partida ya empezó.</summary>
        public bool SetMode(bool neverFalls)
        {
            if (ModeLocked) return false;
            NeverFalls = neverFalls;
            return true;
        }

        /// <summary>Bloquea el ajuste para el resto de la partida.</summary>
        public void Lock() => ModeLocked = true;

        /// <summary>Abre la fuga de la sala. Falso si ya estaba abierta.</summary>
        public bool OpenLeak(HullZone zone) => _leaks.Add(zone);

        /// <summary>Cierra la fuga de la sala. Falso si no había fuga.</summary>
        public bool CloseLeak(HullZone zone) => _leaks.Remove(zone);

        /// <summary>Fija el nivel (arranque y pruebas).</summary>
        public void SetLevel(float level) => Level = Mathf.Clamp01(level);

        /// <summary>
        /// Avanza el agua: sube con cada fuga abierta y baja solo si no hay
        /// ninguna y el modo lo permite.
        /// </summary>
        public void Step(float deltaTime, WaterConfig config)
        {
            if (config == null || deltaTime <= 0f) return;

            float delta;
            if (_leaks.Count > 0)
            {
                // Varias fugas suben más rápido, pero con un tope: el casco no se
                // llena al instante por tener cinco salas abiertas.
                float perSecond = Mathf.Min(config.risePerSecondPerLeak * _leaks.Count, config.maxRisePerSecond);
                delta = perSecond * deltaTime;
            }
            else if (NeverFalls)
            {
                delta = 0f;
            }
            else
            {
                delta = -config.drainPerSecond * deltaTime;
            }

            Level = Mathf.Clamp01(Level + delta);
        }
    }
}
