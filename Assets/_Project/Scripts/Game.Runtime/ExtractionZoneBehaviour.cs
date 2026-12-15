using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Greybox world representation of a Quiet Edge or Loud Early extraction zone.
    /// Rules and countdowns live exclusively in <see cref="RaidExtractionState"/> (Core.Simulation).
    /// </summary>
    public sealed class ExtractionZoneBehaviour : MonoBehaviour
    {
        [SerializeField] private ExtractionZoneType _zoneType = ExtractionZoneType.QuietEdge;
        [SerializeField] private float _zoneRadiusMeters = 3.5f;
        [SerializeField] private string _label = "Ruhiger Rand-Exfil";

        public ExtractionZoneType ZoneType => _zoneType;
        public float ZoneRadiusMeters => _zoneRadiusMeters;
        public string Label => _label;

        public bool ContainsPositionXZ(Vector3 worldPos)
        {
            Vector3 delta = worldPos - transform.position;
            delta.y = 0f;
            return delta.sqrMagnitude <= (_zoneRadiusMeters * _zoneRadiusMeters);
        }
    }
}
