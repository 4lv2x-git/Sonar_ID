using System;
using System.Collections.Generic;
using UnityEngine;
using SonarCrew.Core;

namespace SonarCrew.Submarine
{
    /// <summary>
    /// Estado de integridad del casco (hito 5) en el interior estático: qué salas
    /// están dañadas y con qué severidad, y quién manda cuando se pierde la
    /// partida. Es el puente entre el <see cref="DamageSystem"/> del proxy y las
    /// <see cref="HullRoom"/> del interior: escribir aquí el daño dispara los
    /// cinco efectos por sala que las estaciones ya aplican (§5 de AGENTS.md) y
    /// abre la fuga que consume <see cref="FloodingSystem"/>.
    /// Daño leve: solo alarma, no toca el estado de la sala. Grave: la sala pierde
    /// su función y queda inundándose. Extremo: derrota inmediata.
    /// </summary>
    public class IntegrityState : MonoBehaviour
    {
        [Tooltip("Salas del interior. Si se deja vacío se resuelven al arrancar, en orden de zona.")]
        [SerializeField] private HullRoom[] rooms = new HullRoom[5];

        private bool _resolved;

        /// <summary>Cambió el daño de una sala (también al repararla, con <see cref="DamageLevel.None"/>).</summary>
        public event Action<HullZone, DamageLevel> RoomDamageChanged;

        public bool IsDefeated { get; private set; }

        public DefeatReason DefeatReason { get; private set; } = DefeatReason.None;

        public IReadOnlyList<HullRoom> Rooms
        {
            get
            {
                ResolveRooms();
                return rooms;
            }
        }

        /// <summary>Salas con daño grave o extremo sin reparar.</summary>
        public int SevereRoomCount
        {
            get
            {
                int count = 0;
                foreach (HullRoom room in Rooms)
                {
                    if (room != null && room.HasSevereDamage) count++;
                }
                return count;
            }
        }

        private void Awake()
        {
            ServiceLocator.Register(this);
            ResolveRooms();
        }

        private void Start()
        {
            ResolveRooms();
        }

        /// <summary>Enlaza las salas de la escena una sola vez, en orden del enum.</summary>
        public void ResolveRooms()
        {
            if (_resolved && rooms != null && rooms.Length > 0 && !HasNullRoom()) return;

            HullRoom[] found = FindObjectsByType<HullRoom>(FindObjectsInactive.Include);
            // Orden estable por zona: el HUD y las pruebas leen las salas en el orden del enum.
            Array.Sort(found, (left, right) => ((int)left.Zone).CompareTo((int)right.Zone));
            if (found.Length > 0)
                rooms = found;

            _resolved = true;
        }

        public HullRoom GetRoom(HullZone zone)
        {
            foreach (HullRoom room in Rooms)
            {
                if (room != null && room.Zone == zone) return room;
            }
            return null;
        }

        public DamageLevel GetDamage(HullZone zone)
        {
            HullRoom room = GetRoom(zone);
            return room != null ? room.Damage : DamageLevel.None;
        }

        /// <summary>
        /// Aplica un impacto sobre la sala. El daño nunca baja de categoría: una
        /// sala ya dañada no se "cura" con un golpe, y el extremo remata la partida.
        /// Devuelve el daño que queda en la sala.
        /// </summary>
        public DamageLevel ApplyDamage(HullZone zone, DamageLevel level)
        {
            if (level == DamageLevel.None) return GetDamage(zone);

            // Leve no deja daño: la alarma la emite el DamageSystem y la sala sigue sana.
            if (level == DamageLevel.Leve)
            {
                DamageLevel current = GetDamage(zone);
                if (current == DamageLevel.None)
                    RoomDamageChanged?.Invoke(zone, DamageLevel.Leve);
                return current;
            }

            if (IsDefeated) return GetDamage(zone);

            HullRoom room = GetRoom(zone);
            DamageLevel target = level == DamageLevel.Extremo ? DamageLevel.Extremo : DamageLevel.Grave;

            if (room == null)
            {
                RoomDamageChanged?.Invoke(zone, target);
            }
            else
            {
                if (room.Damage < target)
                    room.SetDamage(target);
                RoomDamageChanged?.Invoke(zone, room.Damage);
            }

            if (level == DamageLevel.Extremo)
                RequestDefeat(DefeatReason.ExtremeDamage);

            return GetDamage(zone);
        }

        /// <summary>Repara la sala con una chapa: vuelve a estar sana y en servicio.</summary>
        public bool Repair(HullZone zone)
        {
            HullRoom room = GetRoom(zone);
            if (room == null || room.Damage == DamageLevel.None) return false;

            room.Repair();
            RoomDamageChanged?.Invoke(zone, DamageLevel.None);
            return true;
        }

        /// <summary>Derrota: daño extremo o inundación completa. Solo cuenta la primera.</summary>
        public void RequestDefeat(DefeatReason reason)
        {
            if (IsDefeated || reason == DefeatReason.None) return;

            IsDefeated = true;
            DefeatReason = reason;
            GameEvents.RaiseDefeat(reason);
        }

        private bool HasNullRoom()
        {
            if (rooms == null) return true;
            foreach (HullRoom room in rooms)
            {
                if (room == null) return true;
            }
            return false;
        }
    }
}
