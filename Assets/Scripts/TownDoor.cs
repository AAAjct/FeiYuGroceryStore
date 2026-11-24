using DG.Tweening;
using UnityEngine;

namespace FeiYu
{
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class TownDoor : MonoBehaviour
    {
        private const float OpenAngle = 70f;

        [SerializeField] private string doorId;
        [SerializeField] private Transform leftPanel;
        [SerializeField] private Transform rightPanel;
        [SerializeField] private Transform leftHinge;
        [SerializeField] private Transform rightHinge;
        [SerializeField] private BoxCollider2D threshold;
        [SerializeField] private float closedPanelSpan;
        [SerializeField] private bool initiallyOpen;

        public bool IsOpen { get; private set; }
        internal string DoorId => doorId;
        internal bool InitiallyOpen => initiallyOpen;
        internal Bounds GraphBounds => new(transform.TransformPoint(threshold.offset),
            new Vector3(threshold.size.x, threshold.size.y, 1f));

        internal bool IsNear(Vector2 position)
        {
            Vector2 offset = position - (Vector2)GraphBounds.center;
            return Mathf.Abs(offset.x) <= threshold.size.x * .5f + .4f && Mathf.Abs(offset.y) <= 1.45f;
        }

        internal bool IsUnderPointer(Vector2 position)
        {
            Vector2 offset = position - (Vector2)transform.position;
            return Mathf.Abs(offset.x) <= threshold.size.x * .5f && offset.y >= -.16f && offset.y <= 1.16f;
        }

        internal Vector2 ApproachFrom(Vector2 position)
        {
            Vector2 center = GraphBounds.center;
            return center + Vector2.up * (position.y < center.y ? -1f : 1f);
        }

        internal bool OccupiesThreshold(Vector2 position)
        {
            Bounds bounds = GraphBounds;
            bounds.Expand(.34f);
            return bounds.Contains(new Vector3(position.x, position.y, bounds.center.z));
        }

        internal void SetOpen(bool open, bool animate)
        {
            IsOpen = open;
            threshold.enabled = !open;
            if (leftHinge && rightHinge)
            {
                Swing(leftHinge, open ? -OpenAngle : 0f, animate);
                Swing(rightHinge, open ? OpenAngle : 0f, animate);
                return;
            }

            float halfPanelWidth = closedPanelSpan * .25f;
            float offset = open ? threshold.size.x * .5f + halfPanelWidth - .06f : halfPanelWidth;
            Slide(leftPanel, -offset, animate);
            Slide(rightPanel, offset, animate);
        }

        private static void Swing(Transform hinge, float angle, bool animate)
        {
            Quaternion rotation = Quaternion.AngleAxis(angle, Vector3.up);
            hinge.DOKill();
            if (animate)
                hinge.DOLocalRotateQuaternion(rotation, .27f).SetEase(Ease.InOutSine).SetLink(hinge.gameObject);
            else
                hinge.localRotation = rotation;
        }

        private static void Slide(Transform panel, float x, bool animate)
        {
            panel.DOKill();
            if (animate)
                panel.DOLocalMoveX(x, .27f).SetEase(Ease.InOutSine).SetLink(panel.gameObject);
            else
                panel.localPosition = new Vector3(x, panel.localPosition.y, panel.localPosition.z);
        }
    }
}
