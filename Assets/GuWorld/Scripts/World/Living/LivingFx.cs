using System.Collections.Generic;
using GuWorld.Actors;
using GuWorld.Core.Living;
using GuWorld.Fx;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// What flies, burns and smokes in the living world: lumps of earth and pieces of rock that fall, roll and lie
    /// (<see cref="Clods"/>), chips, shards, leaves, dust, spray, steam, flames, embers, coals and smoke — ten particle systems fed by
    /// hand, so their whole cost is bounded by their size — and the shock of a blow that bows the grass and the
    /// trees (Shaders/Living.hlsl). Nothing here changes the world.
    /// </summary>
    public sealed class LivingFx : MonoBehaviour
    {
        const int Shocks = 4;

        ParticleSystem chips, shards, leaves, dust, spray, steam, flames, embers, coals, smoke;
        readonly Vector4[] shockAt = new Vector4[Shocks];
        readonly Vector4[] shockWay = new Vector4[Shocks];
        int nextShock;
        /// <summary>What was thrown out of the ground and still flies, rolls or lies.</summary>
        public Clods Lumps { get; private set; }
        /// <summary>Twigs, limbs, splinters, tops that were cut off.</summary>
        public Debris Loose { get; private set; }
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
            fx.Lumps = new Clods { Puff = (at, size, colour) => fx.Dust(at, size, colour) };
            fx.Loose = new Debris { Falls = fx.Falls };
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
            fx.smoke = fx.Ragged(fx.Soft("Smoke", Models.Glow(Color.white, false, Blaze.Smoke), (int)(260 * much), -0.07f, 2.8f));
            fx.flames = fx.Tongues("Flames", (int)(1000 * much));
            fx.embers = fx.Soft("Embers", glow, (int)(140 * much), -0.10f, 0.5f);
            fx.coals = fx.Soft("Coals", glow, (int)(420 * much), 0, 0.9f);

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

        /// <summary>Each speck of it is one of the four ragged clouds of its picture, the same all its life, turning slowly.</summary>
        ParticleSystem Ragged(ParticleSystem particles)
        {
            var sheet = particles.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = sheet.numTilesY = 2;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0, 0.999f);
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0);
            var turns = particles.rotationOverLifetime;
            turns.enabled = true;
            turns.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);

            return particles;
        }

        /// <summary>Tongues of fire: each stands on what burns, licks up and is eaten away from its tip in a second (Blaze).</summary>
        ParticleSystem Tongues(string name, int most)
        {
            var particles = Soft(name, Blaze.Burning, most, -0.03f, 0.6f);
            var main = particles.main;
            main.startSize3D = true;
            var size = particles.sizeOverLifetime;
            size.separateAxes = true;
            size.x = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0.65f), new Keyframe(0.25f, 1), new Keyframe(1, 0.90f)));
            size.y = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0.45f), new Keyframe(0.35f, 1), new Keyframe(1, 1.15f)));
            size.z = new ParticleSystem.MinMaxCurve(1);
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.10f), new GradientAlphaKey(1, 0.75f), new GradientAlphaKey(0, 1) });
            var colour = particles.colorOverLifetime;
            colour.color = fade;
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.VerticalBillboard;
            Blaze.Streams(renderer);
            // It stands on its foot.
            renderer.pivot = new Vector3(0, 0.44f, 0);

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
            Lumps.Update(Time.deltaTime);
            Loose.Update(Time.deltaTime);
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

        /// <summary>
        /// A hole was dug: what lay in it flies out of its mouth, each lump of the layer it comes from, most of them the way the blow went;
        /// a few big ones, more middling, most crumbs (Claude/together/design/soil.md, 4).
        /// </summary>
        public void Earth(in Happening h)
        {
            var rules = LivingField.Instance.Rules;
            var at = LivingField.From(h.At);
            var cut = h.Kind == Happening.What.Cut;
            // A blow scatters crumbs; what digs a wide hole at once throws the earth higher than a man stands.
            var burst = cut || h.By.Kind == ImpactKind.Water ? 0 : Mathf.InverseLerp(0.7f, 2.2f, h.Radius);
            var much = Quality.Level >= 2 ? 1 : Quality.Level == 1 ? 0.75f : 0.35f;
            var n = (int)(Mathf.Clamp(cut ? 8 + h.Amount * 40 : 10 + h.Radius * h.Radius * h.Amount * 34, 8, 150) * much * (h.By.Kind == ImpactKind.Water ? 0.4f : 1));
            var bed = Beds.All[rules.Soil.BedAt(h.At.X, h.At.Z)];
            var swell = Beds.Swell(h.At.X, h.At.Z);
            var state = rules.Soil.StateAt(h.At.X, h.At.Z, out _);
            var wet = h.By.Kind == ImpactKind.Water ? 1 : state.Wet;
            var down = Mathf.Max(h.Amount, -rules.Soil.Height(h.At.X, h.At.Z));
            var level = Vector3.ProjectOnPlane(LivingField.From(h.Dir), Vector3.up);
            var way = level.sqrMagnitude > 0.04f ? level.normalized : Vector3.zero;
            var fresh = bed.At(0.01f) == Matter.Turf && down < h.Amount + 0.05f;
            // The hole is there already: they fly from its mouth, not from its floor.
            at += Vector3.up * (cut ? 0 : h.Amount * 0.7f);

            for (var i = 0; i < n; i++)
            {
                // There is more of what lies near the top: a bowl narrows downward.
                var deep = down - h.Amount + h.Amount * (1 - Mathf.Sqrt(1 - Random.value));
                var earth = bed.At(deep / swell);
                var kind = Random.value;
                // A sod comes up whole: of the big pieces more are turf than its share of the hole.
                var sods = fresh && kind < 0.45f && Random.value < 0.34f;
                earth = sods ? Matter.Turf : earth;
                // A blast throws whole lumps, a shovelful each.
                var large = 0.10f + 0.10f * burst;
                var size = kind < large ? Random.Range(0.12f, 0.30f) : kind < large + 0.30f + 0.12f * burst ? Random.Range(0.06f, 0.13f) : Random.Range(0.025f, 0.06f);
                size = Mathf.Min(size, 0.08f + h.Amount * 0.5f);
                Vector3 from, speed;

                if (cut)
                {
                    // Out of the furrow, to both its sides.
                    var side = Vector3.Cross(Vector3.up, way) * (Random.value < 0.5f ? -1 : 1);
                    from = at + way * Random.Range(-h.Radius, h.Radius) * 0.9f + side * 0.1f;
                    speed = side * Random.Range(0.6f, 2.2f) + Vector3.up * Random.Range(1.2f, 3.4f) + way * Random.Range(0, 2f);
                }
                else
                {
                    var around = Random.insideUnitCircle * h.Radius * 0.7f;
                    var out_ = new Vector3(around.x, 0, around.y);
                    from = at + out_;
                    var up = (Random.Range(2.2f, 4.6f) * Mathf.Sqrt(Mathf.Max(0.2f, h.Amount)) + burst * Random.Range(1, 6.5f)) * Mathf.Lerp(1.1f, 0.75f, size * 4);
                    speed = out_ * Random.Range(1.2f, 2.6f) + Vector3.up * up + (Random.value < 0.6f ? way * Random.Range(1, 4f) : Vector3.zero);

                    if (burst > 0.3f && i % 4 == 0)
                    {
                        // A quarter of it goes straight up, in the pillar over the hole.
                        from = at + out_ * 0.3f;
                        speed = out_ * Random.Range(0.3f, 1) + Vector3.up * Mathf.Lerp(6, 10.5f, Random.value) * (0.55f + 0.45f * burst);
                    }
                }

                if (earth == Matter.Litter && i % 2 == 0)
                {
                    One(leaves, from + Vector3.up * 0.1f, speed * 0.6f, Random.Range(0.06f, 0.11f), Random.Range(3, 7), Vary(EarthLook.Seen(Beds.EarthOf(earth).Dry), 0.3f), 200);
                    continue;
                }

                // Frozen ground goes into finer pieces.
                Lumps.Throw(earth, from + Vector3.up * 0.05f, speed, state.Frozen > 0.4f ? size / 1.5f : size, wet, state.Frozen);
            }

            for (var i = 0; burst > 0.7f && i < (int)(Random.Range(4, 9) * much); i++)
            {
                var around = Random.insideUnitCircle.normalized;
                Lumps.Throw(bed.At(Mathf.Max(0.15f, down * Random.Range(0.2f, 0.7f)) / swell), at + new Vector3(around.x, 0, around.y) * h.Radius * 0.5f, new Vector3(around.x, 0, around.y) * Random.Range(1, 3.2f) + Vector3.up * Random.Range(3, 6.5f), Random.Range(0.30f, 0.50f), wet, state.Frozen);
            }

            Sound.AudioDirector.Play("dig_" + h.Of.ToString().ToLowerInvariant(), at, Mathf.Clamp01(0.45f + h.Radius * 0.22f), 0.12f);

            // What is wet or frozen does not dust.
            if (wet < 0.5f && state.Frozen < 0.5f && h.Of != Matter.Clay && h.Of != Matter.Silt && h.Of != Matter.Peat)
            {
                var dust = EarthLook.Seen(Beds.EarthOf(bed.At(down * 0.5f / swell)).Dust);
                Dust(at + Vector3.up * 0.3f, cut ? 0.5f : 0.5f + h.Radius * 0.7f, dust);

                if (burst > 0.1f)
                {
                    Cloud(at, h.Radius, burst, dust);
                }
            }
        }

        /// <summary>Bare rock cracked, or a piece of it came off: its chips fly outward from the wall, dust of its colour, sparks where iron or lightning struck it.</summary>
        public void Rock(in Happening h)
        {
            var at = LivingField.From(h.At);
            var out_ = LivingField.From(h.Dir);
            var rock = EarthLook.Seen(Beds.EarthOf(h.Of).Dust);
            var broke = h.Kind == Happening.What.RockBroke;
            var much = Quality.Level >= 2 ? 1 : Quality.Level == 1 ? 0.7f : 0.4f;
            var n = (int)((broke ? Mathf.Clamp(10 + h.Radius * h.Radius * h.Amount * 120, 10, 70) : 5) * much);
            var u = Vector3.Cross(out_, Mathf.Abs(out_.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            var v = Vector3.Cross(out_, u);

            for (var i = 0; i < n; i++)
            {
                var around = Random.insideUnitCircle * h.Radius * 0.8f;
                var kind = Random.value;
                var size = !broke ? Random.Range(0.015f, 0.04f) : kind < 0.15f ? Random.Range(0.25f, 0.55f) * Mathf.Min(0.9f, h.Radius) : kind < 0.45f ? Random.Range(0.06f, 0.13f) : Random.Range(0.02f, 0.06f);
                // Most fly off, the heavy ones come down along the wall.
                var fast = broke ? Random.Range(1, 3.5f) + h.Radius * Random.Range(0, 2.5f) : Random.Range(0.5f, 2);
                Lumps.Throw(h.Of, at + u * around.x + v * around.y + out_ * (0.06f + size * 0.5f), out_ * fast * Mathf.Lerp(1, 0.4f, size * 3) + Random.insideUnitSphere * 1.6f + Vector3.up * Random.Range(0, 1.6f), size, 0, 0);
            }

            Dust(at + out_ * 0.25f, broke ? 0.45f + h.Radius * 0.8f : 0.3f, rock);

            if (h.By.Kind == ImpactKind.Cut || h.By.Kind == ImpactKind.Lightning || h.By.Kind == ImpactKind.Blow)
            {
                for (var i = 0; i < 9; i++)
                {
                    One(embers, at + out_ * 0.05f, out_ * Random.Range(1, 5f) + Random.insideUnitSphere * 2.5f, Random.Range(0.015f, 0.04f), Random.Range(0.25f, 0.7f), new Color(1, 0.78f, 0.42f, 1));
                }
            }

            Sound.AudioDirector.Play("dig_" + h.Of.ToString().ToLowerInvariant(), at, broke ? 1 : 0.55f, broke ? 0.1f : 0.25f);
        }

        /// <summary>How light it is for what takes no light of its own (dust): by night it does not glow.</summary>
        public static float Day => Mathf.Lerp(0.10f, 1 - 0.45f * Atmosphere.Gloom, Mathf.InverseLerp(5, 7, Atmosphere.Hour) * Mathf.InverseLerp(20.5f, 18.5f, Atmosphere.Hour));

        /// <summary>The cloud a blast throws up: a column that opens at its head, and what runs out low over the grass.</summary>
        void Cloud(Vector3 at, float radius, float burst, Color earth)
        {
            var day = Day;

            for (var i = 0; i < (int)(44 * burst); i++)
            {
                var around = Random.insideUnitCircle;
                var high = Random.value;
                var low = i % 3 == 0;
                var speed = low ? new Vector3(around.x, 0, around.y).normalized * Random.Range(3, 6.5f) + Vector3.up * 0.5f : new Vector3(around.x * (0.6f + 2.4f * high), 2 + 9 * high, around.y * (0.6f + 2.4f * high));
                // Dust in the sun is lighter than the earth it comes from: darker it hung in the sky as smoke.
                var colour = Color.Lerp(earth * 0.85f, Color.Lerp(earth, Color.white, 0.25f), Random.value) * day;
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

        /// <summary>The colour of a bush's leaf, of what blooms or ripens on it, and how much of that there is.</summary>
        static (int leaf, int bloom, float share) LookOf(string bush)
        {
            switch (bush)
            {
                case "Azalea": return (0x4F6A36, 0xC2557F, 0.30f);
                case "Wild_Rose": return (0x56703A, 0xE3C3CB, 0.22f);
                case "Red_Berry": return (0x5A7038, 0xA8281F, 0.15f);
                case "Dwarf_Bamboo": return (0x7C9648, 0xA9A560, 0.2f);
                case "Bare_Thicket": return (0x8A7350, 0x6E5A40, 0.5f);
                case "Shrub_Low": return (0x5F7A34, 0x7A8A3E, 0.3f);
                case "Shrub_Tall": return (0x557536, 0x6E8A40, 0.3f);
                default: return (0x56732F, 0x748C3E, 0.3f);
            }
        }

        /// <summary>A bush's leaves in the air: torn off all over it, carried the way the force went.</summary>
        public void Foliage(Vector3 at, float reach, int count, string bush, Vector3 carried)
        {
            var (leaf, bloom, share) = LookOf(bush);
            var n = (int)(Mathf.Min(count, 90) * (Quality.Level >= 2 ? 1 : Quality.Level == 1 ? 0.75f : 0.4f));

            for (var i = 0; i < n; i++)
            {
                var from = Random.insideUnitSphere * reach;
                var speed = from.normalized * Random.Range(0.4f, 2) + carried * Random.Range(0.2f, 1) + Vector3.up * Random.Range(0.3f, 1.8f);
                One(leaves, at + new Vector3(from.x, from.y * 0.7f, from.z), speed, Random.Range(0.045f, 0.09f), Random.Range(2.5f, 6), Vary(Models.Rgb(Random.value < share ? bloom : leaf), 0.22f), 260);
            }
        }

        /// <summary>A limb or a top came down.</summary>
        void Falls(Vector3 at, float length, float fast)
        {
            if (length < 0.9f)
            {
                return;
            }

            Dust(at, 0.25f + length * 0.12f);
            Sound.AudioDirector.Play(length > 2.5f ? "slam" : "hit_wood", at, Mathf.Clamp01(0.12f * length * Mathf.Min(1, fast / 6)), 0.25f);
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

        public void Dust(Vector3 at, float size) => Dust(at, size, new Color(0.36f, 0.33f, 0.31f));

        public void Dust(Vector3 at, float size, Color earth)
        {
            var day = Day;

            for (var i = 0; i < 6; i++)
            {
                // Against the sky dust in the sun is as light as a cloud: in the colour of what it came from it hung there as little balls of soot.
                var colour = Color.Lerp(earth, Color.white, Random.Range(0.22f, 0.42f)) * day;
                colour.a = Random.Range(0.16f, 0.28f);
                One(dust, at + Random.insideUnitSphere * size * 0.7f, Random.insideUnitSphere * 0.9f + Vector3.up * 0.5f, size * Random.Range(1.7f, 3.0f), Random.Range(0.9f, 1.9f), colour);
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

        float glows, wisps;

        /// <summary>Where fire has gone: coals that glow up and dim by turns, thin smoke, flakes of ash on the wind.</summary>
        public void Smoulder(LivingWorld rules, Vector3 hero, Vector2 wind, float rain, float dt)
        {
            var n = rules.Smoulders.Count;

            if (n == 0)
            {
                return;
            }

            glows = Mathf.Min(20, glows + dt * Mathf.Min(n * 3, Quality.Level >= 2 ? 190 : Quality.Level == 1 ? 120 : 50));
            wisps = Mathf.Min(4, wisps + dt * Mathf.Min(n * 0.16f, Quality.Level >= 1 ? 17 : 8));
            var blow = new Vector3(wind.x, 0, wind.y);

            Vector3 Somewhere(LivingWorld.Smoulder one)
            {
                var at = LivingField.From(one.At) + new Vector3(Random.Range(-0.65f, 0.65f), 0, Random.Range(-0.65f, 0.65f));
                at.y = rules.Ground(at.x, at.z);

                return at;
            }

            for (; glows >= 1; glows--)
            {
                var one = rules.Smoulders[Random.Range(0, n)];

                if (Random.value < one.Glow && (LivingField.From(one.At) - hero).sqrMagnitude < 48 * 48)
                {
                    One(coals, Somewhere(one) + Vector3.up * 0.025f, Vector3.zero, Random.Range(0.03f, 0.085f), Random.Range(0.7f, 3.0f), Color.Lerp(new Color(1, 0.42f, 0.10f, 0.95f), new Color(0.50f, 0.13f, 0.03f, 0.9f), Random.value));
                }
            }

            for (; wisps >= 1; wisps--)
            {
                var one = rules.Smoulders[Random.Range(0, n)];

                if ((LivingField.From(one.At) - hero).sqrMagnitude > 90 * 90)
                {
                    continue;
                }

                var at = Somewhere(one);
                var thin = new Color(0.47f, 0.49f, 0.52f) * Mathf.Lerp(0.25f, 1, Day);
                thin.a = 0.27f * Mathf.Clamp01(one.Left / 30);
                One(smoke, at + Vector3.up * 0.15f, Vector3.up * Random.Range(0.5f, 1.1f) + blow * 0.35f + Random.insideUnitSphere * 0.15f, Random.Range(0.6f, 1.4f), Random.Range(2.6f, 5.5f), thin);

                if (Random.value < 0.5f)
                {
                    One(leaves, at + Vector3.up * 0.3f, blow * 0.6f + Vector3.up * Random.Range(0.6f, 1.6f) + Random.insideUnitSphere * 0.5f, Random.Range(0.015f, 0.035f), Random.Range(3f, 7f), Vary(new Color(0.50f, 0.48f, 0.46f), 0.25f), 160);
                }
            }
        }

        readonly List<Vector3> hot = new List<Vector3>();
        float fumes;

        /// <summary>A puff of a fire's smoke: blue-grey from grass and leaves, dark from resin; by night only the fire under it lights it.</summary>
        void Fume(Vector3 at, float size, Vector3 blow, bool dark)
        {
            var day = Day;
            var of = dark ? new Color(0.20f, 0.19f, 0.19f) : new Color(0.47f, 0.50f, 0.55f);
            var colour = of * day + new Color(0.16f, 0.075f, 0.03f) * (1 - day);
            colour *= Random.Range(0.85f, 1.12f);
            colour.a = dark ? Random.Range(0.20f, 0.32f) : Random.Range(0.13f, 0.22f);
            One(smoke, at, Vector3.up * Random.Range(0.9f, 1.7f) + blow * 3 + Random.insideUnitSphere * 0.25f, size * Random.Range(0.85f, 1.25f), Random.Range(3.2f, 5.2f), colour);
        }

        /// <summary>How many burning metres of ground a burning tree has the flames of.</summary>
        const int Torch = 14;
        int torches;

        /// <summary>Flames on every burning metre and up every burning tree near the hero, by a fixed budget a second.</summary>
        public void Fire(LivingWorld rules, Felling felling, Vector3 hero, Vector2 wind, float rain, float dt)
        {
            if (rules.Fire.Burning == 0 && rules.Alight.Count == 0 && rules.BushesAlight.Count == 0)
            {
                foreach (var light in lights)
                {
                    light.enabled = false;
                }

                return;
            }

            torches = 0;

            foreach (var key in rules.Alight)
            {
                var (x, z) = LivingWorld.PlaceOf(key);
                torches += (x - hero.x) * (x - hero.x) + (z - hero.z) * (z - hero.z) <= 110 * 110 ? 1 : 0;
            }

            // A tree on fire is a torch: it has flames of its own besides those for the ground.
            feed += dt * (Quality.Level >= 2 ? 520 + 240 * Mathf.Min(2, torches) : Quality.Level == 1 ? 330 + 150 * Mathf.Min(2, torches) : 150 + 50 * Mathf.Min(2, torches));
            var budget = Mathf.Min(70, (int)feed);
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
            var shares = shown + torches * Torch + rules.BushesAlight.Count * 4;
            var chance = shares > 0 ? budget / (float)shares : 0;
            // Where there is much of it each flame is broader, so that the front stays closed.
            var spread = Mathf.Clamp(Mathf.Sqrt(shares / (Quality.Level >= 2 ? 46f : Quality.Level == 1 ? 30f : 14f)), 1, 1.5f);
            // A puff or two a second from every metre that burns, as many as the picture can bear.
            fumes = Mathf.Min(Quality.Level >= 2 ? 24 : Quality.Level == 1 ? 15 : 7, shown * 1.4f) * (1 - 0.5f * rain);
            var fumed = shown > 0 ? fumes * dt / shown : 0;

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
                    // A low rim that closes along the ground, and out of it tongues of three sizes, rooted in it.
                    var low = Random.value < 0.60f;
                    var tall = low ? 1 : Random.value < 0.5f ? 0.72f : Random.value < 0.65f ? 1.05f : 1.5f;
                    Flame(middle + new Vector3(Random.Range(-0.55f, 0.55f), low ? 0.02f : 0.04f, Random.Range(-0.55f, 0.55f)), (0.43f + cell.Flame * (cell.Matter == Matter.Bush ? 1.45f : 0.63f)) * tall, blow, low, spread);
                }

                if (Random.value < fumed)
                {
                    Fume(middle + new Vector3(Random.Range(-0.5f, 0.5f), 0.45f, Random.Range(-0.5f, 0.5f)), 1.1f, blow, false);
                }
            }

            foreach (var key in rules.BushesAlight)
            {
                if (!rules.Bushes.TryGetValue(key, out var bush))
                {
                    continue;
                }

                var (x, z) = bush.Form == BushForm.Uprooted ? (bush.Lies.X, bush.Lies.Z) : LivingWorld.PlaceOf(key);

                if ((x - hero.x) * (x - hero.x) + (z - hero.z) * (z - hero.z) > 90 * 90)
                {
                    continue;
                }

                var foot = new Vector3(x, rules.Ground(x, z), z);
                var tall = bush.Form == BushForm.Stump || bush.Form == BushForm.Uprooted ? bush.Height * 0.5f : bush.Height;
                // It climbs from the foot to the tips in the first quarter of its burning.
                var climbed = Mathf.Clamp01((1 - bush.Alight / Shrubs.BurnsFor(bush.Kind)) * 4 + 0.25f);
                hot.Add(foot + Vector3.up * tall * 0.5f);

                for (var left = chance * 4; left > 0 && Random.value < left; left--)
                {
                    var up = Random.value * climbed;
                    var around = Random.insideUnitCircle * bush.Width * 0.42f * Mathf.Sqrt(Mathf.Max(0.1f, 1 - up * up * 0.8f));
                    var low = Random.value < 0.4f;
                    Flame(foot + new Vector3(around.x, 0.05f + up * tall * 0.9f, around.y), (0.35f + bush.Width * 0.20f) * (low ? 0.8f : 1), blow, low);
                }

                if (Random.value < dt * 2.5f)
                {
                    Fume(foot + Vector3.up * tall * climbed, 0.7f + bush.Width * 0.4f, blow, false);
                }
            }

            foreach (var key in rules.Alight)
            {
                var (x, z) = LivingWorld.PlaceOf(key);

                if (!rules.Trees.TryGetValue(key, out var tree) || (x - hero.x) * (x - hero.x) + (z - hero.z) * (z - hero.z) > 110 * 110 || !felling.Heart(tree, out var heart))
                {
                    continue;
                }

                hot.Add(heart);

                // From where it was lit up the trunk and out along the boughs; on what has come down it burns on as it lies.
                for (var left = chance * Torch; left > 0 && Random.value < left; left--)
                {
                    if (felling.Flame(tree, false, out var at, out var size))
                    {
                        Flame(at, size, blow);
                    }
                }

                // A dozen great flames close the burning crown into one torch.
                for (var left = dt * (Quality.Level >= 2 ? 16 : Quality.Level == 1 ? 12 : 7) / Mathf.Max(1, torches * 0.6f); left > 0 && Random.value < left; left--)
                {
                    if (felling.Flame(tree, true, out var at, out var size))
                    {
                        Sheet(at, size, blow);
                    }
                }

                // Its smoke stands over it in a column: thick from resin and from dead wood.
                for (var left = dt * (Quality.Level >= 1 ? 7 : 3); left > 0 && Random.value < left; left--)
                {
                    if (felling.Flame(tree, false, out var at, out var size))
                    {
                        Fume(at + Vector3.up * (0.5f + size * 0.6f), 2.2f + size * 1.1f, blow, tree.Wood == Matter.Pine || tree.Wood == Matter.DeadWood || tree.Leaves > 0.1f);
                    }
                }
            }

            Light(hero);
        }

        /// <summary>A flame as broad as a crown; its licks are no larger than a small one's (the shader sees to that).</summary>
        void Sheet(Vector3 at, float size, Vector3 blow)
        {
            var wide = size * Random.Range(0.9f, 1.25f);
            var tall = Mathf.Min(wide * Random.Range(1.15f, 1.7f), 8);

            if (!flames.isPlaying)
            {
                flames.Play();
            }

            flames.Emit(new ParticleSystem.EmitParams
            {
                position = at - Vector3.up * tall * 0.07f, velocity = Vector3.up * Random.Range(0.5f, 1.2f) + blow * 0.8f, startSize3D = new Vector3(Random.value < 0.5f ? wide : -wide, tall, 1), startLifetime = Random.Range(0.9f, 1.5f),
                startColor = new Color(1, 1, 1, Random.Range(0.55f, 0.85f)), rotation = Random.Range(-7f, 7f),
            }, 1);
        }

        /// <param name="low">Part of the rim that runs along the ground: twice as broad as it is high, and it lasts longer.</param>
        void Flame(Vector3 at, float size, Vector3 blow, bool low = false, float spread = 1)
        {
            // Its picture thins out toward its sides: what is seen of it is six tenths as broad.
            var wide = size * spread * (low ? Random.Range(1.9f, 3.1f) : Random.Range(0.8f, 1.3f));
            var tall = low ? size * Random.Range(0.9f, 1.45f) : wide / spread * Random.Range(1.6f, 2.4f);
            var tongue = new ParticleSystem.EmitParams
            {
                position = at - Vector3.up * tall * 0.07f, velocity = Vector3.up * (low ? 0.05f : Random.Range(0.25f, 0.9f) * Mathf.Sqrt(size)) + blow * (low ? 0.3f : 0.8f), startSize3D = new Vector3(Random.value < 0.5f ? wide : -wide, tall, 1),
                startLifetime = low ? Random.Range(0.8f, 1.5f) : Random.Range(0.55f, 1.05f), startColor = new Color(1, 1, 1, low ? Random.Range(0.60f, 0.90f) : Random.Range(0.60f, 1)), rotation = low ? 0 : Random.Range(-9f, 9f),
            };

            if (!flames.isPlaying)
            {
                flames.Play();
            }

            flames.Emit(tongue, 1);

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
                // By day the sun drowns it: whole trees stood red over a fire at their feet.
                var bright = Mathf.Lerp(1, 0.16f, Day);
                light.intensity = (2.2f + Mathf.Min(5, (to - from) * 0.35f)) * (0.85f + 0.3f * Mathf.PerlinNoise(Time.time * 9, i * 7.3f)) * bright;
                light.range = (9 + Mathf.Min(10, to - from)) * Mathf.Lerp(0.6f, 1, bright);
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
