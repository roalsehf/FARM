using UnityEngine;

namespace GridFarm
{
    public enum FarmStationKind
    {
        Reset = 0,
        Sale = 1,
        Craft = 3,
        Expansion = 4,
        Workers = 5,
        Vehicles = 6,
        Unload = 7,
        TractorDispatch = 8,
        HarvesterDispatch = 9
    }

    public sealed class FarmStation : MonoBehaviour
    {
        [InspectorName("시설 메뉴 이름")] public string title;
        [InspectorName("시설 기능")] public FarmStationKind kind;
        [InspectorName("메뉴 강조색")] public Color accent = new(.82f, .62f, .25f);
        [InspectorName("상호작용 거리 (m)"), Min(1)] public float interactionDistance = 3;
    }
}
