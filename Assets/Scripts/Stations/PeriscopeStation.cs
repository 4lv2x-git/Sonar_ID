using UnityEngine;
using SonarCrew.Multiplayer;
using SonarCrew.Core;

namespace SonarCrew.Stations
{
    /// <summary>
    /// Puesto del periscopio en la sala de mandos. El mástil y la cámara viven en
    /// el casco (<see cref="PeriscopeRig"/>, sobre el proxy), así que aquí solo
    /// queda el ocular que usa la tripulación: la estación le pasa el giro al
    /// mástil y le cede la vista al ocupante, como el gancho.
    /// Con daño grave se puede seguir mirando por él, pero la cabeza no rota.
    /// </summary>
    public class PeriscopeStation : StationBase
    {
        [Header("Periscopio")]
        [SerializeField] private float turnSpeed = 140f;
        [SerializeField] private float minPitch = -35f;
        [SerializeField] private float maxPitch = 55f;

        private PeriscopeRig _rig;
        private bool _locked;
        private float _yaw;
        private float _pitch;

        protected override string DefaultStationName => "Periscopio";

        public bool IsLocked => _locked;

        public override string OperateHint => _locked
            ? "Periscopio sin rotación (daño grave)"
            : "Stick derecho mira · [Y] soltar o aléjate";

        public override string StatusText => _locked
            ? "Periscopio fijo (daño grave)"
            : "Rumbo " + Mathf.Repeat(_yaw, 360f).ToString("0") + "º";

        private PeriscopeRig Rig
        {
            get
            {
                if (_rig == null && ServiceLocator.TryGet(out PeriscopeRig found))
                    _rig = found;
                return _rig;
            }
        }

        protected override void OnStationStart()
        {
            if (Rig == null)
                Debug.LogWarning("PeriscopeStation: no hay PeriscopeRig en el casco; el periscopio no da vista.");
        }

        protected override void OnOccupied(CrewController crew)
        {
            PeriscopeRig rig = Rig;
            Camera crewCamera = crew != null ? crew.CrewCamera : null;
            if (rig == null || crewCamera == null) return;

            rig.SetCameraRect(crewCamera.rect, crewCamera.depth + 10);
            rig.SetLook(_yaw, _pitch);
            rig.SetCameraEnabled(true);
        }

        protected override void OnReleased(CrewController crew)
        {
            PeriscopeRig rig = Rig;
            if (rig != null)
                rig.SetCameraEnabled(false);
        }

        protected override void OnOperate(InputRouter router, int slotIndex)
        {
            if (_locked) return;

            Vector2 look = router.GetLook(slotIndex);
            _yaw += look.x * turnSpeed * Time.deltaTime;
            _pitch = Mathf.Clamp(_pitch - look.y * turnSpeed * Time.deltaTime, minPitch, maxPitch);

            PeriscopeRig rig = Rig;
            if (rig != null)
                rig.SetLook(_yaw, _pitch);
        }

        protected override void OnRoomDamage(DamageLevel level)
        {
            _locked = level >= DamageLevel.Grave;
        }
    }
}
