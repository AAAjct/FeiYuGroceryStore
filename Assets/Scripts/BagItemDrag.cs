using System;
using FeiYu.Shop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace FeiYu
{
    internal class ItemPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerMoveHandler, IPointerClickHandler, IPointerDownHandler
    {
        public Action<Vector2> Hover;
        public Action Leave;
        public Action<Vector2> Menu;

        public void OnPointerEnter(PointerEventData e)
        {
            if (!e.dragging)
                Hover(e.position);
        }

        public void OnPointerMove(PointerEventData e)
        {
            if (!e.dragging)
                Hover(e.position);
        }

        public void OnPointerExit(PointerEventData e) => Leave();
        public virtual void OnPointerDown(PointerEventData e) => Leave();
        public virtual void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right)
                Menu(e.position);
        }
    }

    internal sealed class BagItemDrag : ItemPointer, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private RectTransform grid;
        private RectTransform tile;
        private RectTransform art;
        private Image preview;
        private Carrying cargo;
        private BagSlot slot;
        private Action select;
        private Action<BagSlot, int, int, bool> drop;
        private int cell;
        private Vector2 origin;
        private Vector2 grip;
        private Camera eventCamera;
        private Vector2 dragPointer;
        private bool rotated;
        private bool dragging;
        private bool suppressRightClick;
        private int pointerId;

        public void Bind(RectTransform board, Image footprint, RectTransform productArt, Carrying inventory,
            BagSlot item, int cellSize, Action onClick, Action<BagSlot, int, int, bool> onDrop)
        {
            grid = board;
            preview = footprint;
            art = productArt;
            tile = (RectTransform)transform;
            origin = tile.anchoredPosition;
            cargo = inventory;
            slot = item;
            cell = cellSize;
            select = onClick;
            drop = onDrop;
        }

        public override void OnPointerDown(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right)
                suppressRightClick = preview.gameObject.activeSelf;
            base.OnPointerDown(e);
        }

        public override void OnPointerClick(PointerEventData e)
        {
            if (preview.gameObject.activeSelf || (e.button == PointerEventData.InputButton.Right && suppressRightClick))
                return;
            base.OnPointerClick(e);
            if (!dragging && e.button == PointerEventData.InputButton.Left)
                select();
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (dragging || preview.gameObject.activeSelf || e.button != PointerEventData.InputButton.Left)
                return;
            dragging = true;
            pointerId = e.pointerId;
            rotated = slot.rotated;
            eventCamera = e.pressEventCamera;
            e.eligibleForClick = false;
            Leave();
            grip = Local(e.pressPosition) - origin;
            preview.transform.SetAsLastSibling();
            tile.SetAsLastSibling();
            preview.rectTransform.sizeDelta = tile.sizeDelta;
            preview.gameObject.SetActive(true);
            tile.GetComponent<CanvasGroup>().alpha = .65f;
            OnDrag(e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (!dragging || e.pointerId != pointerId)
                return;
            dragPointer = e.position;
            UpdatePreview();
        }

        private void Update()
        {
            if (!dragging || !(Keyboard.current?.rKey.wasPressedThisFrame == true ||
                Mouse.current?.rightButton.wasPressedThisFrame == true))
                return;

            Vector2 size = tile.sizeDelta;
            grip = rotated ? new Vector2(-grip.y, grip.x - size.x) : new Vector2(size.y + grip.y, -grip.x);
            rotated = !rotated;
            SetOrientation(rotated);
            grip.x = Mathf.Clamp(grip.x, 0, tile.sizeDelta.x - .01f);
            grip.y = Mathf.Clamp(grip.y, -tile.sizeDelta.y + .01f, 0);
            preview.rectTransform.sizeDelta = tile.sizeDelta;
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            Vector2 pointer = Local(dragPointer);
            Vector2Int target = Cell(pointer) - Cell(grip);
            tile.anchoredPosition = pointer - grip;
            preview.rectTransform.anchoredPosition = new Vector2(target.x * cell, -target.y * cell);
            preview.color = cargo.Fits(slot, target.x, target.y, rotated)
                ? new Color(.48f, .81f, .59f) : new Color(.90f, .46f, .38f);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (!dragging || e.pointerId != pointerId)
                return;
            Vector2Int target = Cell(Local(e.position)) - Cell(grip);
            ResetDrag();
            drop(slot, target.x, target.y, rotated);
        }

        private Vector2 Local(Vector2 position)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(grid, position, eventCamera, out var point);
            return point - new Vector2(grid.rect.xMin, grid.rect.yMax);
        }

        private Vector2Int Cell(Vector2 point) =>
            new(Mathf.FloorToInt(point.x / cell), Mathf.FloorToInt(-point.y / cell));

        private void OnDisable()
        {
            if (dragging)
                ResetDrag();
        }

        private void ResetDrag()
        {
            dragging = false;
            tile.anchoredPosition = origin;
            SetOrientation(slot.rotated);
            tile.GetComponent<CanvasGroup>().alpha = 1;
            if (preview)
                preview.gameObject.SetActive(false);
        }

        private void SetOrientation(bool turn)
        {
            int width = turn ? slot.parcel.height : slot.parcel.width;
            int height = turn ? slot.parcel.width : slot.parcel.height;
            tile.sizeDelta = new Vector2(width * cell - 2, height * cell - 2);
            art.localRotation = Quaternion.Euler(0, 0, turn ? -90 : 0);
        }
    }
}

