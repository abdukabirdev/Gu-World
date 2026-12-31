using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core.Living;
using GuWorld.Fx;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// What flies, burns and smokes in the living world: clods, chips, shards, leaves, dust, spray, steam, flames,
    /// embers and smoke — nine particle systems fed by hand, so their whole cost is bounded by their size — and the
    /// shock of a blow that bows the grass and the trees (Shaders/Living.hlsl). Nothing here changes the world.
    /// </summary>
    public sealed class LivingFx : MonoBehaviour
    {
        const int Shocks = 4;

        ParticleSystem clods, chips, shards, leaves, dust, spray, steam, flames, embers, smoke;
        readonly Vector4[] shockAt = new Vector4[Shocks];
        readonly Vector4[] shockWay = new Vector4[Shocks];
        int nextShock;
        static readonly int ShockAtId = Shader.PropertyToID("_GuShockAt"), ShockWayId = Shader.PropertyToID("_GuShockWay");
        readonly List<Light> lights = new List<Light>();
        float feed;

        public static LivingFx Make(Transform parent)
        {
            var root = new GameObject("Living effects");
            root.transform.SetParent(parent, false);
            var fx = root.AddComponent<LivingFx>();
            var much = Quality.Level >= 2 ? 1f : Quality.Level == 1 ? 0.6f : 0.35f;
            var solid = Models.VertexLit(Color.white, 0);
            var veil = Models.Glow(Color.white, false);
            var glow = Models.Glow(Color.white, true);
            fx.clods = fx.Solid("Clods", solid, Lump(1), (int)(260 * much), 1.6f);
            fx.chips = fx.Solid("Chips", solid, Splinter(), (int)(160 * much), 1.4f);
            fx.shards = fx.Solid("Shards", solid, Lump(7), (int)(160 * much), 1.5f);
            fx.leaves = fx.Solid("Leaves", solid, Leaf(), (int)(320 * much), 0.07f);
            fx.dust = fx.Soft("Dust", veil, (int)(160 * much), 0.01f, 1.8f);
            // Thrown up in a moment, it hangs after that.
            var held = fx.dust.limitVelocityOverLifetime;
            held.enabled = true;
            held.dampen = 0.10f;
            held.limit = 0.7f;
            fx.spray = fx.Soft("Spray", veil, (int)(240 * much), 1.1f, 1);
            fx.steam = fx.Soft("Steam", veil, (int)(90 * much), -0.06f, 2.2f);
            fx.smoke = fx.Soft("Smoke", veil, (int)(150 * much), -0.09f, 2.6f);
            fx.flames = fx.Soft("Flames", glow, (int)(420 * much), -0.16f, 0.35f);
            fx.embers = fx.Soft("Embers", glow, (int)(140 * much), -0.10f, 0.5f);

            for (var i = 0; i < (Quality.Level >= 1 ? 3 : 1); i++)
            {
                var holder = new GameObject("Fire light");
                holder.transform.SetParent(root.transform, false);
                var light = holder.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1, 0.52f, 0.18f);
                light.range = 14;
                light.shadows = LightShadows.None;
                light.enabled = false;
                fx.lights.Add(light);
            }

            Shader.SetGlobalVectorArray(ShockAtId, fx.shockAt);
            Shader.SetGlobalVectorArray(ShockWayId, fx.shockWay);

            return fx;
        }

        void OnDestroy()
        {
            Shader.SetGlobalVectorArray(ShockAtId, new Vector4[Shocks]);
        }

        // ------------------------------------------------------------------ The systems

        ParticleSystem Bare(string name, int most, float gravity)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(transform, false);
            var particles = holder.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = Mathf.Max(8, most);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.startSpeed = 0;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            return particles;
        }

        /// <summary>Lumps with a shape of their own, lit as the ground is; they tumble and shrink away at the end.</summary>
        ParticleSystem Solid(string name, Material material, Mesh mesh, int most, float gravity)
        {
            var particles = Bare(name, most, gravity);
            var main = particles.main;
            main.startRotation3D = true;
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 1), new Keyframe(0.8f, 1), new Keyframe(1, 0)));
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = mesh;
            renderer.enableGPUInstancing = false;
            renderer.sharedMaterial = material;
            renderer.alignment = ParticleSystemRenderSpace.World;

            if (gravity < 0.3f)
            {
                // A leaf floats down in circles.
                var noise = particles.noise;
                noise.enabled = true;
                noise.strength = 0.7f;
                noise.frequency = 0.45f;
                noise.scrollSpeed = 0.4f;
                noise.octaveCount = 1;
                noise.quality = ParticleSystemNoiseQuality.Low;
                var limit = particles.limitVelocityOverLifetime;
                limit.enabled = true;
                limit.dampen = 0.08f;
                limit.limit = 1.6f;
            }

            return particles;
        }

        /// <summary>Soft spots that face the eye, growing and thinning.</summary>
        ParticleSystem Soft(string name, Material material, int most, float gravity, float grows)
        {
            var particles = Bare(name, most, gravity);
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, grows > 1 ? 0.45f : 1, 1, grows > 1 ? grows * 0.5f : grows));
            var colour = particles.colorOverLifetime;
            colour.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.12f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0, 1) });
            colour.color = fade;
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;

            if (name == "Spray")
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.05f;
                renderer.lengthScale = 1.2f;
            }

            return particles;
        }

        static void One(ParticleSystem into, Vector3 at, Vector3 speed, float size, float life, Color colour, float spin = 0)
        {
            var one = new ParticleSystem.EmitParams { position = at, velocity = speed, startSize = size, startLifetime = life, startColor = colour };

            if (spin > 0)
            {
                one.rotation3D = new Vector3(Random.Range(0, 360), Random.Range(0, 360), Random.Range(0, 360));
                one.angularVelocity3D = Random.insideUnitSphere * spin;
            }
            else
            {
                one.rotation = Random.Range(0, 360);
            }

            if (!into.isPlaying)
            {
                into.Play();
            }

            into.Emit(one, 1);
        }

        // ------------------------------------------------------------------ The shock

        /// <summary>A blow's front runs over the grass and the woods.</summary>
        public void Shock(in Impact force)
        {
            if (force.Kind == ImpactKind.Fire || force.Kind == ImpactKind.Cold || force.Kind == ImpactKind.Lightning)
            {
                return;
            }

            var strength = Mathf.Min(1.4f, force.Power * (force.Kind == ImpactKind.Blast ? 0.16f : force.Kind == ImpactKind.Wind ? 0.20f : force.Kind == ImpactKind.Weight ? 0.05f : 0.09f));

            if (strength < 0.03f)
            {
                return;
            }

            var slot = nextShock;
            nextShock = (nextShock + 1) % Shocks;
            var goes = force.Kind == ImpactKind.Wind || force.Kind == ImpactKind.Water;
            shockAt[slot] = new Vector4(force.At.X, force.At.Z, Mathf.Min(26, 2.5f + force.Radius * 2.6f), strength);
            shockWay[slot] = new Vector4(goes ? force.Dir.X : 0, goes ? force.Dir.Z : 0, 0, 0);
        }

        void Update()
        {
            var alive = false;

            for (var i = 0; i < Shocks; i++)
            {
                if (shockAt[i].w <= 0)
                {
                    continue;
                }

                alive = true;
                shockWay[i].z += Time.deltaTime;

                if (shockWay[i].z > 4.5f)
                {
                    shockAt[i].w = 0;
                }
            }

            if (alive)
            {
                Shader.SetGlobalVectorArray(ShockAtId, shockAt);
                Shader.SetGlobalVectorArray(ShockWayId, shockWay);
            }
        }

        // ------------------------------------------------------------------ Things that fly

        static Color Vary(Color colour, float by) => colour * Random.Range(1 - by, 1 + by) + new Color(0, 0, 0, 1);

        /// <summary>Which earth the blow threw up: turf, black soil, clay, crumbled rock (Core/Living/Soil's layers).</summary>
        static Color EarthOf(int layer) => layer <= 0 ? Models.Rgb(0x3C4A26) : layer == 1 ? Models.Rgb(0x23252E) : layer == 2 ? Models.Rgb(0x5A4636) : Models.Rgb(0x6C6A66);

        public void Earth(in Happening h)
        {
            var at = LivingField.From(h.At);
            var cut = h.Kind == Happening.What.Cut;
            // A blow scatters crumbs; what digs a wide hole at once throws the earth higher than a man stands.
            var burst = cut ? 0 : Mathf.InverseLerp(0.7f, 2.2f, h.Radius);
            var n = cut ? 10 : Mathf.Clamp((int)(10 + h.Radius * h.Radius * h.Amount * 26), 8, 90 + (int)(40 * burst));
            var way = LivingField.From(h.Dir);
            // The hole is there already: they fly from its mouth, not from its floor.
            at += Vector3.up * (cut ? 0 : h.Amount * 0.6f);

            for (var i = 0; i < n; i++)
            {
                var around = Random.insideUnitCircle * h.Radius * 0.7f;
                var out_ = new Vector3(around.x, 0, around.y);
                var up = Random.Range(2.5f, 5.5f) * Mathf.Sqrt(Mathf.Max(0.2f, h.Amount)) + burst * Random.Range(1.5f, 8.5f);
                One(clods, at + out_ + Vector3.up * 0.1f, out_ * Random.Range(1.2f, 2.6f) + Vector3.up * up + (cut ? way * 2 : Vector3.zero), Random.Range(0.05f, 0.10f + 0.12f * Mathf.Min(1.5f, h.Radius)),
                    Random.Range(0.8f, 1.5f) + burst * 0.7f, Vary(EarthOf(Random.Range(0, h.Count + 1)), 0.2f), 500);
            }

            Dust(at + Vector3.up * 0.3f, cut ? 0.5f : 0.5f + h.Radius * 0.7f);

            if (burst > 0.1f)
            {
                Cloud(at, h.Radius, burst);
            }
        }

        /// <summary>How light it is for what takes no light of its own (dust): by night it does not glow.</summary>
        static float Day => Mathf.Lerp(0.10f, 1 - 0.45f * Atmosphere.Gloom, Mathf.InverseLerp(5, 7, Atmosphere.Hour) * Mathf.InverseLerp(20.5f, 18.5f, Atmosphere.Hour));

        /// <summary>The cloud a blast throws up: a column that opens at its head, and what runs out low over the grass.</summary>
        void Cloud(Vector3 at, float radius, float burst)
        {
            var day = Day;

            for (var i = 0; i < (int)(44 * burst); i++)
            {
                var around = Random.insideUnitCircle;
                var high = Random.value;
                var low = i % 3 == 0;
                var speed = low ? new Vector3(around.x, 0, around.y).normalized * Random.Range(3, 6.5f) + Vector3.up * 0.5f : new Vector3(around.x * (0.6f + 2.4f * high), 2 + 9 * high, around.y * (0.6f + 2.4f * high));
                // Dust in the sun is lighter than the earth it comes from: darker it hung in the sky as smoke.
                var colour = Color.Lerp(new Color(0.34f, 0.30f, 0.26f), new Color(0.54f, 0.49f, 0.42f), Random.value) * day;
                colour.a = low ? 0.42f : 0.62f;
                One(dust, at + new Vector3(around.x * radius * 0.5f, 0.2f + high * 0.5f, around.y * radius * 0.5f), speed * (0.6f + 0.4f * burst), radius * Random.Range(1.2f, 2.3f), Random.Range(1.3f, 3), colour);
            }
        }

        static Color WoodOf(Matter wood) => wood == Matter.Bamboo ? Models.Rgb(0xC6BC7C) : wood == Matter.DeadWood ? Models.Rgb(0x9A8D78) : wood == Matter.OldWood ? Models.Rgb(0xB08A5A) : Models.Rgb(0xD0AB76);

        public void Chips(Vector3 at, Vector3 way, int count, Matter wood)
        {
            for (var i = 0; i < count; i++)
            {
                // Most fly back at the one who struck, some on with the blade.
                var speed = (Random.value < 0.65f ? -way : way) * Random.Range(1, 4) + Random.insideUnitSphere * 2.2f + Vector3.up * Random.Range(0.5f, 2.5f);
                One(chips, at + Random.insideUnitSphere * 0.12f, speed, Random.Range(0.05f, 0.17f), Random.Range(0.8f, 1.4f), Vary(WoodOf(wood), 0.15f), 900);
            }
        }

        public void Shards(Vector3 at, Vector3 way, int count, float size)
        {
            for (var i = 0; i < count; i++)
            {
                var speed = -way.normalized * Random.Range(0, 3f) + Random.insideUnitSphere * 4 + Vector3.up * Random.Range(1, 3.5f);
                One(shards, at + Random.insideUnitSphere * 0.15f, speed, size * Random.Range(0.6f, 1.8f), Random.Range(0.8f, 1.5f), Vary(Models.Rgb(0x8A8780), 0.2f), 700);
            }
        }

        static Color LeafOf(Matter wood) => wood == Matter.Pine ? Models.Rgb(0x4E6B34) : wood == Matter.Bamboo ? Models.Rgb(0x86A24A) : wood == Matter.DeadWood ? Models.Rgb(0x7A5F3E) : Models.Rgb(0x6E8F3C);

        /// <summary>Leaves shaken down round a point; `amount` 0–1.</summary>
        public void Leaves(Vector3 at, float amount, Matter wood)
        {
            if (wood == Matter.DeadWood)
            {
                amount *= 0.2f;
            }

            var n = Mathf.Clamp((int)(amount * 40), 0, 60);

            for (var i = 0; i < n; i++)
            {
                var from = Random.insideUnitSphere * 2.4f;
                One(leaves, at + new Vector3(from.x, Mathf.Abs(from.y), from.z), Random.insideUnitSphere * 1.4f, Random.Range(0.07f, 0.14f), Random.Range(3.5f, 7), Vary(LeafOf(wood), 0.28f), 200);
            }
        }

        /// <summary>Mown grass in the air.</summary>
        public void Clippings(in Happening h)
        {
            var at = LivingField.From(h.At);
            var way = LivingField.From(h.Dir);
            var n = Mathf.Clamp((int)h.Amount * 2, 2, 26);

            for (var i = 0; i < n; i++)
            {
                var around = Random.insideUnitCircle * h.Radius;
                One(leaves, at + new Vector3(around.x, 0.3f, around.y), way * Random.Range(0.5f, 2.5f) + Vector3.up * Random.Range(1, 2.4f), Random.Range(0.06f, 0.12f), Random.Range(1.4f, 2.6f), Vary(Models.Rgb(0x6F8F3A), 0.25f), 400);
            }
        }

        public void Dust(Vector3 at, float size)
        {
            var day = Day;

            for (var i = 0; i < 5; i++)
            {
                One(dust, at + Random.insideUnitSphere * size * 0.6f, Random.insideUnitSphere * 0.9f + Vector3.up * 0.5f, size * Random.Range(1.1f, 2.1f), Random.Range(0.9f, 1.9f), new Color(0.36f * day, 0.33f * day, 0.31f * day, 0.34f));
            }
        }

        public void Water(in Happening h)
        {
            var at = LivingField.From(h.At);

            switch (h.Kind)
            {
                case Happening.What.Splash:
                    var much = Mathf.Clamp(h.Amount * 0.25f + h.Radius * 0.3f, 0.25f, 2.4f);

                    for (var i = 0; i < (int)(16 * much) + 8; i++)
                    {
                        var around = Random.insideUnitCircle * h.Radius * 0.7f;
                        var out_ = new Vector3(around.x, 0, around.y);
                        One(spray, at + out_, out_ * 1.3f + Vector3.up * Random.Range(2, 5.5f) * Mathf.Sqrt(much), Random.Range(0.05f, 0.14f), Random.Range(0.6f, 1.2f), new Color(0.82f, 0.90f, 0.95f, 0.75f));
                    }

                    Fx.Effects.Wave(at + Vector3.up * 0.04f, new Color(0.75f, 0.85f, 0.92f, 0.5f), 1.4f + h.Radius * 2, 1.1f);
                    Sound.AudioDirector.Play("step_water", at, Mathf.Clamp01(0.4f + much * 0.3f), 0.15f);
                    break;

                case Happening.What.Steam:
                case Happening.What.Quenched:
                    for (var i = 0; i < 9; i++)
                    {
                        One(steam, at + Random.insideUnitSphere * h.Radius * 0.5f, Vector3.up * Random.Range(0.8f, 2) + Random.insideUnitSphere * 0.5f, Random.Range(0.8f, 1.9f), Random.Range(1.6f, 3.2f), new Color(0.86f, 0.89f, 0.92f, 0.36f));
                    }

                    break;

                case Happening.What.PuddleFroze:
                case Happening.What.StreamFroze:
                    for (var i = 0; i < 10; i++)
                    {
                        One(steam, at + Random.insideUnitSphere * h.Radius, Random.insideUnitSphere * 0.4f, Random.Range(0.4f, 1), Random.Range(0.9f, 1.8f), new Color(0.80f, 0.92f, 1, 0.30f));
                    }

                    Sound.AudioDirector.Play("crack", at, 0.5f, 0.2f);
                    break;
            }
        }

        // ------------------------------------------------------------------ Fire

        readonly List<Vector3> hot = new List<Vector3>();

        /// <summary>Flames on every burning metre and up every burning tree near the hero, by a fixed budget a second.</summary>
        public void Fire(LivingWorld rules, Vector3 hero, Vector2 wind, float rain, float dt)
        {
            if (rules.Fire.Burning == 0 && rules.Alight.Count == 0)
            {
                foreach (var light in lights)
                {
                    light.enabled = false;
                }

                return;
            }

            feed += dt * (Quality.Level >= 2 ? 330 : Quality.Level == 1 ? 200 : 110);
            var budget = Mathf.Min(40, (int)feed);
            feed -= (int)feed;
            hot.Clear();
            var blow = new Vector3(wind.x, 0, wind.y) * 0.22f;
            var shown = 0;

            foreach (var cell in rules.Fire.Cells)
            {
                if (cell.Lit && (cell.X - hero.x) * (cell.X - hero.x) + (cell.Z - hero.z) * (cell.Z - hero.z) < 90 * 90)
                {
                    shown++;
                }
            }

            // Every cell has its share; a cell skipped this frame has its turn on another.
            var chance = shown + rules.Alight.Count * 6 > 0 ? budget / (float)(shown + rules.Alight.Count * 6) : 0;

            foreach (var cell in rules.Fire.Cells)
            {
                if (!cell.Lit || (cell.X - hero.x) * (cell.X - hero.x) + (cell.Z - hero.z) * (cell.Z - hero.z) >= 90 * 90)
                {
                    continue;
                }

                var middle = new Vector3(cell.X + 0.5f, cell.Y, cell.Z + 0.5f);

                if (hot.Count < 40)
                {
                    hot.Add(middle);
                }

                for (var left = chance; left > 0 && Random.value < left; left--)
                {
                    Flame(middle + new Vector3(Random.Range(-0.5f, 0.5f), 0.1f, Random.Range(-0.5f, 0.5f)), 0.35f + cell.Flame * (cell.Matter == Matter.Bush ? 1.5f : 0.8f), blow);
                }
            }

            foreach (var key in rules.Alight)
            {
                var (x, z) = LivingWorld.PlaceOf(key);

                if (!rules.Trees.TryGetValue(key, out var tree) || (x - hero.x) * (x - hero.x) + (z - hero.z) * (z - hero.z) > 110 * 110)
                {
                    continue;
                }

                var foot = new Vector3(x, rules.Ground(x, z), z);
                // Of a broken tree the stump stands, the rest lies the way it fell.
                var stands = tree.Down ? Mathf.Min(tree.Height, tree.Stump) : tree.Height;
                hot.Add(foot + Vector3.up * stands * 0.4f);

                for (var left = chance * 6; left > 0 && Random.value < left; left--)
                {
                    if (tree.Down)
                    {
                        var along = Random.value * tree.Height;
                        var place = foot + Vector3.up * along;

                        if (along > stands)
                        {
                            place = foot + LivingField.From(tree.Fell) * (along - stands + tree.Radius * 2);
                            place.y = rules.Ground(place.x, place.z) + tree.Radius;
                        }

                        Flame(place + Random.insideUnitSphere * tree.Radius, 0.5f + tree.Radius * 1.6f, blow);
                        continue;
                    }

                    // Up the trunk, and wide in the crown.
                    var up = Random.value;
                    var wide = up > 0.35f ? tree.Height * 0.16f * Mathf.Sin(up * 2.6f) : tree.Radius * 1.3f;
                    var around = Random.insideUnitCircle * wide;
                    Flame(foot + new Vector3(around.x, up * tree.Height * 0.95f, around.y), 0.6f + tree.Height * 0.09f, blow);
                }
            }

            Light(hero);
        }

        void Flame(Vector3 at, float size, Vector3 blow)
        {
            var hot_ = Random.value;
            One(flames, at, Vector3.up * Random.Range(1, 2.2f) * Mathf.Sqrt(size) + blow, size * Random.Range(0.55f, 1.05f), Random.Range(0.35f, 0.75f), Color.Lerp(new Color(1, 0.30f, 0.06f, 0.55f), new Color(1, 0.72f, 0.25f, 0.6f), hot_));

            if (Random.value < 0.16f)
            {
                One(smoke, at + Vector3.up * size, Vector3.up * Random.Range(1, 2) + blow * 2, size * Random.Range(1.3f, 2.4f), Random.Range(2.4f, 4.6f), new Color(0.13f, 0.12f, 0.12f, 0.30f));
            }

            if (Random.value < 0.14f)
            {
                One(embers, at, Vector3.up * Random.Range(1.5f, 3.5f) + blow * 2 + Random.insideUnitSphere, Random.Range(0.035f, 0.08f), Random.Range(0.9f, 2.2f), new Color(1, 0.55f, 0.16f, 0.95f));
            }
        }

        /// <summary>One lamp for the nearest flames, the others for the middle of the rest.</summary>
        void Light(Vector3 hero)
        {
            hot.Sort((a, b) => (a - hero).sqrMagnitude.CompareTo((b - hero).sqrMagnitude));

            for (var i = 0; i < lights.Count; i++)
            {
                var from = hot.Count * i / lights.Count;
                var to = Mathf.Max(from + 1, hot.Count * (i + 1) / lights.Count);
                var light = lights[i];
                light.enabled = from < hot.Count;

                if (!light.enabled)
                {
                    continue;
                }

                var middle = Vector3.zero;

                for (var k = from; k < to; k++)
                {
                    middle += hot[k];
                }

                middle /= to - from;
                light.transform.position = Vector3.Lerp(light.transform.position, middle + Vector3.up * 1.4f, 0.3f);
                light.intensity = (2.2f + Mathf.Min(5, (to - from) * 0.35f)) * (0.85f + 0.3f * Mathf.PerlinNoise(Time.time * 9, i * 7.3f));
                light.range = 9 + Mathf.Min(10, to - from);
            }
        }

        // ------------------------------------------------------------------ Small shapes

        static Mesh Lump(int seed)
        {
            var random = new System.Random(seed);
            float R(float from, float to) => from + (float)random.NextDouble() * (to - from);
            var p = new List<Vector3> { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            var eight = new[] { 0, 4, 3, 0, 3, 5, 0, 5, 2, 0, 2, 4, 1, 3, 4, 1, 5, 3, 1, 2, 5, 1, 4, 2 };
            var halves = new Dictionary<int, int>();

            int Half(int a, int b)
            {
                var key = Mathf.Min(a, b) * 100 + Mathf.Max(a, b);

                if (!halves.TryGetValue(key, out var at))
                {
                    halves[key] = at = p.Count;
                    p.Add((p[a] + p[b]).normalized);
                }

                return at;
            }

            // Eight sides alike flew about as cut crystals: each is split in four and every corner pushed in or out.
            var faces = new List<int>();

            for (var i = 0; i < eight.Length; i += 3)
            {
                int a = eight[i], b = eight[i + 1], c = eight[i + 2], ab = Half(a, b), bc = Half(b, c), ca = Half(c, a);
                faces.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
            }

            var flat = new Vector3(R(0.85f, 1.15f), R(0.55f, 0.8f), R(0.75f, 1.05f));

            for (var i = 0; i < p.Count; i++)
            {
                p[i] = Vector3.Scale(p[i] * R(0.64f, 1.12f), flat);
            }

            return Flat("Lump", p.ToArray(), faces.ToArray(), 0.5f);
        }

        static Mesh Splinter() => Flat("Splinter", new[] { new Vector3(-0.5f, 0, 0), new Vector3(0, 0.10f, 0.13f), new Vector3(0.55f, 0.02f, 0), new Vector3(0, -0.08f, -0.12f) }, new[] { 0, 1, 2, 0, 2, 3, 0, 3, 1, 1, 3, 2 }, 1);

        static Mesh Leaf() => Flat("Leaf", new[] { new Vector3(-0.5f, 0, 0), new Vector3(0, 0.06f, 0.24f), new Vector3(0.5f, 0, 0), new Vector3(0, 0.06f, -0.24f) }, new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }, 1);

        /// <summary>A mesh of flat faces, white, for the particle's own colour to tint.</summary>
        static Mesh Flat(string name, Vector3[] points, int[] faces, float scale)
        {
            var at = new Vector3[faces.Length];
            var normals = new Vector3[faces.Length];
            var colours = new Color32[faces.Length];
            var triangles = new int[faces.Length];

            for (var i = 0; i < faces.Length; i += 3)
            {
                var n = Vector3.Cross(points[faces[i + 1]] - points[faces[i]], points[faces[i + 2]] - points[faces[i]]).normalized;

                for (var k = 0; k < 3; k++)
                {
                    at[i + k] = points[faces[i + k]] * scale;
                    normals[i + k] = n;
                    colours[i + k] = Color.white;
                    triangles[i + k] = i + k;
                }
            }

            var mesh = new Mesh { name = name, vertices = at, normals = normals, colors32 = colours, triangles = triangles };
            mesh.RecalculateBounds();

            return mesh;
        }
    }
}
