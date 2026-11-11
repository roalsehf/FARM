using UnityEngine;

namespace GridFarm
{
    public enum FarmStationKind
    {
        Reset, Sale, Upgrade, Craft, Expansion, Workers, Vehicles, Unload
    }

    public sealed class FarmStation : MonoBehaviour
    {
        public string title;
        public FarmStationKind kind;
        public Color accent = new(.82f, .62f, .25f);
        [Min(1)] public float interactionDistance = 3;
    }
}
