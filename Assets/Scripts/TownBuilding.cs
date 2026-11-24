using UnityEngine;

namespace FeiYu
{
    public sealed class TownBuilding : MonoBehaviour
    {
        [SerializeField] private Rect footprint;
        [SerializeField] private Rect[] footprintSections = System.Array.Empty<Rect>();
        [SerializeField] private GameObject exterior;
        [SerializeField] private GameObject interiorDetails;

        private SpriteRenderer[] roofSections;
        internal bool InteriorVisible => interiorDetails.activeSelf;

        private void Awake()
        {
            roofSections = exterior.GetComponentsInChildren<SpriteRenderer>(true);
        }

        public bool Contains(Vector2 point)
        {
            if (footprintSections.Length == 0)
                return footprint.Contains(point);

            foreach (Rect section in footprintSections)
                if (section.Contains(point))
                    return true;

            return false;
        }

        public bool UpdateCutaway(Vector2? viewer, bool overview)
        {
            bool showInterior = overview || (viewer.HasValue && Contains(viewer.Value));
            if (exterior.activeSelf == showInterior)
                exterior.SetActive(!showInterior);
            if (interiorDetails.activeSelf != showInterior)
                interiorDetails.SetActive(showInterior);

            if (showInterior)
                return false;

            bool obscured = false;
            foreach (SpriteRenderer section in roofSections)
            {
                bool blocksViewer = viewer.HasValue && BlocksViewer(section, viewer.Value);
                obscured |= blocksViewer;
                Color color = section.color;
                float opacity = blocksViewer ? .30f : 1f;
                if (color.a == opacity)
                    continue;

                color.a = opacity;
                section.color = color;
            }
            return obscured;
        }

        private static bool BlocksViewer(SpriteRenderer surface, Vector2 feet)
        {
            Bounds bounds = surface.bounds;
            return surface.sortingOrder >= -Mathf.RoundToInt(feet.y * 100f) &&
                   feet.x >= bounds.min.x && feet.x <= bounds.max.x &&
                   feet.y < bounds.max.y && feet.y + 1.5f > bounds.min.y;
        }
    }
}
