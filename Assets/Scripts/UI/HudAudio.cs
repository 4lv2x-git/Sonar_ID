using UnityEngine;
using SonarCrew.Core;
using SonarCrew.Environment;
using SonarCrew.Multiplayer;
using SonarCrew.Stations;
using SonarCrew.Submarine;

namespace SonarCrew.UI
{
    /// <summary>
    /// Sonido del HUD (hito 6b): reproduce los efectos generados por
    /// `SonarCrew > Hito 6b (persona B) > Generar audio procedural`
    /// (Assets/Resources/Audio) al pulsar los eventos globales: ocupar y
    /// soltar estación, alarmas, impactos del casco, fugas, reparación,
    /// pings del sónar y victoria/derrota. Es un único componente global:
    /// el mismo sonido para toda la tripulación, como el panel de integridad.
    /// </summary>
    public class HudAudio : MonoBehaviour
    {
        private const string ClipsFolder = "Audio/";

        /// <summary>Separación mínima entre alarmas: los impactos ráfagan.</summary>
        private const float AlarmCooldown = 1.4f;

        /// <summary>El ping del sónar es ambiente: muy bajo y sin saturar.</summary>
        private const float SonarVolume = 0.22f;

        private AudioSource _source;
        private AudioClip _occupy;
        private AudioClip _release;
        private AudioClip _alarm;
        private AudioClip _ping;
        private AudioClip _impact;
        private AudioClip _leak;
        private AudioClip _repair;
        private AudioClip _victory;
        private AudioClip _defeat;
        private float _nextAlarmAt;
        private float _nextPingAt;

        /// <summary>La pantalla del sónar solo se abre en su estación; su ping también.</summary>
        private bool _sonarStationInUse;

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.volume = 1f;

            _occupy = Load("sfx_ocupar");
            _release = Load("sfx_soltar");
            _alarm = Load("sfx_alarma");
            _ping = Load("sfx_ping");
            _impact = Load("sfx_impacto");
            _leak = Load("sfx_fuga");
            _repair = Load("sfx_reparar");
            _victory = Load("sfx_victoria");
            _defeat = Load("sfx_derrota");
        }

        private void OnEnable()
        {
            GameEvents.StationOccupied += OnStationOccupied;
            GameEvents.StationReleased += OnStationReleased;
            GameEvents.AlarmRaised += OnAlarmRaised;
            GameEvents.HullImpacted += OnHullImpacted;
            GameEvents.LeakOpened += OnLeakOpened;
            GameEvents.LeakClosed += OnLeakClosed;
            GameEvents.TreasureRecovered += OnTreasureRecovered;
            GameEvents.DefeatRaised += OnDefeatRaised;
            GameEvents.SonarContactsUpdated += OnSonarContactsUpdated;
        }

        private void OnDisable()
        {
            GameEvents.StationOccupied -= OnStationOccupied;
            GameEvents.StationReleased -= OnStationReleased;
            GameEvents.AlarmRaised -= OnAlarmRaised;
            GameEvents.HullImpacted -= OnHullImpacted;
            GameEvents.LeakOpened -= OnLeakOpened;
            GameEvents.LeakClosed -= OnLeakClosed;
            GameEvents.TreasureRecovered -= OnTreasureRecovered;
            GameEvents.DefeatRaised -= OnDefeatRaised;
            GameEvents.SonarContactsUpdated -= OnSonarContactsUpdated;
        }

        private static AudioClip Load(string clipName)
        {
            AudioClip clip = Resources.Load<AudioClip>(ClipsFolder + clipName);
            if (clip == null)
                Debug.LogWarning("[HudAudio] Falta el clip " + clipName + " (Assets/Resources/" +
                                  ClipsFolder + "). Ejecuta SonarCrew > Hito 6b (persona B) > Generar audio procedural.");
            return clip;
        }

        // ------------------------------------------------------------- eventos

        private void OnStationOccupied(IStation station, CrewController crew)
        {
            // Tono por jugador: refuerza de oído quién tomó la estación.
            int slot = crew != null && crew.Slot != null ? crew.Slot.Index : 0;
            Play(_occupy, 0.8f, 1f + 0.12f * slot);

            if (station is SonarStation)
                _sonarStationInUse = true;
        }

        private void OnStationReleased(IStation station, CrewController crew)
        {
            int slot = crew != null && crew.Slot != null ? crew.Slot.Index : 0;
            Play(_release, 0.6f, 1f + 0.12f * slot);

            if (station is SonarStation)
                _sonarStationInUse = false;
        }

        private void OnAlarmRaised()
        {
            if (Time.time < _nextAlarmAt) return;
            _nextAlarmAt = Time.time + AlarmCooldown;
            Play(_alarm, 0.9f);
        }

        private void OnHullImpacted(float impulse, Vector3 point, HullZone zone, DamageLevel level)
        {
            float volume = level == DamageLevel.Leve ? 0.5f : level == DamageLevel.Grave ? 0.85f : 1f;
            Play(_impact, volume, level == DamageLevel.Leve ? 1f : 0.8f);
        }

        private void OnLeakOpened(HullZone zone)
        {
            Play(_leak, 0.75f);
        }

        private void OnLeakClosed(HullZone zone)
        {
            Play(_repair, 0.8f);
        }

        private void OnTreasureRecovered(TreasureCollectible treasure)
        {
            Play(_victory, 1f);
        }

        private void OnDefeatRaised(DefeatReason reason)
        {
            Play(_defeat, 1f);
        }

        private void OnSonarContactsUpdated(System.Collections.Generic.IReadOnlyList<SonarContact> contacts)
        {
            // El ping es el monitor de la estación de sónar: solo suena cuando
            // alguien la está usando. En agua despejada, silencio.
            int count = contacts != null ? contacts.Count : 0;
            if (count == 0 || !_sonarStationInUse || Time.time < _nextPingAt) return;
            _nextPingAt = Time.time + 0.6f;
            Play(_ping, SonarVolume);
        }

        private void Play(AudioClip clip, float volume, float pitch = 1f)
        {
            if (clip == null || _source == null) return;

            _source.pitch = pitch;
            _source.PlayOneShot(clip, volume);
        }
    }
}
