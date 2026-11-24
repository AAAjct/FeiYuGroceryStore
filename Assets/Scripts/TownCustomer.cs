using Pathfinding;
using UnityEngine;
using FeiYu.Shop;

namespace FeiYu
{
    [RequireComponent(typeof(SpriteRenderer), typeof(Animator))]
    public sealed class TownCustomer : MonoBehaviour
    {
        private enum Visit { Door, Shelf, Queue, Exit }

        private static readonly int[] IdleStates = {
            Animator.StringToHash("IdleSouth"), Animator.StringToHash("IdleEast"), Animator.StringToHash("IdleNorth")
        };
        private static readonly int[] WalkStates = {
            Animator.StringToHash("WalkSouth"), Animator.StringToHash("WalkEast"), Animator.StringToHash("WalkNorth")
        };
        private TownShop shop;
        private SpriteRenderer sprite;
        private Animator animator;
        private int facing;
        private int animationState;
        private Goods purchase;
        private Fixture shelf;
        private Visit visit;
        private Vector2 target;
        private Vector3[] route;
        private int next;
        private bool waitingForPath;
        private int sequence;

        public bool Ready => visit == Visit.Queue && !waitingForPath && route != null &&
            next >= route.Length && Vector2.Distance(transform.position, shop.QueuePosition(this)) < .4f;
        public bool InGrocery => visit == Visit.Shelf || visit == Visit.Queue ||
            (visit == Visit.Exit && transform.position.y >= TownShop.Entrance.y + .5f);

        private void Awake()
        {
            sprite = GetComponent<SpriteRenderer>();
            animator = GetComponent<Animator>();
        }

        internal void Begin(TownShop owner, Goods desired)
        {
            shop = owner;
            sprite.sortingOrder = -Mathf.RoundToInt(transform.position.y * 100);
            purchase = desired;
            visit = Visit.Door;
            Walk(TownShop.Entrance);
        }

        private void Update()
        {
            if (!shop || waitingForPath)
                return;
            if (visit == Visit.Queue)
            {
                Vector2 queuePoint = shop.QueuePosition(this);
                if (queuePoint != target)
                {
                    Walk(queuePoint);
                    return;
                }
            }
            if (route == null)
            {
                if (visit == Visit.Exit)
                    Despawn();
                else
                    Leave();
                return;
            }
            if (next < route.Length)
            {
                Vector2 previous = transform.position;
                transform.position = Vector2.MoveTowards(previous, route[next], Time.deltaTime * 4.1f);
                Animate((Vector2)transform.position - previous);
                sprite.sortingOrder = -Mathf.RoundToInt(transform.position.y * 100);
                if (Vector2.Distance(transform.position, route[next]) < .02f)
                    next++;
                return;
            }
            Animate(Vector2.zero);
            switch (visit)
            {
                case Visit.Door:
                    if (shop.CanEnterGrocery && shop.FindShopShelf(purchase, transform.position) is { } found)
                    {
                        visit = Visit.Shelf;
                        shelf = found;
                        Walk(shop.ShelfApproach(shelf));
                    }
                    else
                        Leave();
                    break;
                case Visit.Shelf:
                    if (shop.EnterQueue(this, shelf, purchase))
                    {
                        visit = Visit.Queue;
                        Walk(shop.QueuePosition(this));
                    }
                    else
                        Leave();
                    break;
                case Visit.Exit:
                    Despawn();
                    break;
            }
        }

        internal void Leave()
        {
            visit = Visit.Exit;
            Walk(TownShop.StreetExit);
        }

        private void Despawn()
        {
            shop.RemoveCustomer(this);
            Destroy(gameObject);
        }

        internal void Repath()
        {
            if (visit == Visit.Shelf)
            {
                shelf = shop.FindShopShelf(purchase, transform.position);
                if (shelf == null)
                    Leave();
                else
                    Walk(shop.ShelfApproach(shelf));
                return;
            }
            Walk(visit == Visit.Queue ? shop.QueuePosition(this) : target);
        }

        private void Walk(Vector2 destination)
        {
            Animate(Vector2.zero);
            target = destination;
            waitingForPath = true;
            int request = ++sequence;
            AstarPath.StartPath(ABPath.Construct(transform.position, destination, path =>
            {
                if (!this || request != sequence)
                    return;
                waitingForPath = false;
                var points = path.vectorPath;
                route = path.error || points.Count == 0 || Vector2.Distance(points[^1], destination) > .65f
                    ? null : points.ToArray();
                next = 0;
            }));
        }

        private void Animate(Vector2 displacement)
        {
            bool moving = displacement.sqrMagnitude > 0.00001f;
            if (moving)
            {
                bool sideways = Mathf.Abs(displacement.x) >= Mathf.Abs(displacement.y) * .96f;
                facing = sideways ? 1 : displacement.y > 0f ? 2 : 0;
                sprite.flipX = sideways && displacement.x < 0f;
            }

            int state = (moving ? WalkStates : IdleStates)[facing];
            if (state == animationState)
                return;
            animator.Play(state);
            animationState = state;
        }
    }
}
