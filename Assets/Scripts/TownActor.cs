using System.Collections.Generic;
using Pathfinding;
using UnityEngine;

namespace FeiYu
{
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class TownActor : MonoBehaviour
    {
        [SerializeField] private string actorId;
        [SerializeField, Min(0.1f)] private float moveSpeed = 4.5f;
        [SerializeField, Min(1f)] private float runMultiplier = 1.6f;
        [SerializeField] private SpriteRenderer appearance;

        private static readonly int[] IdleStates = {
            Animator.StringToHash("IdleSouth"), Animator.StringToHash("IdleEast"), Animator.StringToHash("IdleNorth")
        };
        private static readonly int[] WalkStates = {
            Animator.StringToHash("WalkSouth"), Animator.StringToHash("WalkEast"), Animator.StringToHash("WalkNorth")
        };
        private static readonly int[] RunStates = {
            Animator.StringToHash("RunSouth"), Animator.StringToHash("RunEast"), Animator.StringToHash("RunNorth")
        };

        private readonly List<Vector3> waypoints = new();
        private Rigidbody2D body;
        private Animator animator;
        private Vector2 manualDirection;
        private Vector2 previousPosition;
        private int nextWaypoint;
        private uint routeRequest;
        private bool routePending;
        private bool buildingObscuresActor;
        private bool sprinting;
        private float vehicleSpeed = 1f;
        private bool wasMoving;
        private int facing;
        private int animationState;

        public Vector2 Position => body.position;
        public string ActorId => actorId;
        public bool HasRoute => routePending || nextWaypoint < waypoints.Count;
        internal int SortingOrder => appearance.sortingOrder;
        internal double NextTaskTime { get; set; }

        public void SetBuildingOcclusion(bool obscured) => buildingObscuresActor = obscured;
        public void SetVehicleSpeed(float multiplier) => vehicleSpeed = multiplier;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            animator = GetComponent<Animator>();
            previousPosition = body.position;
        }

        public void SetMovementInput(Vector2 direction, bool sprint)
        {
            manualDirection = Vector2.ClampMagnitude(direction, 1f);
            sprinting = sprint;
            if (manualDirection != Vector2.zero && (routePending || nextWaypoint < waypoints.Count))
                CancelRoute();
        }

        public void WalkTo(Vector2 destination)
        {
            CancelRoute();
            uint request = routeRequest;
            routePending = true;
            AstarPath.StartPath(ABPath.Construct(body.position, destination, result =>
            {
                if (!this || !isActiveAndEnabled || request != routeRequest)
                    return;

                routePending = false;
                if (!result.error)
                    waypoints.AddRange(result.vectorPath);
            }));
        }

        public void Stop()
        {
            manualDirection = Vector2.zero;
            sprinting = false;
            CancelRoute();
            body.linearVelocity = Vector2.zero;
        }

        private void CancelRoute()
        {
            routeRequest++;
            routePending = false;
            waypoints.Clear();
            nextWaypoint = 0;
        }

        private void FixedUpdate()
        {
            Vector2 position = body.position;
            AnimateMovement(position - previousPosition);
            previousPosition = position;

            float step = moveSpeed * (sprinting ? runMultiplier : 1f) * vehicleSpeed * Time.fixedDeltaTime;
            Vector2 nextPosition = position + manualDirection * step;
            if (manualDirection == Vector2.zero)
            {
                while (nextWaypoint < waypoints.Count &&
                       ((Vector2)waypoints[nextWaypoint] - position).sqrMagnitude < 0.0001f)
                    nextWaypoint++;

                if (nextWaypoint < waypoints.Count)
                    nextPosition = Vector2.MoveTowards(position, waypoints[nextWaypoint], step);
            }

            body.MovePosition(nextPosition);
        }

        private void AnimateMovement(Vector2 displacement)
        {
            if (!animator || !animator.runtimeAnimatorController)
                return;

            bool moving = displacement.sqrMagnitude > 0.00001f;
            if (moving)
            {
                bool sideways = Mathf.Abs(displacement.x) >= Mathf.Abs(displacement.y) * 0.96f;
                facing = sideways ? 1 : displacement.y > 0f ? 2 : 0;
                appearance.flipX = sideways && displacement.x < 0f;
            }

            int nextState = !moving ? IdleStates[facing] : (sprinting ? RunStates[facing] : WalkStates[facing]);
            if (nextState != animationState)
            {
                float phase = moving && wasMoving
                    ? Mathf.Repeat(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, 1f)
                    : 0f;
                animator.Play(nextState, 0, phase);
                animationState = nextState;
            }

            float intendedStep = moveSpeed * (sprinting ? runMultiplier : 1f) * vehicleSpeed * Time.fixedDeltaTime;
            animator.speed = moving ? Mathf.Clamp(displacement.magnitude / intendedStep, 0.55f, 1.15f) : 1f;
            wasMoving = moving;
        }

        private void LateUpdate()
        {
            appearance.sortingOrder = buildingObscuresActor ? 1 : -Mathf.RoundToInt(transform.position.y * 100f);
        }
    }
}
