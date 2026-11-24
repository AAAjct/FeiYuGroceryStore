using System.Collections.Generic;
using FeiYu.Shop;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace FeiYu
{
    [DefaultExecutionOrder(-50)]
    public sealed class TownPlayer : MonoBehaviour
    {
        private const string LastActorPreference = "FeiYu.SinglePlayer.ControlledActor";
        private const string LocalAccount = "local";

        [SerializeField] private TownNavigation navigation;
        [SerializeField] private Camera view;
        [SerializeField] private CinemachineCamera cameraRig;
        [FormerlySerializedAs("initialViewer")]
        [SerializeField] private TownActor initialActor;
        [SerializeField] private TownShop shop;
        [SerializeField] private TownBuilding[] buildings;
        [SerializeField] private LayerMask actors;
        [SerializeField, Min(1f)] private float overviewSize = 11.25f;
        [SerializeField, Min(1f)] private float followSize = 4.25f;

        private readonly List<Collider2D> actorHits = new();
        private readonly RoomRoster roster = new(System.Array.Empty<string>(), System.Array.Empty<string>());
        private TownActor actor;
        private TownActor lastActor;
        private TownActor selectedActor;
        private Vector2 cameraCenter;
        private Vector2 dragPosition;
        private Vector2 actorCardPosition;
        private float lastActorClick;
        private float overviewZoom;
        private bool dragging;

        private void Start()
        {
            cameraCenter = cameraRig.transform.position;
            overviewZoom = overviewSize;
            roster.Join(LocalAccount, out _);
            if (initialActor)
                RegisterActor(initialActor);
            TryPossess(RestoreActor());
            cameraRig.Lens.OrthographicSize = IsOverview ? overviewZoom : followSize;
        }

        public TownActor ControlledActor => actor;
        private bool IsOverview => !actor;

        internal void RegisterActor(TownActor candidate) => roster.AddRole(candidate.ActorId);

        internal bool IsActorControlled(TownActor candidate) => roster.IsClaimed(candidate.ActorId);

        private TownActor RestoreActor()
        {
            string savedActorId = PlayerPrefs.GetString(LastActorPreference);
            if (!string.IsNullOrEmpty(savedActorId))
            {
                foreach (TownActor candidate in FindObjectsByType<TownActor>())
                    if (candidate.ActorId == savedActorId)
                        return candidate;
            }

            return initialActor;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard != null && keyboard.tabKey.wasPressedThisFrame)
            {
                if (IsOverview)
                    TryPossess(lastActor);
                else
                    ReleaseActor();
            }
            if (shop && shop.HandleInput(keyboard))
            {
                if (actor)
                    actor.SetMovementInput(Vector2.zero, false);
                selectedActor = null;
                shop.ClearWorldPointer();
                return;
            }

            if (keyboard?.escapeKey.wasPressedThisFrame == true)
            {
                if (actor)
                    ReleaseActor();
                else if (shop)
                    shop.CancelPlacement();
                selectedActor = null;
            }

            Vector2 direction = keyboard == null ? Vector2.zero : new Vector2(
                KeyAxis(keyboard.dKey.isPressed, keyboard.aKey.isPressed),
                KeyAxis(keyboard.wKey.isPressed, keyboard.sKey.isPressed));
            bool sprinting = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
            if (actor)
                actor.SetMovementInput(direction, sprinting);
            if (direction != Vector2.zero && shop)
                shop.CancelWorldInteraction();
            if (mouse == null || (shop && shop.IsPointerOnUi) || (IsOverview && PanOverview(mouse)))
            {
                selectedActor = null;
                if (shop)
                    shop.ClearWorldPointer();
                return;
            }

            Vector2 pointer = mouse.position.ReadValue();
            Vector2 point = ScreenToMap(pointer);
            bool leftClick = mouse.leftButton.wasPressedThisFrame;
            bool rightClick = mouse.rightButton.wasPressedThisFrame;
            if (IsOverview)
            {
                if (leftClick)
                    SelectActorAt(point, pointer);
                if (rightClick)
                    selectedActor = null;
                if (shop && selectedActor)
                    shop.ShowActorInfo(selectedActor, actorCardPosition);
                else if (shop && (leftClick || !shop.BuildPointer(point, pointer, rightClick)))
                    shop.ClearWorldPointer();
                return;
            }
            if (shop && shop.HandleWorldPointer(point, pointer, leftClick, rightClick))
                return;
            if (leftClick && actor && direction == Vector2.zero && navigation.TryGetDestination(point, out Vector2 destination))
            {
                if (shop)
                    shop.CancelWorldInteraction();
                actor.WalkTo(destination);
            }
        }

        internal bool IsVisible(Vector2 point)
        {
            if (IsOverview)
                return true;
            foreach (TownBuilding building in buildings)
                if (building.Contains(point))
                    return building.InteriorVisible;
            return true;
        }

        private bool PanOverview(Mouse mouse)
        {
            float wheel = mouse.scroll.ReadValue().y;
            if (wheel != 0f)
                overviewZoom = Mathf.Clamp(overviewZoom * Mathf.Pow(.85f, Mathf.Sign(wheel)),
                    followSize, Mathf.Max(overviewSize, navigation.Bounds.height * .5f));
            if (!mouse.middleButton.isPressed)
            {
                dragging = false;
                return false;
            }

            Vector2 pointer = mouse.position.ReadValue();
            if (dragging)
                cameraCenter += ScreenToMap(dragPosition) - ScreenToMap(pointer);
            dragPosition = pointer;
            dragging = true;
            return true;
        }

        private void SelectActorAt(Vector2 point, Vector2 pointer)
        {
            TownActor target = null;
            var filter = new ContactFilter2D { useTriggers = true };
            filter.SetLayerMask(actors);
            Physics2D.OverlapPoint(point, filter, actorHits);
            foreach (Collider2D hit in actorHits)
            {
                TownActor candidate = hit.GetComponentInParent<TownActor>();
                if (candidate && (!target || candidate.SortingOrder > target.SortingOrder))
                    target = candidate;
            }

            float now = Time.unscaledTime;
            if (target && target == selectedActor && now - lastActorClick <= .3f && TryPossess(target))
            {
                if (shop && shop.Audio)
                    shop.Audio.Play(TownAudio.Cue.ActorSelect);
                PlayerPrefs.SetString(LastActorPreference, target.ActorId);
                PlayerPrefs.Save();
                return;
            }
            selectedActor = target;
            lastActorClick = now;
            actorCardPosition = pointer;
        }

        private bool TryPossess(TownActor target)
        {
            if (!target || !roster.Claim(LocalAccount, target.ActorId))
                return false;

            target.Stop();
            actor = lastActor = target;
            selectedActor = null;
            dragging = false;
            if (shop)
            {
                shop.CancelBuildMenu();
                shop.SetActiveActor(actor);
                shop.Audio?.SetOverview(false);
            }
            return true;
        }

        private void ReleaseActor()
        {
            roster.Release(LocalAccount);
            actor.Stop();
            actor.SetBuildingOcclusion(false);
            actor = null;
            dragging = false;
            if (shop)
            {
                shop.SetActiveActor(null);
                shop.Audio?.SetOverview(true);
            }
        }

        private void LateUpdate()
        {
            float cameraBlend = 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime);
            if (actor)
                cameraCenter = Vector2.Lerp(cameraCenter, actor.transform.position, cameraBlend);
            cameraRig.Lens.OrthographicSize = Mathf.Lerp(cameraRig.Lens.OrthographicSize,
                IsOverview ? overviewZoom : followSize, cameraBlend);
            navigation.SetOverviewGrid(IsOverview, shop ? shop.CanPlaceAt : null);
            if (shop && shop.Audio)
                shop.Audio.UpdateFootsteps(actor);

            Vector2? viewerPosition = actor ? (Vector2)actor.transform.position : null;
            bool obscured = false;
            foreach (var building in buildings)
                obscured |= building.UpdateCutaway(viewerPosition, IsOverview);
            if (actor)
                actor.SetBuildingOcclusion(obscured);

            Rect bounds = navigation.Bounds;
            float halfHeight = cameraRig.Lens.OrthographicSize;
            float halfWidth = halfHeight * view.aspect;
            cameraCenter.x = ClampToMap(cameraCenter.x, bounds.xMin, bounds.xMax, halfWidth);
            cameraCenter.y = ClampToMap(cameraCenter.y, bounds.yMin, bounds.yMax, halfHeight);
            cameraRig.transform.position = new Vector3(cameraCenter.x, cameraCenter.y, cameraRig.transform.position.z);
        }

        private Vector2 ScreenToMap(Vector2 pointer)
        {
            return view.ScreenToWorldPoint(new Vector3(pointer.x, pointer.y, -view.transform.position.z));
        }

        internal Vector2 MapToScreen(Vector2 point) => view.WorldToScreenPoint(point);

        private static float KeyAxis(bool positive, bool negative)
        {
            return (positive ? 1f : 0f) - (negative ? 1f : 0f);
        }

        private static float ClampToMap(float coordinate, float minimum, float maximum, float halfSize)
        {
            return maximum - minimum < halfSize * 2f
                ? (minimum + maximum) * 0.5f
                : Mathf.Clamp(coordinate, minimum + halfSize, maximum - halfSize);
        }
    }
}
