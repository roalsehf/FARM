using UnityEngine;

namespace GridFarm
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Grid Farm/구름 이동")]
    public sealed class FarmCloudDrift : MonoBehaviour
    {
        internal static int RenderLayer => LayerMask.NameToLayer("Farm Clouds");

        [SerializeField, Min(0f), InspectorName("구름 이동 속도 (m/s)")]
        float driftSpeed = .45f;
        [SerializeField, Min(.1f), InspectorName("구름 이동 폭 (m)")]
        float travelDistance = 14f;

        Vector3 origin;
        float phase;

        void Awake()
        {
            int layer = RenderLayer;
            if (layer < 0)
                return;
            foreach (Renderer cloud in GetComponentsInChildren<Renderer>(true))
                cloud.gameObject.layer = layer;
        }

        void OnEnable()
        {
            origin = transform.localPosition;
            phase = 0f;
        }

        void Update()
        {
            float distance = Mathf.Max(.1f, travelDistance);
            phase = Mathf.Repeat(phase + Time.unscaledDeltaTime * driftSpeed / distance, Mathf.PI * 2f);
            var offset = new Vector3(Mathf.Sin(phase), 0f, Mathf.Sin(phase * 2f) * .2f) * distance;
            transform.localPosition = origin + offset;
        }
    }
}
