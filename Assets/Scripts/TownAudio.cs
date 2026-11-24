using UnityEngine;

namespace FeiYu
{
    [DefaultExecutionOrder(-150)]
    public sealed class TownAudio : MonoBehaviour
    {
        internal enum Cue { Button, PanelOpen, PanelClose, Overview, ActorSelect, EquipmentPlace, Checkout, OvenReady, GlassDoor }

        [SerializeField] private AudioClip townMusic;
        [SerializeField] private AudioClip overviewMusic;
        [SerializeField] private AudioClip button;
        [SerializeField] private AudioClip panelOpen;
        [SerializeField] private AudioClip panelClose;
        [SerializeField] private AudioClip overviewToggle;
        [SerializeField] private AudioClip actorSelect;
        [SerializeField] private AudioClip equipmentPlace;
        [SerializeField] private AudioClip checkout;
        [SerializeField] private AudioClip ovenReady;
        [SerializeField] private AudioClip footstep;
        [SerializeField] private AudioClip glassDoor;

        private AudioSource town;
        private AudioSource planning;
        private AudioSource effects;
        private AudioSource steps;
        private bool overview;
        private TownActor walker;
        private Vector2 previousPosition;
        private float stepDistance;

        private void Awake()
        {
            effects = CreateSource("音效", null, .67f);
            steps = CreateSource("脚步", null, .29f);
            town = CreateSource("小镇音乐", townMusic, .30f);
            planning = CreateSource("上帝模式音乐", overviewMusic, 0);
        }

        private AudioSource CreateSource(string label, AudioClip clip, float volume)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.volume = volume;
            if (clip)
            {
                source.clip = clip;
                source.loop = true;
                source.Play();
            }
            return source;
        }

        private void Update()
        {
            float change = Time.unscaledDeltaTime * .42f;
            town.volume = Mathf.MoveTowards(town.volume, overview ? 0 : .30f, change);
            planning.volume = Mathf.MoveTowards(planning.volume, overview ? .26f : 0, change);
        }

        internal void SetOverview(bool enabled)
        {
            if (overview == enabled)
                return;
            overview = enabled;
            Play(Cue.Overview);
        }

        internal void Play(Cue cue)
        {
            AudioClip clip = cue switch
            {
                Cue.Button => button,
                Cue.PanelOpen => panelOpen,
                Cue.PanelClose => panelClose,
                Cue.Overview => overviewToggle,
                Cue.ActorSelect => actorSelect,
                Cue.EquipmentPlace => equipmentPlace,
                Cue.Checkout => checkout,
                Cue.OvenReady => ovenReady,
                Cue.GlassDoor => glassDoor,
                _ => null
            };
            if (clip)
                effects.PlayOneShot(clip);
        }

        internal void UpdateFootsteps(TownActor actor)
        {
            if (!actor || !footstep)
            {
                walker = null;
                return;
            }

            Vector2 position = actor.transform.position;
            if (walker != actor)
            {
                walker = actor;
                previousPosition = position;
                stepDistance = 0;
                return;
            }

            float distance = Vector2.Distance(previousPosition, position);
            previousPosition = position;
            stepDistance += distance;
            const float stride = 1.15f;
            if (stepDistance < stride)
                return;
            stepDistance %= stride;
            steps.pitch = Random.Range(.92f, 1.09f);
            steps.PlayOneShot(footstep);
        }
    }
}
