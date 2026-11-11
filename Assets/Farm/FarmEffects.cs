using UnityEngine;

namespace GridFarm
{
    sealed class FarmEffects : MonoBehaviour
    {
        const int SampleRate = 22050;
        AudioSource source;
        AudioClip swish, confirm, sale, reset, birds;
        ParticleSystem leaves;
        Material leafMaterial;
        float nextBird;
        uint seed = 7239;

        void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            swish = MakeClip("Tool swing", .18f, (time, length) =>
                Noise() * Mathf.Sin(Mathf.PI * time / length) * .25f);
            confirm = MakeClip("Harvest", .14f, (time, length) =>
                (Tone(time, 188 - 340 * time) * .45f + Noise() * .3f) *
                Mathf.Exp(-time * 32));
            sale = Chord("Sale", new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, .066f);
            reset = Chord("Field reset", new[] { 392f, 493.88f, 587.33f, 783.99f }, .09f);
            birds = MakeClip("Meadow birds", .64f, (time, length) =>
            {
                float local = time % .21f;
                if (local >= .108f)
                    return 0;
                float shape = Mathf.Sin(Mathf.PI * local / .108f);
                return Tone(local, 1850 + 460 * shape + 90 * Mathf.Floor(time / .21f)) * shape * .23f;
            });
            nextBird = Time.time + 7f;
            BuildLeaves();
        }

        void Update()
        {
            if (Time.time < nextBird)
                return;
            nextBird = Time.time + 12 + 7 * (Noise() + 1);
            source.PlayOneShot(birds, .11f);
        }

        public void Swish() => source.PlayOneShot(swish, .32f);
        public void Confirm() => source.PlayOneShot(confirm, .40f);
        public void Sale() => source.PlayOneShot(sale, .32f);
        public void ResetChime() => source.PlayOneShot(reset, .36f);

        public void Harvest(Vector3 position)
        {
            if (leaves == null)
                return;
            var emission = new ParticleSystem.EmitParams
            {
                position = position,
                applyShapeToPosition = false
            };
            for (int i = 0; i < 8; i++)
            {
                emission.velocity = new Vector3(Noise(), .85f + (Noise() + 1) * .8f, Noise());
                leaves.Emit(emission, 1);
            }
        }

        void BuildLeaves()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                return;
            var root = new GameObject("Harvest particles");
            root.transform.SetParent(transform);
            root.SetActive(false);
            leaves = root.AddComponent<ParticleSystem>();
            var main = leaves.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.36f, .7f);
            main.startSize = new ParticleSystem.MinMaxCurve(.045f, .085f);
            main.startRotation = new ParticleSystem.MinMaxCurve(-1, 1);
            main.gravityModifier = .37f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 256;
            var rate = leaves.emission;
            rate.enabled = false;
            var renderer = root.GetComponent<ParticleSystemRenderer>();
            leafMaterial = new Material(shader) { name = "Chaff" };
            leafMaterial.SetColor("_BaseColor", new Color(.91f, .65f, .20f));
            leafMaterial.SetFloat("_Cull", 0);
            renderer.sharedMaterial = leafMaterial;
            root.SetActive(true);
            leaves.Play();
        }

        void OnDestroy()
        {
            Destroy(leafMaterial);
            Destroy(swish);
            Destroy(confirm);
            Destroy(sale);
            Destroy(reset);
            Destroy(birds);
        }

        AudioClip Chord(string title, float[] notes, float spacing) =>
            MakeClip(title, notes.Length * spacing + .22f, (time, length) =>
            {
                float sum = 0;
                for (int i = 0; i < notes.Length; i++)
                {
                    float t = time - i * spacing;
                    if (t >= 0)
                        sum += Tone(t, notes[i]) * Mathf.Min(1, t * 260) * Mathf.Exp(-t * 18);
                }
                return sum * .42f;
            });

        static AudioClip MakeClip(string title, float seconds, System.Func<float, float, float> sample)
        {
            var data = new float[Mathf.CeilToInt(seconds * SampleRate)];
            for (int i = 0; i < data.Length; i++)
                data[i] = sample((float)i / SampleRate, seconds);
            var clip = AudioClip.Create(title, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float Tone(float time, float frequency) => Mathf.Sin(2 * Mathf.PI * time * frequency);

        float Noise()
        {
            seed = unchecked(seed * 1664525u + 1013904223u);
            return (seed >> 8) / 8388608f - 1;
        }
    }
}
