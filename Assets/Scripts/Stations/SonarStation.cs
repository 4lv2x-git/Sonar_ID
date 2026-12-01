using System.Collections.Generic;
using UnityEngine;
using SonarCrew.Core;
using SonarCrew.Multiplayer;
using SonarCrew.Submarine;

namespace SonarCrew.Stations
{
    /// <summary>
    /// Sónar de la sala de sensores. El detector real (SonarSystem, hito 3) vive
    /// en el casco y barre solo: la estación muestra el recuento del último
    /// barrido real y con daño grave queda averiada (el SonarSystem deja de
    /// emitir, así que el recuento no se refresca).
    /// </summary>
    public class SonarStation : StationBase
    {
        [Header("Sónar")]
        [SerializeField] private float pingCooldown = 1.2f;

        private float _nextPingTime;
        private int _contactCount;
        private bool _pinged;

        protected override string DefaultStationName => "Sónar";

        public int ContactCount => _contactCount;
        public bool IsOperational => !HasSevereDamage && HasPower;

        public override string OperateHint => "[X] emitir barrido · [Y] soltar o aléjate";

        public override string StatusText
        {
            get
            {
                if (HasSevereDamage) return "SÓNAR AVERIADO";
                if (!HasPower) return "SÓNAR SIN ENERGÍA";
                if (!_pinged) return "Sónar listo · acciona para barrer";
                return _contactCount == 0
                    ? "Barrido completado · sin contactos"
                    : "Barrido completado · " + _contactCount + " contactos";
            }
        }

        private void OnEnable()
        {
            GameEvents.SonarContactsUpdated += OnContactsUpdated;
        }

        private void OnDisable()
        {
            GameEvents.SonarContactsUpdated -= OnContactsUpdated;
        }

        /// <summary>Recuento del último barrido real del SonarSystem del casco.</summary>
        private void OnContactsUpdated(IReadOnlyList<SonarContact> contacts)
        {
            _contactCount = contacts != null ? contacts.Count : 0;
            _pinged = true;
        }

        protected override void OnOperate(InputRouter router, int slotIndex)
        {
            if (router.GetAttackPressed(slotIndex))
                Ping();
        }

        /// <summary>Emite un barrido manual: refresca el recuento mostrado.</summary>
        public void Ping()
        {
            if (Time.time < _nextPingTime) return;
            _nextPingTime = Time.time + pingCooldown;

            if (!IsOperational)
            {
                _contactCount = 0;
                _pinged = false;
                return;
            }

            // El SonarSystem del casco es quien detecta: aquí solo se marca el
            // refresco; el recuento llega con el próximo SonarContactsUpdated.
            _pinged = true;
        }
    }
}
